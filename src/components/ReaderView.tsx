import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import type { PDFDocumentProxy } from 'pdfjs-dist';
import {
  ArrowLeft,
  Bookmark as BookmarkIcon,
  ChevronLeft,
  ChevronRight,
  Columns2,
  EyeOff,
  FileText,
  Languages,
  Maximize2,
  Minimize2,
  Pause,
  Play,
  RotateCcw,
  Search,
  SlidersHorizontal,
  Square,
  SunMoon,
  X,
  ZoomIn,
  ZoomOut,
} from 'lucide-react';
import type {
  Bookmark,
  BookItem,
  ReaderSettings,
  ReadingMode,
} from '../types/studyZone';
import {
  applyBufferColorEffect,
  extractColorOptions,
  getPageBackdropColor,
  getScrollVelocityPxPerSec,
  READING_MODE_META,
} from '../utils/colorEngine';
import { renderSamplePageToCanvas } from '../utils/canvasPageRenderer';
import { extractTextFromSamplePages, loadPdfDocument } from '../utils/parsers';
import { getBookBlob } from '../utils/storage';

interface ReaderViewProps {
  book: BookItem;
  settings: ReaderSettings;
  bookmarks: Bookmark[];
  isFullscreen: boolean;
  focusMode: boolean;
  searchOpen: boolean;
  goToPageOpen: boolean;
  onBackToLibrary: () => void;
  onChangePage: (page: number) => void;
  onUpdateSettings: (patch: Partial<ReaderSettings>) => void;
  onToggleBookmark: (page: number) => void;
  onToggleFullscreen: () => void;
  onToggleFocusMode: () => void;
  onSetSearchOpen: (open: boolean) => void;
  onSetGoToPageOpen: (open: boolean) => void;
  onOpenSettingsPanel: () => void;
  onOpenTranslate: (textToTranslate: string, isScanned: boolean) => void;
}

const READING_MODES_ORDER: ReadingMode[] = [
  'original',
  'pureDark',
  'eyeProtection',
  'fullInvert',
  'sepia',
  'grayscale',
  'custom',
];

interface PageCanvasSurfaceProps {
  book: BookItem;
  pageNumber: number;
  pdfDoc: PDFDocumentProxy | null;
  settings: ReaderSettings;
  displayWidth: number;
  isBookmarked: boolean;
}

function PageCanvasSurface({
  book,
  pageNumber,
  pdfDoc,
  settings,
  displayWidth,
  isBookmarked,
}: PageCanvasSurfaceProps) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const [rendering, setRendering] = useState(false);

  const colorOptions = useMemo(
    () => extractColorOptions(settings),
    [
      settings.readingMode,
      settings.brightness,
      settings.contrast,
      settings.inversionIntensity,
      settings.colorIntensity,
      settings.customBackground,
      settings.customText,
    ]
  );

  useEffect(() => {
    let cancelled = false;
    const canvas = canvasRef.current;
    if (!canvas) return;

    const renderPage = async () => {
      setRendering(true);
      try {
        if (pdfDoc && book.format === 'PDF') {
          const pdfPage = await pdfDoc.getPage(pageNumber);
          if (cancelled) return;
          const baseViewport = pdfPage.getViewport({ scale: 1 });
          const dpr = Math.min(window.devicePixelRatio || 1, 2);
          const scale = Math.max(0.7, Math.min(2.6, (displayWidth / baseViewport.width) * dpr));
          const viewport = pdfPage.getViewport({ scale });

          canvas.width = Math.round(viewport.width);
          canvas.height = Math.round(viewport.height);

          const ctx = canvas.getContext('2d', { willReadFrequently: true });
          if (!ctx) return;

          ctx.fillStyle = '#ffffff';
          ctx.fillRect(0, 0, canvas.width, canvas.height);

          await pdfPage.render({ canvasContext: ctx, viewport, canvas }).promise;
          if (cancelled) return;

          const imageData = ctx.getImageData(0, 0, canvas.width, canvas.height);
          applyBufferColorEffect(imageData.data, colorOptions);
          ctx.putImageData(imageData, 0, 0);
        } else if (book.samplePages && book.samplePages[pageNumber - 1]) {
          const targetPage = book.samplePages[pageNumber - 1];
          const renderScale = Math.max(0.85, Math.min(1.65, displayWidth / 760));
          await renderSamplePageToCanvas(
            canvas,
            targetPage,
            book.pageCount,
            colorOptions,
            settings.fontFamily,
            renderScale
          );
        }
      } catch {
        // Render failure safely ignored; page remains blank rather than crashing
      } finally {
        if (!cancelled) setRendering(false);
      }
    };

    void renderPage();
    return () => {
      cancelled = true;
    };
  }, [book, pageNumber, pdfDoc, colorOptions, settings.fontFamily, displayWidth]);

  return (
    <div
      className="relative rounded-md overflow-hidden shadow-[0_14px_38px_-14px_rgba(0,0,0,0.34)] transition-shadow duration-200 select-text"
      style={{
        width: `${Math.round(displayWidth)}px`,
        maxWidth: '100%',
        backgroundColor: getPageBackdropColor(settings),
      }}
      data-testid={`reader-page-${pageNumber}`}
    >
      <canvas
        ref={canvasRef}
        className={`block w-full h-auto transition-opacity duration-150 ${
          rendering ? 'opacity-85' : 'opacity-100'
        }`}
        aria-label={`${book.title} — Page ${pageNumber}`}
      />
      {isBookmarked && settings.showBookmarkRibbon && (
        <div
          aria-label={`Page ${pageNumber} is bookmarked`}
          title="Bookmarked page"
          className="absolute top-0 right-6 w-5 h-7 bg-[#0067c0] dark:bg-[#4cc2ff] shadow-md flex items-end justify-center pb-1"
          style={{ clipPath: 'polygon(0 0, 100% 0, 100% 100%, 50% 78%, 0 100%)' }}
        />
      )}
    </div>
  );
}

export function ReaderView({
  book,
  settings,
  bookmarks,
  isFullscreen,
  focusMode,
  searchOpen,
  goToPageOpen,
  onBackToLibrary,
  onChangePage,
  onUpdateSettings,
  onToggleBookmark,
  onToggleFullscreen,
  onToggleFocusMode,
  onSetSearchOpen,
  onSetGoToPageOpen,
  onOpenSettingsPanel,
  onOpenTranslate,
}: ReaderViewProps) {
  const viewportRef = useRef<HTMLDivElement>(null);
  const [containerSize, setContainerSize] = useState({ width: 960, height: 700 });
  const [pdfDoc, setPdfDoc] = useState<PDFDocumentProxy | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [modePopoverOpen, setModePopoverOpen] = useState(false);

  // Auto-scroll state (driven by high-precision requestAnimationFrame targeting 60–100+ FPS)
  const [autoScrolling, setAutoScrolling] = useState(false);
  const [scrollDirection, setScrollDirection] = useState<1 | -1>(1);
  const autoScrollRef = useRef({ active: false, dir: 1, speedPx: 38, lastTs: 0, fractional: 0 });

  // Search & Go-to-page state
  const [searchQuery, setSearchQuery] = useState('');
  const [searchResults, setSearchResults] = useState<Array<{ page: number; snippet: string }>>([]);
  const [pageInput, setPageInput] = useState(String(book.currentPage));
  const [showBookmarksMenu, setShowBookmarksMenu] = useState(false);

  useEffect(() => {
    setPageInput(String(book.currentPage));
  }, [book.currentPage]);

  // Observe reading container size for Fit Width / Fit Page calculations
  useEffect(() => {
    const el = viewportRef.current;
    if (!el) return;
    const ro = new ResizeObserver((entries) => {
      for (const entry of entries) {
        setContainerSize({
          width: Math.max(320, entry.contentRect.width),
          height: Math.max(320, entry.contentRect.height),
        });
      }
    });
    ro.observe(el);
    return () => ro.disconnect();
  }, []);

  // Load real PDF blob from IndexedDB when opening an imported PDF
  useEffect(() => {
    let cancelled = false;
    let activeDoc: PDFDocumentProxy | null = null;
    setLoadError(null);
    setPdfDoc(null);

    if (book.isEncrypted) {
      setLoadError(
        'This PDF appears to be password- or DRM-protected. Study Zone strictly reads DRM-free documents and will not bypass encryption.'
      );
      return;
    }

    if (!book.isSample && book.format === 'PDF') {
      (async () => {
        try {
          const blob = await getBookBlob(book.id);
          if (!blob) {
            if (!cancelled) {
              setLoadError('The local file data could not be found in offline storage. Please re-import this PDF.');
            }
            return;
          }
          const buf = await blob.arrayBuffer();
          const doc = await loadPdfDocument(buf);
          activeDoc = doc;
          if (!cancelled) setPdfDoc(doc);
        } catch (err) {
          if (!cancelled) {
            setLoadError(
              err instanceof Error && /password|encrypt/i.test(err.message)
                ? 'This PDF is encrypted or DRM-protected.'
                : 'Could not render this PDF file. Please verify it is a valid, uncorrupted PDF.'
            );
          }
        }
      })();
    }

    return () => {
      cancelled = true;
      if (activeDoc) {
        void (activeDoc as unknown as { destroy?: () => Promise<void> }).destroy?.();
      }
    };
  }, [book.id, book.isSample, book.format, book.isEncrypted]);

  // Keep auto-scroll refs fresh without tearing down the animation frame loop
  useEffect(() => {
    autoScrollRef.current.active = autoScrolling;
    autoScrollRef.current.dir = scrollDirection;
    autoScrollRef.current.speedPx = getScrollVelocityPxPerSec(settings.scrollSpeedLevel);
  }, [autoScrolling, scrollDirection, settings.scrollSpeedLevel]);

  // Smooth requestAnimationFrame scrolling loop (native display refresh rate: 60–100+ FPS)
  useEffect(() => {
    let rafId = 0;

    const tick = (now: number) => {
      const state = autoScrollRef.current;
      if (state.active) {
        const dt = state.lastTs ? Math.min((now - state.lastTs) / 1000, 0.05) : 0;
        const container = viewportRef.current;
        if (container && dt > 0) {
          state.fractional += state.speedPx * state.dir * dt;
          if (Math.abs(state.fractional) >= 0.5) {
            const delta = Math.trunc(state.fractional);
            state.fractional -= delta;
            container.scrollTop += delta;

            // Stop gracefully at end of scroll
            const atBottom = container.scrollTop + container.clientHeight >= container.scrollHeight - 2;
            const atTop = container.scrollTop <= 0;
            if ((state.dir === 1 && atBottom) || (state.dir === -1 && atTop)) {
              setAutoScrolling(false);
            }
          }
        }
      }
      state.lastTs = now;
      rafId = requestAnimationFrame(tick);
    };

    rafId = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(rafId);
  }, []);

  // Page-Lock scroll boundary handling (wheel snaps cleanly between pages at top/bottom boundary)
  const wheelLockCooldown = useRef(0);
  const handleWheel = (e: React.WheelEvent<HTMLDivElement>) => {
    if (settings.scrollMode !== 'pageLock') return;
    const container = viewportRef.current;
    if (!container) return;

    const now = Date.now();
    if (now < wheelLockCooldown.current) return;

    const atTop = container.scrollTop <= 2;
    const atBottom = container.scrollTop + container.clientHeight >= container.scrollHeight - 2;
    const step = settings.pageLayout === 'double' ? 2 : 1;

    if (e.deltaY > 28 && atBottom && book.currentPage < book.pageCount) {
      e.preventDefault();
      wheelLockCooldown.current = now + 260;
      onChangePage(Math.min(book.pageCount, book.currentPage + step));
      container.scrollTo({ top: 0, behavior: 'auto' });
    } else if (e.deltaY < -28 && atTop && book.currentPage > 1) {
      e.preventDefault();
      wheelLockCooldown.current = now + 260;
      onChangePage(Math.max(1, book.currentPage - step));
      container.scrollTo({ top: 0, behavior: 'auto' });
    }
  };

  // Search inside current book
  useEffect(() => {
    const q = searchQuery.trim().toLowerCase();
    if (!q) {
      setSearchResults([]);
      return;
    }

    if (book.samplePages) {
      const hits: Array<{ page: number; snippet: string }> = [];
      for (const p of book.samplePages) {
        const blob = [p.sectionTitle ?? '', ...p.paragraphs, p.callout?.body ?? ''].join(' ');
        const idx = blob.toLowerCase().indexOf(q);
        if (idx !== -1) {
          const start = Math.max(0, idx - 32);
          const snippet = blob.slice(start, start + 110);
          hits.push({ page: p.pageNumber, snippet: `${start > 0 ? '…' : ''}${snippet}…` });
        }
      }
      setSearchResults(hits);
      return;
    }

    if (pdfDoc) {
      let active = true;
      (async () => {
        const hits: Array<{ page: number; snippet: string }> = [];
        for (let p = 1; p <= Math.min(pdfDoc.numPages, 80); p++) {
          if (!active) return;
          const page = await pdfDoc.getPage(p);
          const content = await page.getTextContent();
          const joined = content.items
            .map((item) => ('str' in item ? item.str : ''))
            .join(' ');
          const idx = joined.toLowerCase().indexOf(q);
          if (idx !== -1) {
            const start = Math.max(0, idx - 30);
            hits.push({ page: p, snippet: `…${joined.slice(start, start + 100)}…` });
          }
        }
        if (active) setSearchResults(hits);
      })();
      return () => {
        active = false;
      };
    }
  }, [searchQuery, book.samplePages, pdfDoc]);

  const handleGoToPageSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const num = parseInt(pageInput, 10);
    if (!Number.isNaN(num)) {
      onChangePage(Math.max(1, Math.min(book.pageCount, num)));
      viewportRef.current?.scrollTo({ top: 0, behavior: 'smooth' });
      onSetGoToPageOpen(false);
    }
  };

  const handleTranslateClick = useCallback(async () => {
    const selection = window.getSelection()?.toString().trim();
    if (selection) {
      onOpenTranslate(selection, false);
      return;
    }
    if (book.samplePages) {
      const pageText = extractTextFromSamplePages(book.samplePages, book.currentPage);
      onOpenTranslate(pageText, Boolean(book.samplePages[book.currentPage - 1]?.isScannedPlate));
      return;
    }
    if (pdfDoc) {
      try {
        const page = await pdfDoc.getPage(book.currentPage);
        const content = await page.getTextContent();
        const joined = content.items
          .map((item) => ('str' in item ? item.str : ''))
          .join(' ')
          .trim();
        onOpenTranslate(joined, joined.length < 25);
        return;
      } catch {
        // Fallback below
      }
    }
    onOpenTranslate('', Boolean(book.hasScannedPlates));
  }, [book, pdfDoc, onOpenTranslate]);

  const bookBookmarks = useMemo(
    () => bookmarks.filter((b) => b.bookId === book.id).sort((a, b) => a.page - b.page),
    [bookmarks, book.id]
  );

  const isCurrentBookmarked = bookBookmarks.some((b) => b.page === book.currentPage);

  // Calculate exact rendered page display width based on Zoom / Fit Mode / Layout / Margins
  const availableWidth = Math.max(280, containerSize.width - settings.pageMargin * 2 - 24);
  const spreadGap = 20;
  const pageSlotWidth =
    settings.pageLayout === 'double'
      ? Math.max(260, (availableWidth - spreadGap) / 2)
      : Math.min(availableWidth, settings.columnWidth);

  const displayPageWidth = useMemo(() => {
    if (settings.fitMode === 'fitPage') {
      const maxHeight = Math.max(300, containerSize.height - 130);
      const fitByHeight = maxHeight * 0.75;
      return Math.min(pageSlotWidth, fitByHeight) * settings.zoom;
    }
    if (settings.fitMode === 'fitWidth') {
      return Math.min(pageSlotWidth, availableWidth) * settings.zoom;
    }
    return Math.min(1200, Math.max(300, 740 * settings.zoom));
  }, [settings.fitMode, settings.zoom, pageSlotWidth, availableWidth, containerSize.height]);

  // Visible pages for Page-Lock vs Continuous Scroll
  const visiblePageNumbers = useMemo(() => {
    if (settings.scrollMode === 'continuous') {
      return Array.from({ length: book.pageCount }, (_, i) => i + 1);
    }
    if (settings.pageLayout === 'double') {
      const first = book.currentPage;
      const list = [first];
      if (first + 1 <= book.pageCount) list.push(first + 1);
      return list;
    }
    return [book.currentPage];
  }, [settings.scrollMode, settings.pageLayout, book.currentPage, book.pageCount]);

  // Canvas surround color harmonizes gently with active reading mode
  const stageBgClass =
    settings.readingMode === 'pureDark'
      ? 'bg-black'
      : settings.readingMode === 'fullInvert'
        ? 'bg-[#090b10]'
        : settings.readingMode === 'custom'
          ? ''
          : 'bg-slate-200/65 dark:bg-[#0e1116]';

  const toolbarShown = settings.toolbarVisible && !focusMode;
  const stepPages = settings.pageLayout === 'double' ? 2 : 1;

  return (
    <div
      className="flex-1 h-full flex flex-col relative overflow-hidden"
      data-testid="reader-view"
      data-reading-mode={settings.readingMode}
    >
      {/* Minimal Top Toolbar */}
      {toolbarShown ? (
        <header
          className={`acrylic-panel z-30 flex items-center justify-between gap-2 px-3 border-x-0 border-t-0 shrink-0 transition-all duration-150 ${
            settings.toolbarCompact ? 'h-11' : 'h-13'
          }`}
        >
          {/* Left: Back + Title */}
          <div className="flex items-center gap-2 min-w-0">
            <button
              type="button"
              onClick={onBackToLibrary}
              title="Back to Library"
              aria-label="Back to Library"
              className="p-2 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors shrink-0"
            >
              <ArrowLeft className="w-4 h-4" />
            </button>
            <div className="min-w-0">
              <p className="text-[13.5px] font-semibold text-slate-900 dark:text-white truncate max-w-[200px] lg:max-w-[280px]">
                {book.title}
              </p>
              <p className="text-[11px] font-mono tabular-nums text-slate-500 dark:text-slate-400 whitespace-nowrap leading-none mt-0.5">
                {book.format} · {READING_MODE_META[settings.readingMode].shortLabel}
              </p>
            </div>
          </div>

          {/* Center: Compact Navigation + Zoom */}
          <div className="hidden md:flex items-center gap-1 shrink-0">
            <button
              type="button"
              onClick={() => {
                onChangePage(Math.max(1, book.currentPage - stepPages));
                viewportRef.current?.scrollTo({ top: 0, behavior: 'auto' });
              }}
              disabled={book.currentPage <= 1}
              title="Previous page"
              aria-label="Previous page"
              className="p-1.5 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 disabled:opacity-35 transition-colors"
            >
              <ChevronLeft className="w-4 h-4" />
            </button>

            <button
              type="button"
              onClick={() => onSetGoToPageOpen(true)}
              title={`Go to page (${settings.shortcuts.goToPage})`}
              aria-label="Go to page"
              className="px-2.5 py-1 rounded-md text-[12.5px] font-mono tabular-nums text-slate-800 dark:text-slate-100 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors whitespace-nowrap"
            >
              {book.currentPage} / {book.pageCount}
            </button>

            <button
              type="button"
              onClick={() => {
                onChangePage(Math.min(book.pageCount, book.currentPage + stepPages));
                viewportRef.current?.scrollTo({ top: 0, behavior: 'auto' });
              }}
              disabled={book.currentPage >= book.pageCount}
              title="Next page"
              aria-label="Next page"
              className="p-1.5 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 disabled:opacity-35 transition-colors"
            >
              <ChevronRight className="w-4 h-4" />
            </button>

            <span className="h-4 w-px bg-slate-900/12 dark:bg-white/14 mx-1.5" aria-hidden="true" />

            <button
              type="button"
              onClick={() =>
                onUpdateSettings({
                  fitMode: 'manual',
                  zoom: Math.max(0.55, Number((settings.zoom - 0.12).toFixed(2))),
                })
              }
              title="Zoom out"
              aria-label="Zoom out"
              className="p-1.5 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors"
            >
              <ZoomOut className="w-4 h-4" />
            </button>
            <span className="text-[12px] font-mono tabular-nums text-slate-600 dark:text-slate-300 min-w-[42px] text-center">
              {Math.round(settings.zoom * 100)}%
            </span>
            <button
              type="button"
              onClick={() =>
                onUpdateSettings({
                  fitMode: 'manual',
                  zoom: Math.min(2.2, Number((settings.zoom + 0.12).toFixed(2))),
                })
              }
              title="Zoom in"
              aria-label="Zoom in"
              className="p-1.5 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors"
            >
              <ZoomIn className="w-4 h-4" />
            </button>

            <button
              type="button"
              onClick={() =>
                onUpdateSettings({
                  fitMode: settings.fitMode === 'fitWidth' ? 'fitPage' : 'fitWidth',
                  zoom: 1,
                })
              }
              title={`Current fit: ${settings.fitMode === 'fitPage' ? 'Fit Page' : 'Fit Width'} — click to toggle`}
              className="px-2 py-1 rounded-md text-[11.5px] font-medium text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 whitespace-nowrap"
            >
              {settings.fitMode === 'fitPage' ? 'Fit Page' : 'Fit Width'}
            </button>
          </div>

          {/* Right: Modes, Layout, Search, Bookmark, Translate, Settings, Hide */}
          <div className="flex items-center gap-0.5 shrink-0">
            {/* Quick Reading Mode Popover Trigger */}
            <div className="relative">
              <button
                type="button"
                onClick={() => {
                  setModePopoverOpen((v) => !v);
                  setShowBookmarksMenu(false);
                }}
                title={`Reading Mode (${settings.shortcuts.cycleReadingMode})`}
                aria-label="Reading mode menu"
                aria-expanded={modePopoverOpen}
                className={`p-2 rounded-lg transition-colors ${
                  settings.readingMode !== 'original'
                    ? 'bg-[#0067c0]/12 dark:bg-[#4cc2ff]/16 text-[#0055a0] dark:text-[#70d0ff]'
                    : 'text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8'
                }`}
              >
                <SunMoon className="w-4 h-4" />
              </button>

              {modePopoverOpen && (
                <div className="acrylic-elevated absolute right-0 top-11 w-[264px] rounded-xl p-2 z-50 animate-modal-in">
                  <p className="px-2.5 pt-1 pb-1.5 text-[11.5px] font-semibold text-slate-500 dark:text-slate-400">
                    Full-Page Reading Modes
                  </p>
                  <div className="flex flex-col gap-0.5">
                    {READING_MODES_ORDER.map((m) => {
                      const active = settings.readingMode === m;
                      return (
                        <button
                          key={m}
                          type="button"
                          onClick={() => {
                            onUpdateSettings({ readingMode: m });
                            setModePopoverOpen(false);
                          }}
                          className={`text-left px-2.5 py-2 rounded-lg transition-colors ${
                            active
                              ? 'bg-[#0067c0]/12 dark:bg-[#4cc2ff]/16 text-[#0055a0] dark:text-[#70d0ff]'
                              : 'text-slate-800 dark:text-slate-200 hover:bg-slate-900/5 dark:hover:bg-white/6'
                          }`}
                        >
                          <p className="text-[13px] font-semibold leading-tight">
                            {READING_MODE_META[m].label}
                          </p>
                          <p className="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5 leading-snug">
                            {READING_MODE_META[m].description}
                          </p>
                        </button>
                      );
                    })}
                  </div>
                </div>
              )}
            </div>

            <button
              type="button"
              onClick={() =>
                onUpdateSettings({ pageLayout: settings.pageLayout === 'single' ? 'double' : 'single' })
              }
              title={settings.pageLayout === 'single' ? 'Switch to Two Page spread' : 'Switch to Single Page'}
              aria-label="Toggle page layout"
              className={`p-2 rounded-lg transition-colors ${
                settings.pageLayout === 'double'
                  ? 'bg-[#0067c0]/12 dark:bg-[#4cc2ff]/16 text-[#0055a0] dark:text-[#70d0ff]'
                  : 'text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8'
              }`}
            >
              {settings.pageLayout === 'double' ? (
                <Columns2 className="w-4 h-4" />
              ) : (
                <FileText className="w-4 h-4" />
              )}
            </button>

            <button
              type="button"
              onClick={() => onSetSearchOpen(!searchOpen)}
              title={`Search in book (${settings.shortcuts.search})`}
              aria-label="Search in book"
              className={`p-2 rounded-lg transition-colors ${
                searchOpen
                  ? 'bg-[#0067c0]/12 dark:bg-[#4cc2ff]/16 text-[#0055a0] dark:text-[#70d0ff]'
                  : 'text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8'
              }`}
            >
              <Search className="w-4 h-4" />
            </button>

            {/* Bookmark toggle + list */}
            <div className="relative">
              <button
                type="button"
                onClick={() => onToggleBookmark(book.currentPage)}
                onContextMenu={(e) => {
                  e.preventDefault();
                  setShowBookmarksMenu((v) => !v);
                }}
                title={`${isCurrentBookmarked ? 'Remove bookmark' : 'Bookmark page'} (${settings.shortcuts.bookmark})`}
                aria-label={isCurrentBookmarked ? 'Remove bookmark on current page' : 'Bookmark current page'}
                className={`p-2 rounded-lg transition-colors ${
                  isCurrentBookmarked
                    ? 'text-[#0067c0] dark:text-[#4cc2ff] bg-[#0067c0]/10 dark:bg-[#4cc2ff]/12'
                    : 'text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8'
                }`}
              >
                <BookmarkIcon className={`w-4 h-4 ${isCurrentBookmarked ? 'fill-current' : ''}`} />
              </button>
              {showBookmarksMenu && bookBookmarks.length > 0 && (
                <div className="acrylic-elevated absolute right-0 top-11 w-56 rounded-xl p-2 z-50">
                  {bookBookmarks.map((bm) => (
                    <button
                      key={bm.id}
                      type="button"
                      onClick={() => {
                        onChangePage(bm.page);
                        setShowBookmarksMenu(false);
                      }}
                      className="w-full text-left px-2.5 py-1.5 rounded-lg text-[12.5px] hover:bg-slate-900/6 dark:hover:bg-white/8 text-slate-800 dark:text-slate-200"
                    >
                      Page {bm.page} · {bm.label}
                    </button>
                  ))}
                </div>
              )}
            </div>

            <button
              type="button"
              onClick={() => void handleTranslateClick()}
              title="Translate selected text or current page (asks permission first)"
              aria-label="Translate text"
              className="p-2 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors"
            >
              <Languages className="w-4 h-4" />
            </button>

            <button
              type="button"
              onClick={onOpenSettingsPanel}
              title="Reading Control Center (Top 15 Settings)"
              aria-label="Open reading settings"
              className="p-2 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors"
            >
              <SlidersHorizontal className="w-4 h-4" />
            </button>

            <button
              type="button"
              onClick={onToggleFocusMode}
              title={`Focus Reading Mode (${settings.shortcuts.toggleFocus})`}
              aria-label="Toggle focus mode"
              className="p-2 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors"
            >
              <EyeOff className="w-4 h-4" />
            </button>

            <button
              type="button"
              onClick={onToggleFullscreen}
              title={`Fullscreen (${settings.shortcuts.fullscreen})`}
              aria-label={isFullscreen ? 'Exit fullscreen' : 'Enter fullscreen'}
              className="p-2 rounded-lg text-slate-700 dark:text-slate-200 hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors"
            >
              {isFullscreen ? <Minimize2 className="w-4 h-4" /> : <Maximize2 className="w-4 h-4" />}
            </button>

            <button
              type="button"
              onClick={() => onUpdateSettings({ toolbarVisible: false })}
              title={`Hide toolbar (${settings.shortcuts.toggleToolbar})`}
              aria-label="Hide toolbar"
              className="px-2 py-1.5 ml-0.5 rounded-lg text-[11.5px] font-medium text-slate-500 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-900/6 dark:hover:bg-white/8 whitespace-nowrap"
            >
              Hide
            </button>
          </div>
        </header>
      ) : (
        /* Easy Restore Floating Control when toolbar is hidden or in Focus Mode */
        <div className="absolute top-3 right-4 z-40 flex items-center gap-1.5">
          <button
            type="button"
            onClick={() => {
              onUpdateSettings({ toolbarVisible: true });
              if (focusMode) onToggleFocusMode();
            }}
            aria-label="Show toolbar controls"
            title={`Restore controls (${settings.shortcuts.toggleToolbar})`}
            className="acrylic-elevated px-3.5 py-1.5 rounded-full text-[12px] font-semibold text-slate-900 dark:text-white hover:scale-[1.02] transition-transform whitespace-nowrap"
          >
            Show Controls
          </button>
        </div>
      )}

      {/* In-Book Search Bar */}
      {searchOpen && (
        <div className="acrylic-panel border-x-0 border-t-0 px-4 py-2.5 z-20 flex flex-col gap-2 shrink-0">
          <div className="flex items-center gap-2 max-w-xl">
            <Search className="w-4 h-4 text-slate-400 shrink-0" />
            <input
              type="search"
              autoFocus
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder="Find text in this book..."
              aria-label="Search inside book"
              className="flex-1 h-8 px-2.5 text-[13px] rounded-md bg-white/85 dark:bg-white/8 border border-slate-900/12 dark:border-white/12 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-[#0067c0]/40"
            />
            <span className="text-[12px] font-mono tabular-nums text-slate-500 dark:text-slate-400 whitespace-nowrap">
              {searchQuery ? `${searchResults.length} hits` : ''}
            </span>
            <button
              type="button"
              onClick={() => onSetSearchOpen(false)}
              aria-label="Close search"
              className="p-1 text-slate-500 hover:text-slate-900 dark:hover:text-white"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
          {searchQuery && searchResults.length > 0 && (
            <div className="flex flex-wrap gap-1.5 max-h-24 overflow-y-auto">
              {searchResults.slice(0, 8).map((hit) => (
                <button
                  key={`${hit.page}-${hit.snippet.slice(0, 12)}`}
                  type="button"
                  onClick={() => onChangePage(hit.page)}
                  className="px-2.5 py-1 rounded-md text-[12px] bg-white/80 dark:bg-white/8 hover:bg-[#0067c0]/12 dark:hover:bg-[#4cc2ff]/16 text-slate-800 dark:text-slate-200 border border-slate-900/8 dark:border-white/10 truncate max-w-xs"
                >
                  <span className="font-mono font-semibold mr-1.5">p.{hit.page}</span>
                  {hit.snippet}
                </button>
              ))}
            </div>
          )}
        </div>
      )}

      {/* Main Reading Canvas */}
      <div
        ref={viewportRef}
        onWheel={handleWheel}
        className={`flex-1 overflow-y-auto overflow-x-auto transition-colors duration-200 ${stageBgClass}`}
        style={{
          padding: `${settings.pageMargin}px`,
          backgroundColor:
            settings.readingMode === 'custom' ? settings.customBackground : undefined,
        }}
      >
        {loadError ? (
          <div className="max-w-lg mx-auto mt-16 acrylic-elevated rounded-2xl p-8 text-center">
            <p className="text-[16px] font-semibold text-slate-900 dark:text-white">
              Unable to Open Document
            </p>
            <p className="text-[13.5px] text-slate-600 dark:text-slate-300 mt-2 leading-relaxed">
              {loadError}
            </p>
            <button
              type="button"
              onClick={onBackToLibrary}
              className="mt-5 px-4 py-2 rounded-lg bg-[#0067c0] text-white text-[13px] font-semibold"
            >
              Return to Library
            </button>
          </div>
        ) : (
          <div
            className={`mx-auto flex justify-center pb-24 ${
              settings.scrollMode === 'continuous'
                ? 'flex-col items-center gap-7'
                : settings.pageLayout === 'double'
                  ? 'flex-row flex-wrap items-start gap-5'
                  : 'flex-col items-center'
            }`}
          >
            {visiblePageNumbers.map((pageNum) => (
              <PageCanvasSurface
                key={`${book.id}-${pageNum}`}
                book={book}
                pageNumber={pageNum}
                pdfDoc={pdfDoc}
                settings={settings}
                displayWidth={displayPageWidth}
                isBookmarked={bookBookmarks.some((b) => b.page === pageNum)}
              />
            ))}
          </div>
        )}
      </div>

      {/* Floating Bottom Auto-Scroll & Reading Mode Control Pill */}
      {toolbarShown && (
        <div
          aria-label="Smooth scroll controls"
          className="absolute bottom-4 left-1/2 -translate-x-1/2 z-30 acrylic-elevated rounded-full px-3 py-1.5 flex items-center gap-2 max-w-[94%] overflow-x-auto"
        >
          <button
            type="button"
            onClick={() => {
              if (autoScrolling) {
                setAutoScrolling(false);
              } else {
                setScrollDirection(1);
                setAutoScrolling(true);
              }
            }}
            title={autoScrolling ? 'Pause auto-scroll' : 'Start smooth auto-scroll'}
            aria-label={autoScrolling ? 'Pause auto-scroll' : 'Start auto-scroll'}
            className={`p-1.5 rounded-full transition-colors shrink-0 ${
              autoScrolling && scrollDirection === 1
                ? 'bg-[#0067c0] text-white dark:bg-[#4cc2ff] dark:text-slate-950'
                : 'text-slate-700 dark:text-slate-200 hover:bg-slate-900/8 dark:hover:bg-white/10'
            }`}
          >
            {autoScrolling && scrollDirection === 1 ? (
              <Pause className="w-3.5 h-3.5" />
            ) : (
              <Play className="w-3.5 h-3.5" />
            )}
          </button>

          <button
            type="button"
            onClick={() => {
              setScrollDirection(-1);
              setAutoScrolling(true);
            }}
            title="Reverse scroll"
            aria-label="Reverse auto-scroll"
            className={`p-1.5 rounded-full transition-colors shrink-0 ${
              autoScrolling && scrollDirection === -1
                ? 'bg-[#0067c0] text-white dark:bg-[#4cc2ff] dark:text-slate-950'
                : 'text-slate-700 dark:text-slate-200 hover:bg-slate-900/8 dark:hover:bg-white/10'
            }`}
          >
            <RotateCcw className="w-3.5 h-3.5" />
          </button>

          {autoScrolling && (
            <button
              type="button"
              onClick={() => setAutoScrolling(false)}
              title="Stop auto-scroll"
              aria-label="Stop auto-scroll"
              className="p-1.5 rounded-full text-slate-700 dark:text-slate-200 hover:bg-slate-900/8 dark:hover:bg-white/10 shrink-0"
            >
              <Square className="w-3 h-3 fill-current" />
            </button>
          )}

          <div className="flex items-center gap-2 px-1 shrink-0">
            <span className="text-[11px] font-medium text-slate-500 dark:text-slate-400">Speed</span>
            <input
              type="range"
              min={1}
              max={10}
              step={1}
              value={settings.scrollSpeedLevel}
              onChange={(e) => onUpdateSettings({ scrollSpeedLevel: Number(e.target.value) })}
              aria-label="Scroll speed level"
              className="fluent-slider w-20"
            />
            <span className="text-[11.5px] font-mono tabular-nums text-slate-700 dark:text-slate-200 w-5 text-right">
              {settings.scrollSpeedLevel}
            </span>
          </div>

          <span className="h-4 w-px bg-slate-900/12 dark:bg-white/14 shrink-0" aria-hidden="true" />

          <button
            type="button"
            onClick={() =>
              onUpdateSettings({
                scrollMode: settings.scrollMode === 'pageLock' ? 'continuous' : 'pageLock',
              })
            }
            className="px-2.5 py-1 rounded-full text-[11.5px] font-medium text-slate-700 dark:text-slate-200 hover:bg-slate-900/8 dark:hover:bg-white/10 transition-colors whitespace-nowrap shrink-0"
          >
            {settings.scrollMode === 'pageLock' ? 'Page-Lock' : 'Continuous'}
          </button>

          <button
            type="button"
            onClick={() =>
              onUpdateSettings({
                readingMode: settings.readingMode === 'fullInvert' ? 'original' : 'fullInvert',
              })
            }
            className={`px-2.5 py-1 rounded-full text-[11.5px] font-semibold transition-colors whitespace-nowrap shrink-0 ${
              settings.readingMode === 'fullInvert'
                ? 'bg-[#0067c0] text-white dark:bg-[#4cc2ff] dark:text-slate-950'
                : 'text-slate-700 dark:text-slate-200 hover:bg-slate-900/8 dark:hover:bg-white/10'
            }`}
          >
            {settings.readingMode === 'fullInvert' ? 'Inverted' : 'Invert Page'}
          </button>
        </div>
      )}

      {/* Direct Page Navigation Modal (Ctrl+G) */}
      {goToPageOpen && (
        <div
          className="fixed inset-0 z-50 bg-slate-950/35 backdrop-blur-sm flex items-center justify-center p-4"
          onClick={() => onSetGoToPageOpen(false)}
        >
          <form
            onSubmit={handleGoToPageSubmit}
            onClick={(e) => e.stopPropagation()}
            className="acrylic-elevated rounded-2xl p-6 w-full max-w-xs animate-modal-in"
          >
            <h2 className="text-[16px] font-semibold text-slate-900 dark:text-white">Go to Page</h2>
            <p className="text-[12.5px] text-slate-500 dark:text-slate-400 mt-1 tabular-nums">
              Enter a page number between 1 and {book.pageCount}
            </p>
            <input
              type="number"
              min={1}
              max={book.pageCount}
              autoFocus
              value={pageInput}
              onChange={(e) => setPageInput(e.target.value)}
              aria-label="Target page number"
              className="mt-4 w-full h-10 px-3 rounded-lg font-mono tabular-nums text-[15px] bg-white dark:bg-slate-900 border border-slate-900/15 dark:border-white/15 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-[#0067c0]"
            />
            <div className="mt-4 flex justify-end gap-2">
              <button
                type="button"
                onClick={() => onSetGoToPageOpen(false)}
                className="px-3.5 py-2 rounded-lg text-[13px] font-medium text-slate-600 dark:text-slate-300 hover:bg-slate-900/6 dark:hover:bg-white/8"
              >
                Cancel
              </button>
              <button
                type="submit"
                className="px-4 py-2 rounded-lg text-[13px] font-semibold bg-[#0067c0] dark:bg-[#4cc2ff] text-white dark:text-slate-950"
              >
                Jump
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
