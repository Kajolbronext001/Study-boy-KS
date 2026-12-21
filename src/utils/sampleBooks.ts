import { APP_IDENTITY, type BookItem, type LibraryFolder, type SamplePageContent } from '../types/studyZone';

const NOW = Date.now();

export const INITIAL_FOLDERS: LibraryFolder[] = [
  {
    id: 'folder-default',
    name: 'Study Zone Library',
    pathLabel: 'Local Device · Offline Storage',
    bookCount: 1,
    addedAt: NOW,
    lastScannedAt: NOW,
  },
];

const ABOUT_PDF_PAGES: SamplePageContent[] = [
  {
    pageNumber: 1,
    runningHeader: `${APP_IDENTITY.name} · About & Example PDF`,
    sectionTitle: 'About Study Zone',
    paragraphs: [
      'Study Zone is a lightweight, distraction-free Ebook & PDF Reader designed for calm, focused study. It supports DRM-free PDF, EPUB, TXT, RTF, HTML, and FB2 documents with smooth reading performance and full offline privacy.',
      'This small PDF is included as the sole built-in example so your library starts clean and uncluttered. Drop your own books or scan folders at any time — every imported book, bookmark, and reading position is saved locally.',
    ],
    figure: {
      type: 'prism',
      caption: 'Study Zone Emblem — Open Book & PDF Reader Icon.',
      imageUrl: APP_IDENTITY.iconPath,
    },
    callout: {
      title: 'Creator & Contact Details',
      body: `Created by: ${APP_IDENTITY.creator}  ·  App Developer: ${APP_IDENTITY.developer}  ·  Facebook: kajol.bro100  ·  TikTok: ${APP_IDENTITY.tiktok}  ·  Telegram: ${APP_IDENTITY.telegram}`,
    },
  },
  {
    pageNumber: 2,
    runningHeader: `${APP_IDENTITY.name} · About & Example PDF`,
    sectionTitle: 'Core Reading Capabilities & Privacy',
    paragraphs: [
      'Full-Page Color Effects: Switch seamlessly between Original Color, Pure Dark Mode, Eye Protection, Full Color Inversion (including scanned image-based PDFs and photos), Sepia, Grayscale, and Custom Colors with adjustable Brightness, Contrast, and Inversion Intensity.',
      'Smooth Navigation: Adjust auto-scroll speed (Levels 1–10) with Start, Stop, and Reverse controls, choose Page-Lock snapping or Continuous Scroll, toggle Single or Two-Page spreads, and customize all keyboard shortcuts including F11 (Fullscreen), Ctrl+F (Search), Ctrl+G (Go to Page), and Ctrl+B (Bookmark).',
      'Strictly Reading-Only: No PDF editing, annotations, drawing, signatures, merging, splitting, conversion, ads, or background telemetry. Online internet access is used only if you explicitly approve a Google Translate request.',
    ],
    callout: {
      title: 'Official Links',
      body: `Facebook: ${APP_IDENTITY.facebook}  ·  TikTok: ${APP_IDENTITY.tiktok}  ·  Telegram: ${APP_IDENTITY.telegram}`,
    },
  },
];

export const INITIAL_SAMPLE_BOOKS: BookItem[] = [
  {
    id: 'sample-about-study-zone',
    title: 'Study Zone — About',
    author: APP_IDENTITY.creator,
    format: 'PDF',
    folderId: 'folder-default',
    coverUrl: APP_IDENTITY.iconPath,
    coverAccent: '#0067c0',
    coverPalette: ['#0d182b', '#0067c0'],
    pageCount: ABOUT_PDF_PAGES.length,
    currentPage: 1,
    lastOpenedAt: NOW,
    addedAt: NOW,
    fileSizeBytes: 186_000,
    isFavorite: true,
    isSample: true,
    category: 'About PDF',
    description: 'Small example PDF containing Study Zone creator details, features, shortcuts, and offline privacy information.',
    samplePages: ABOUT_PDF_PAGES,
  },
];

export function attachSamplePages(books: BookItem[]): BookItem[] {
  const sampleMap = new Map(INITIAL_SAMPLE_BOOKS.map((b) => [b.id, b.samplePages]));
  return books.map((book) => {
    if (book.isSample && sampleMap.has(book.id)) {
      return { ...book, samplePages: sampleMap.get(book.id) };
    }
    return book;
  });
}
