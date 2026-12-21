import JSZip from 'jszip';
import type { BookFormat, SamplePageContent } from '../types/studyZone';
import type { PDFDocumentProxy } from 'pdfjs-dist';

let pdfJsPromise: Promise<typeof import('pdfjs-dist')> | null = null;

async function getPdfJs() {
  if (!pdfJsPromise) {
    pdfJsPromise = (async () => {
      const pdfjs = await import('pdfjs-dist');
      const workerUrl = new URL('pdfjs-dist/build/pdf.worker.min.mjs', import.meta.url).toString();
      pdfjs.GlobalWorkerOptions.workerSrc = workerUrl;
      return pdfjs;
    })();
  }
  return pdfJsPromise;
}

export async function loadPdfDocument(data: ArrayBuffer): Promise<PDFDocumentProxy> {
  const pdfjs = await getPdfJs();
  const loadingTask = pdfjs.getDocument({ data });
  return await loadingTask.promise;
}

export interface ParsedImportedBook {
  title?: string;
  author?: string;
  pageCount: number;
  pages?: SamplePageContent[];
  isEncrypted?: boolean;
}

function paginateText(rawText: string, runningHeader: string, charsPerPage = 1650): SamplePageContent[] {
  const normalized = rawText
    .replace(/\r\n/g, '\n')
    .replace(/\n{3,}/g, '\n\n')
    .trim();

  if (!normalized) {
    return [
      {
        pageNumber: 1,
        runningHeader,
        sectionTitle: 'Empty Document',
        paragraphs: ['No readable text was detected inside this file.'],
      },
    ];
  }

  const paragraphs = normalized
    .split(/\n{2,}/)
    .map((p) => p.replace(/\n/g, ' ').trim())
    .filter(Boolean);

  const pages: SamplePageContent[] = [];
  let bucket: string[] = [];
  let bucketLen = 0;

  for (const para of paragraphs) {
    if (bucket.length > 0 && bucketLen + para.length > charsPerPage) {
      pages.push({
        pageNumber: pages.length + 1,
        runningHeader,
        paragraphs: bucket,
      });
      bucket = [];
      bucketLen = 0;
    }
    bucket.push(para);
    bucketLen += para.length;
  }

  if (bucket.length > 0) {
    pages.push({
      pageNumber: pages.length + 1,
      runningHeader,
      paragraphs: bucket,
    });
  }

  return pages;
}

function stripHtmlTags(html: string): string {
  const parser = new DOMParser();
  const doc = parser.parseFromString(html, 'text/html');
  doc.querySelectorAll('script, style, nav, noscript').forEach((el) => el.remove());
  const blocks: string[] = [];
  doc.body.querySelectorAll('h1, h2, h3, h4, p, li, blockquote').forEach((el) => {
    const txt = el.textContent?.trim();
    if (txt) blocks.push(txt);
  });
  return blocks.length > 0 ? blocks.join('\n\n') : doc.body.textContent ?? '';
}

function stripRtf(rtf: string): string {
  return rtf
    .replace(/\{\\[^{}]*\}/g, ' ')
    .replace(/\\par[d]?/g, '\n\n')
    .replace(/\\line/g, '\n')
    .replace(/\\tab/g, '  ')
    .replace(/\\'([0-9a-fA-F]{2})/g, (_, hex: string) => String.fromCharCode(parseInt(hex, 16)))
    .replace(/\\[a-zA-Z]+-?\d* ?/g, '')
    .replace(/[{}]/g, '')
    .replace(/[ \t]+/g, ' ')
    .trim();
}

async function parseEpub(file: File, fallbackTitle: string): Promise<ParsedImportedBook> {
  const zip = await JSZip.loadAsync(await file.arrayBuffer());
  const containerXml = await zip.file('META-INF/container.xml')?.async('string');
  let opfPath = '';

  if (containerXml) {
    const parser = new DOMParser();
    const xml = parser.parseFromString(containerXml, 'application/xml');
    opfPath = xml.querySelector('rootfile')?.getAttribute('full-path') ?? '';
  }

  if (!opfPath) {
    const candidate = Object.keys(zip.files).find((k) => k.toLowerCase().endsWith('.opf'));
    opfPath = candidate ?? '';
  }

  let title = fallbackTitle;
  let author = 'Unknown Author';
  const chapterTexts: string[] = [];

  if (opfPath && zip.file(opfPath)) {
    const opfContent = await zip.file(opfPath)!.async('string');
    const opfDir = opfPath.includes('/') ? opfPath.slice(0, opfPath.lastIndexOf('/') + 1) : '';
    const parser = new DOMParser();
    const xml = parser.parseFromString(opfContent, 'application/xml');

    const titleNode = xml.getElementsByTagName('dc:title')[0] ?? xml.querySelector('title');
    if (titleNode?.textContent?.trim()) title = titleNode.textContent.trim();

    const creatorNode = xml.getElementsByTagName('dc:creator')[0] ?? xml.querySelector('creator');
    if (creatorNode?.textContent?.trim()) author = creatorNode.textContent.trim();

    const manifest = new Map<string, string>();
    xml.querySelectorAll('manifest > item').forEach((item) => {
      const id = item.getAttribute('id');
      const href = item.getAttribute('href');
      if (id && href) manifest.set(id, href);
    });

    const spineIds: string[] = [];
    xml.querySelectorAll('spine > itemref').forEach((ref) => {
      const idref = ref.getAttribute('idref');
      if (idref) spineIds.push(idref);
    });

    for (const id of spineIds) {
      const href = manifest.get(id);
      if (!href) continue;
      const decodedHref = decodeURIComponent(href);
      const entry = zip.file(opfDir + decodedHref) ?? zip.file(decodedHref);
      if (!entry) continue;
      const html = await entry.async('string');
      const text = stripHtmlTags(html).trim();
      if (text.length > 10) chapterTexts.push(text);
    }
  } else {
    const htmlEntries = Object.keys(zip.files).filter((k) => /\.(xhtml|html|htm)$/i.test(k)).sort();
    for (const k of htmlEntries) {
      const text = stripHtmlTags(await zip.files[k].async('string')).trim();
      if (text.length > 10) chapterTexts.push(text);
    }
  }

  const combined = chapterTexts.join('\n\n') || 'EPUB content could not be extracted. Ensure the file is DRM-free.';
  const pages = paginateText(combined, title, 1600);
  return { title, author, pageCount: pages.length, pages };
}

function parseFb2(xmlString: string, fallbackTitle: string): ParsedImportedBook {
  const parser = new DOMParser();
  const xml = parser.parseFromString(xmlString, 'application/xml');
  const bookTitle = xml.querySelector('book-title')?.textContent?.trim() || fallbackTitle;
  const firstName = xml.querySelector('author first-name')?.textContent?.trim() ?? '';
  const lastName = xml.querySelector('author last-name')?.textContent?.trim() ?? '';
  const author = [firstName, lastName].filter(Boolean).join(' ') || 'Unknown Author';

  const blocks: string[] = [];
  xml.querySelectorAll('body p, body title p, body subtitle').forEach((node) => {
    const txt = node.textContent?.trim();
    if (txt) blocks.push(txt);
  });

  const pages = paginateText(blocks.join('\n\n'), bookTitle, 1600);
  return { title: bookTitle, author, pageCount: pages.length, pages };
}

export async function inspectImportedBookFile(
  file: File,
  format: BookFormat,
  fallbackTitle: string
): Promise<ParsedImportedBook> {
  if (format === 'PDF') {
    try {
      const buf = await file.arrayBuffer();
      const doc = await loadPdfDocument(buf);
      const count = doc.numPages;
      let author = 'PDF Document';
      let title = fallbackTitle;
      try {
        const meta = await doc.getMetadata();
        const info = meta.info as Record<string, unknown> | undefined;
        if (info?.Title && typeof info.Title === 'string' && info.Title.trim()) title = info.Title.trim();
        if (info?.Author && typeof info.Author === 'string' && info.Author.trim()) author = info.Author.trim();
      } catch {
        // Ignore missing metadata
      }
      await (doc as unknown as { destroy?: () => Promise<void> }).destroy?.();
      return { title, author, pageCount: count };
    } catch (err) {
      const message = err instanceof Error ? err.message : '';
      if (/password|encrypt/i.test(message)) {
        return {
          title: fallbackTitle,
          author: 'Encrypted PDF',
          pageCount: 1,
          isEncrypted: true,
        };
      }
      throw err;
    }
  }

  if (format === 'EPUB') {
    return await parseEpub(file, fallbackTitle);
  }

  const text = await file.text();
  if (format === 'HTML') {
    const parsed = stripHtmlTags(text);
    const pages = paginateText(parsed, fallbackTitle, 1600);
    return { title: fallbackTitle, author: 'HTML Document', pageCount: pages.length, pages };
  }

  if (format === 'RTF') {
    const parsed = stripRtf(text);
    const pages = paginateText(parsed, fallbackTitle, 1600);
    return { title: fallbackTitle, author: 'RTF Document', pageCount: pages.length, pages };
  }

  if (format === 'FB2') {
    return parseFb2(text, fallbackTitle);
  }

  const pages = paginateText(text, fallbackTitle, 1650);
  return { title: fallbackTitle, author: 'Plain Text', pageCount: pages.length, pages };
}

export function extractTextFromSamplePages(pages: SamplePageContent[] | undefined, pageNumber: number): string {
  if (!pages) return '';
  const target = pages.find((p) => p.pageNumber === pageNumber);
  if (!target) return '';
  return [
    target.sectionTitle ?? '',
    ...target.paragraphs,
    target.callout ? `${target.callout.title}: ${target.callout.body}` : '',
  ]
    .filter(Boolean)
    .join('\n\n');
}
