import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AboutView } from './components/AboutView';
import { LibraryView } from './components/LibraryView';
import { ReaderView } from './components/ReaderView';
import { SettingsPanel } from './components/SettingsPanel';
import { Sidebar } from './components/Sidebar';
import { TranslateModal } from './components/TranslateModal';
import { WindowsPackageView } from './components/WindowsPackageView';
import type {
  AppView,
  Bookmark,
  BookItem,
  LibraryFolder,
  ReaderSettings,
  ReadingHistoryEntry,
  ReadingMode,
  RejectedFileNotice,
} from './types/studyZone';
import { READING_MODE_META } from './utils/colorEngine';
import { classifyFileExtension, cleanBookTitle, eventToShortcutString } from './utils/libraryUtils';
import { inspectImportedBookFile } from './utils/parsers';
import { attachSamplePages, INITIAL_FOLDERS, INITIAL_SAMPLE_BOOKS } from './utils/sampleBooks';
import {
  deleteBookBlob,
  loadStoredBookmarks,
  loadStoredBooks,
  loadStoredFolders,
  loadStoredHistory,
  loadStoredSettings,
  loadTranslateConsent,
  saveBookBlob,
  saveStoredBookmarks,
  saveStoredBooks,
  saveStoredFolders,
  saveStoredHistory,
  saveStoredSettings,
  saveTranslateConsent,
} from './utils/storage';

const CYCLE_MODES: ReadingMode[] = [
  'original',
  'pureDark',
  'eyeProtection',
  'fullInvert',
  'sepia',
  'grayscale',
];

export default function App() {
  const [books, setBooks] = useState<BookItem[]>(() => {
    const stored = loadStoredBooks();
    if (stored && stored.length > 0) {
      return attachSamplePages(stored);
    }
    return INITIAL_SAMPLE_BOOKS;
  });

  const [folders, setFolders] = useState<LibraryFolder[]>(() => {
    const stored = loadStoredFolders();
    return stored && stored.length > 0 ? stored : INITIAL_FOLDERS;
  });

  const [bookmarks, setBookmarks] = useState<Bookmark[]>(() => loadStoredBookmarks());
  const [history, setHistory] = useState<ReadingHistoryEntry[]>(() => loadStoredHistory());
  const [settings, setSettings] = useState<ReaderSettings>(() => loadStoredSettings());
  const [translateConsent, setTranslateConsent] = useState<boolean>(() => loadTranslateConsent());

  const [activeView, setActiveView] = useState<AppView>('library');
  const [activeBookId, setActiveBookId] = useState<string | null>(null);
  const [isFullscreen, setIsFullscreen] = useState(false);
  const [focusMode, setFocusMode] = useState(false);
  const [settingsDrawerOpen, setSettingsDrawerOpen] = useState(false);
  const [searchOpen, setSearchOpen] = useState(false);
  const [goToPageOpen, setGoToPageOpen] = useState(false);
  const [rejectedNotices, setRejectedNotices] = useState<RejectedFileNotice[]>([]);
  const [toast, setToast] = useState<string | null>(null);

  const [translateState, setTranslateState] = useState<{
    open: boolean;
    text: string;
    isScanned: boolean;
  }>({ open: false, text: '', isScanned: false });

  const toastTimerRef = useRef<number | null>(null);
  const showToast = useCallback((msg: string) => {
    setToast(msg);
    if (toastTimerRef.current) window.clearTimeout(toastTimerRef.current);
    toastTimerRef.current = window.setTimeout(() => setToast(null), 2600);
  }, []);

  // Persist locally (offline-first)
  useEffect(() => saveStoredBooks(books), [books]);
  useEffect(() => saveStoredFolders(folders), [folders]);
  useEffect(() => saveStoredBookmarks(bookmarks), [bookmarks]);
  useEffect(() => saveStoredHistory(history), [history]);
  useEffect(() => saveStoredSettings(settings), [settings]);
  useEffect(() => saveTranslateConsent(translateConsent), [translateConsent]);

  // Apply Light / Dark / Color / Auto theme, UI Style, and Accent Color System on <html>
  useEffect(() => {
    const root = document.documentElement;
    const mq = window.matchMedia('(prefers-color-scheme: dark)');

    const applyTheme = () => {
      const useDark =
        settings.theme === 'dark' ||
        (settings.theme === 'auto' && mq.matches);
      root.classList.toggle('dark', useDark);
      root.dataset.colorMode = settings.theme;
      root.dataset.uiStyle = settings.uiStyle ?? 'blurGlass';
      root.dataset.accent = settings.uiAccent ?? 'sapphire';
    };

    applyTheme();
    mq.addEventListener('change', applyTheme);
    return () => mq.removeEventListener('change', applyTheme);
  }, [settings.theme, settings.uiStyle, settings.uiAccent]);

  // Sync fullscreen state
  useEffect(() => {
    const handler = () => setIsFullscreen(Boolean(document.fullscreenElement));
    document.addEventListener('fullscreenchange', handler);
    return () => document.removeEventListener('fullscreenchange', handler);
  }, []);

  const activeBook = useMemo(
    () => books.find((b) => b.id === activeBookId) ?? null,
    [books, activeBookId]
  );

  const updateSettings = useCallback((patch: Partial<ReaderSettings>) => {
    setSettings((prev) => ({ ...prev, ...patch }));
  }, []);

  const openBook = useCallback(
    (book: BookItem, overridePage?: number) => {
      const now = Date.now();
      const targetPage = overridePage ?? book.currentPage;

      setActiveBookId(book.id);
      setActiveView('reader');
      setSearchOpen(false);
      setGoToPageOpen(false);

      setBooks((prev) =>
        prev.map((b) =>
          b.id === book.id
            ? {
                ...b,
                currentPage: targetPage,
                lastOpenedAt: now,
              }
            : b
        )
      );

      setHistory((prev) => {
        const deduped = prev.filter((h) => !(h.bookId === book.id && now - h.openedAt < 120000));
        return [
          {
            id: `hist-${now}-${Math.random().toString(36).slice(2, 6)}`,
            bookId: book.id,
            bookTitle: book.title,
            format: book.format,
            page: targetPage,
            totalPages: book.pageCount,
            openedAt: now,
          },
          ...deduped,
        ].slice(0, 100);
      });
    },
    []
  );

  const handleChangePage = useCallback(
    (page: number) => {
      if (!activeBookId) return;
      if (!settings.autoSavePosition) {
        setBooks((prev) =>
          prev.map((b) => (b.id === activeBookId ? { ...b, currentPage: page } : b))
        );
        return;
      }
      setBooks((prev) =>
        prev.map((b) =>
          b.id === activeBookId ? { ...b, currentPage: page, lastOpenedAt: Date.now() } : b
        )
      );
    },
    [activeBookId, settings.autoSavePosition]
  );

  const handleToggleFavorite = useCallback((bookId: string) => {
    setBooks((prev) =>
      prev.map((b) => (b.id === bookId ? { ...b, isFavorite: !b.isFavorite } : b))
    );
  }, []);

  const handleRemoveBook = useCallback(
    async (bookId: string) => {
      setBooks((prev) => prev.filter((b) => b.id !== bookId));
      setBookmarks((prev) => prev.filter((bm) => bm.bookId !== bookId));
      if (activeBookId === bookId) {
        setActiveBookId(null);
        setActiveView('library');
      }
      try {
        await deleteBookBlob(bookId);
      } catch {
        // Ignore IDB deletion errors
      }
      showToast('Book removed from library');
    },
    [activeBookId, showToast]
  );

  const handleToggleBookmark = useCallback(
    (page: number) => {
      if (!activeBook) return;
      setBookmarks((prev) => {
        const existing = prev.find((b) => b.bookId === activeBook.id && b.page === page);
        if (existing) {
          showToast(`Bookmark removed from page ${page}`);
          return prev.filter((b) => b.id !== existing.id);
        }
        showToast(`Bookmarked page ${page}`);
        return [
          {
            id: `bm-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
            bookId: activeBook.id,
            page,
            label: `${activeBook.title.slice(0, 28)}`,
            createdAt: Date.now(),
          },
          ...prev,
        ];
      });
    },
    [activeBook, showToast]
  );

  const handleToggleFullscreen = useCallback(() => {
    if (!document.fullscreenElement) {
      void document.documentElement.requestFullscreen?.().catch(() => {});
    } else {
      void document.exitFullscreen?.().catch(() => {});
    }
  }, []);

  const handleImportFiles = useCallback(
    async (fileList: FileList | File[], folderName?: string) => {
      const files = Array.from(fileList);
      if (files.length === 0) return;

      let folderId = folders[0]?.id ?? 'folder-imports';
      if (folderName) {
        const existingFolder = folders.find((f) => f.name.toLowerCase() === folderName.toLowerCase());
        if (existingFolder) {
          folderId = existingFolder.id;
        } else {
          const newFolder: LibraryFolder = {
            id: `folder-${Date.now()}`,
            name: folderName,
            pathLabel: `Local Folder · ${folderName}`,
            bookCount: 0,
            addedAt: Date.now(),
            lastScannedAt: Date.now(),
          };
          folderId = newFolder.id;
          setFolders((prev) => [newFolder, ...prev]);
        }
      }

      const newlyAdded: BookItem[] = [];
      const notices: RejectedFileNotice[] = [];

      const palettes: Array<[string, string]> = [
        ['#14365d', '#0067c0'],
        ['#263238', '#455a64'],
        ['#3c2f2f', '#6b4f3a'],
        ['#1e3a3a', '#2c6e6e'],
        ['#2d243b', '#524472'],
      ];

      for (const file of files) {
        const classification = classifyFileExtension(file.name);
        if (!classification.supported || classification.format === 'UNKNOWN') {
          notices.push({
            fileName: file.name,
            extension: classification.extension,
            reason: classification.reason ?? 'Unsupported format.',
            timestamp: Date.now(),
          });
          continue;
        }

        const format = classification.format as BookItem['format'];
        const fallbackTitle = cleanBookTitle(file.name);

        try {
          const parsed = await inspectImportedBookFile(file, format, fallbackTitle);
          const id = `book-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;

          if (format === 'PDF' && !parsed.isEncrypted) {
            await saveBookBlob(id, file);
          }

          const palette = palettes[Math.floor(Math.random() * palettes.length)];
          newlyAdded.push({
            id,
            title: parsed.title || fallbackTitle,
            author: parsed.author || 'Imported Book',
            format,
            folderId,
            coverAccent: palette[1],
            coverPalette: palette,
            pageCount: Math.max(1, parsed.pageCount),
            currentPage: 1,
            lastOpenedAt: null,
            addedAt: Date.now(),
            fileSizeBytes: file.size,
            isFavorite: false,
            isSample: false,
            category: 'Imported',
            description: parsed.isEncrypted
              ? 'Encrypted or DRM-protected PDF. Study Zone does not bypass DRM.'
              : `Imported ${format} document stored locally on this device.`,
            samplePages: parsed.pages,
            isEncrypted: parsed.isEncrypted,
          });
        } catch {
          notices.push({
            fileName: file.name,
            extension: classification.extension,
            reason: 'Could not read this file. It may be corrupted or DRM-protected.',
            timestamp: Date.now(),
          });
        }
      }

      if (newlyAdded.length > 0) {
        setBooks((prev) => [...newlyAdded, ...prev]);
        showToast(
          `Added ${newlyAdded.length} ${newlyAdded.length === 1 ? 'book' : 'books'} locally`
        );
      }
      if (notices.length > 0) {
        setRejectedNotices((prev) => [...notices, ...prev].slice(0, 6));
      }
    },
    [folders, showToast]
  );

  // Global configurable keyboard shortcuts
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      const target = e.target as HTMLElement | null;
      const inInput =
        target &&
        (target.tagName === 'INPUT' ||
          target.tagName === 'TEXTAREA' ||
          target.tagName === 'SELECT' ||
          target.isContentEditable);

      const combo = eventToShortcutString(e);
      if (!combo) return;

      const s = settings.shortcuts;
      const match = (binding: string) => combo.toLowerCase() === binding.trim().toLowerCase();

      if (match(s.fullscreen)) {
        e.preventDefault();
        handleToggleFullscreen();
        return;
      }

      if (inInput) return;

      if (match(s.toggleToolbar)) {
        e.preventDefault();
        updateSettings({ toolbarVisible: !settings.toolbarVisible });
      } else if (match(s.toggleFocus) && activeView === 'reader') {
        e.preventDefault();
        setFocusMode((v) => !v);
      } else if (match(s.search) && activeView === 'reader') {
        e.preventDefault();
        setSearchOpen((v) => !v);
      } else if (match(s.goToPage) && activeView === 'reader') {
        e.preventDefault();
        setGoToPageOpen((v) => !v);
      } else if (match(s.bookmark) && activeView === 'reader' && activeBook) {
        e.preventDefault();
        handleToggleBookmark(activeBook.currentPage);
      } else if (match(s.cycleReadingMode) && activeView === 'reader') {
        e.preventDefault();
        const idx = CYCLE_MODES.indexOf(settings.readingMode);
        const next = CYCLE_MODES[(idx + 1) % CYCLE_MODES.length];
        updateSettings({ readingMode: next });
        showToast(`Mode: ${READING_MODE_META[next].label}`);
      } else if (activeView === 'reader' && activeBook) {
        const step = settings.pageLayout === 'double' ? 2 : 1;
        if (match(s.nextPage)) {
          e.preventDefault();
          handleChangePage(Math.min(activeBook.pageCount, activeBook.currentPage + step));
        } else if (match(s.prevPage)) {
          e.preventDefault();
          handleChangePage(Math.max(1, activeBook.currentPage - step));
        }
      }
    };

    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [
    settings.shortcuts,
    settings.toolbarVisible,
    settings.readingMode,
    settings.pageLayout,
    activeView,
    activeBook,
    handleToggleFullscreen,
    handleToggleBookmark,
    handleChangePage,
    updateSettings,
    showToast,
  ]);

  const favoritesCount = useMemo(() => books.filter((b) => b.isFavorite).length, [books]);

  const hideSidebar = activeView === 'reader' && focusMode;

  return (
    <div className="mica-canvas h-screen w-screen overflow-hidden flex text-slate-900 dark:text-slate-100">
      {!hideSidebar && (
        <Sidebar
          activeView={activeView}
          collapsed={settings.sidebarCollapsed}
          onSelectView={(view) => {
            if (view === 'reader' && !activeBook) return;
            setFocusMode(false);
            setActiveView(view);
          }}
          onToggleCollapse={() => updateSettings({ sidebarCollapsed: !settings.sidebarCollapsed })}
          hasActiveBook={Boolean(activeBook)}
          favoritesCount={favoritesCount}
          theme={settings.theme}
          uiStyle={settings.uiStyle}
          onChangeTheme={(theme) => updateSettings({ theme })}
          onToggleNeon={() => {
            const next = settings.uiStyle === 'neonGaming' ? 'blurGlass' : 'neonGaming';
            updateSettings({
              uiStyle: next,
              ...(next === 'neonGaming' && settings.theme === 'light' ? { theme: 'dark' } : {}),
            });
            showToast(next === 'neonGaming' ? 'Neon Gaming Style active' : 'Blur Glass Style active');
          }}
        />
      )}

      <main className="flex-1 min-w-0 h-full flex overflow-hidden relative">
        {(activeView === 'library' ||
          activeView === 'recent' ||
          activeView === 'favorites' ||
          activeView === 'history' ||
          activeView === 'folders') && (
          <LibraryView
            mode={activeView}
            books={books}
            folders={folders}
            history={history}
            rejectedNotices={rejectedNotices}
            onDismissNotice={(idx) =>
              setRejectedNotices((prev) => prev.filter((_, i) => i !== idx))
            }
            onOpenBook={(book) => openBook(book)}
            onToggleFavorite={handleToggleFavorite}
            onRemoveBook={(id) => void handleRemoveBook(id)}
            onImportFiles={(files, folderName) => void handleImportFiles(files, folderName)}
            onAddFolderPath={() => setActiveView('library')}
            onRemoveFolder={(folderId) => {
              setFolders((prev) => prev.filter((f) => f.id !== folderId));
              showToast('Folder removed from watched list');
            }}
            onClearHistory={() => {
              setHistory([]);
              showToast('Reading history cleared');
            }}
            onJumpToView={setActiveView}
          />
        )}

        {activeView === 'reader' && activeBook && (
          <ReaderView
            book={activeBook}
            settings={settings}
            bookmarks={bookmarks}
            isFullscreen={isFullscreen}
            focusMode={focusMode}
            searchOpen={searchOpen}
            goToPageOpen={goToPageOpen}
            onBackToLibrary={() => {
              setFocusMode(false);
              setActiveView('library');
            }}
            onChangePage={handleChangePage}
            onUpdateSettings={updateSettings}
            onToggleBookmark={handleToggleBookmark}
            onToggleFullscreen={handleToggleFullscreen}
            onToggleFocusMode={() => setFocusMode((v) => !v)}
            onSetSearchOpen={setSearchOpen}
            onSetGoToPageOpen={setGoToPageOpen}
            onOpenSettingsPanel={() => setSettingsDrawerOpen(true)}
            onOpenTranslate={(text, isScanned) =>
              setTranslateState({ open: true, text, isScanned })
            }
          />
        )}

        {activeView === 'settings' && (
          <SettingsPanel
            settings={settings}
            bookmarks={bookmarks}
            books={books}
            onUpdateSettings={updateSettings}
            onDeleteBookmark={(id) => setBookmarks((prev) => prev.filter((b) => b.id !== id))}
            onJumpToBookmark={(bookId, page) => {
              const target = books.find((b) => b.id === bookId);
              if (target) openBook(target, page);
            }}
          />
        )}

        {activeView === 'windowsPackage' && <WindowsPackageView />}

        {activeView === 'about' && <AboutView />}

        {/* Slide-over Reading Control Center Drawer while inside Reader */}
        {settingsDrawerOpen && activeView === 'reader' && (
          <div
            className="fixed inset-0 z-50 bg-slate-950/30 backdrop-blur-[2px] flex justify-end"
            onClick={() => setSettingsDrawerOpen(false)}
          >
            <div
              onClick={(e) => e.stopPropagation()}
              className="acrylic-elevated w-full max-w-[440px] h-full border-y-0 border-r-0 animate-modal-in"
            >
              <SettingsPanel
                isDrawer
                settings={settings}
                bookmarks={bookmarks}
                books={books}
                onUpdateSettings={updateSettings}
                onDeleteBookmark={(id) => setBookmarks((prev) => prev.filter((b) => b.id !== id))}
                onJumpToBookmark={(bookId, page) => {
                  const target = books.find((b) => b.id === bookId);
                  if (target) {
                    openBook(target, page);
                    setSettingsDrawerOpen(false);
                  }
                }}
                onClose={() => setSettingsDrawerOpen(false)}
              />
            </div>
          </div>
        )}
      </main>

      {/* Consent-Gated Translation Modal */}
      <TranslateModal
        open={translateState.open}
        initialText={translateState.text}
        isScannedPage={translateState.isScanned}
        consentGranted={translateConsent}
        onGrantConsent={(granted) => setTranslateConsent(granted)}
        onClose={() => setTranslateState((prev) => ({ ...prev, open: false }))}
      />

      {/* Transient toast notification */}
      {toast && (
        <div
          role="status"
          aria-live="polite"
          className="fixed bottom-16 right-6 z-50 acrylic-elevated rounded-xl px-4 py-2.5 text-[13px] font-medium text-slate-900 dark:text-white animate-modal-in"
        >
          {toast}
        </div>
      )}
    </div>
  );
}
