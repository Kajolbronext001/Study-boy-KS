export type BookFormat = 'PDF' | 'EPUB' | 'TXT' | 'RTF' | 'HTML' | 'FB2';

export type UnsupportedFormat = 'MOBI' | 'AZW' | 'AZW3' | 'KFX' | 'LIT' | 'CBR' | 'CBZ' | 'UNKNOWN';

export type ReadingMode =
  | 'original'
  | 'pureDark'
  | 'eyeProtection'
  | 'fullInvert'
  | 'sepia'
  | 'grayscale'
  | 'custom';

export type PageLayout = 'single' | 'double';

export type ScrollBehaviorMode = 'pageLock' | 'continuous';

export type FitMode = 'manual' | 'fitWidth' | 'fitPage';

export type ThemePreference = 'light' | 'dark' | 'color' | 'auto';

export type UiStyle = 'blurGlass' | 'neonGaming' | 'fluent';

export type UiAccent = 'sapphire' | 'cyan' | 'violet' | 'emerald' | 'amber' | 'rose';

export type AppView =
  | 'library'
  | 'recent'
  | 'favorites'
  | 'history'
  | 'folders'
  | 'reader'
  | 'settings'
  | 'windowsPackage'
  | 'about';

export type SortOption = 'lastOpened' | 'title' | 'progress' | 'pageCount' | 'addedAt';

export interface Bookmark {
  id: string;
  bookId: string;
  page: number;
  label: string;
  createdAt: number;
}

export interface LibraryFolder {
  id: string;
  name: string;
  pathLabel: string;
  bookCount: number;
  addedAt: number;
  lastScannedAt: number;
}

export interface ReadingHistoryEntry {
  id: string;
  bookId: string;
  bookTitle: string;
  format: BookFormat;
  page: number;
  totalPages: number;
  openedAt: number;
}

export interface SamplePageContent {
  pageNumber: number;
  runningHeader: string;
  sectionTitle?: string;
  paragraphs: string[];
  equation?: string;
  callout?: {
    title: string;
    body: string;
  };
  figure?: {
    type: 'prism' | 'wave' | 'neural' | 'atrium' | 'atlas' | 'barChart' | 'architectureGrid' | 'orbit';
    caption: string;
    imageUrl?: string;
  };
  isScannedPlate?: boolean;
}

export interface BookItem {
  id: string;
  title: string;
  author: string;
  format: BookFormat;
  folderId: string;
  coverUrl?: string;
  coverAccent: string;
  coverPalette: [string, string];
  pageCount: number;
  currentPage: number;
  lastOpenedAt: number | null;
  addedAt: number;
  fileSizeBytes: number;
  isFavorite: boolean;
  isSample: boolean;
  category: string;
  description: string;
  /** Stored only for built-in sample books; user files live in IndexedDB. */
  samplePages?: SamplePageContent[];
  /** Whether the document contains scanned/image-heavy pages. */
  hasScannedPlates?: boolean;
  /** Optional raw text extracted during import for instant preview/search. */
  isEncrypted?: boolean;
}

export interface RejectedFileNotice {
  fileName: string;
  extension: string;
  reason: string;
  timestamp: number;
}

export interface KeyboardShortcuts {
  toggleToolbar: string;
  fullscreen: string;
  search: string;
  goToPage: string;
  bookmark: string;
  toggleFocus: string;
  toggleAutoScroll: string;
  nextPage: string;
  prevPage: string;
  cycleReadingMode: string;
}

export interface ReaderSettings {
  // 1. Reading Mode
  readingMode: ReadingMode;
  // 2. Custom reading background & text
  customBackground: string;
  customText: string;
  // 3. Brightness and contrast (50..180)
  brightness: number;
  contrast: number;
  // 4. Color inversion intensity & color intensity (0..100)
  inversionIntensity: number;
  colorIntensity: number;
  // 5. Zoom and page fitting
  zoom: number;
  fitMode: FitMode;
  // 6. Single / Double Page
  pageLayout: PageLayout;
  // 7. Page-Lock / Continuous Scroll
  scrollMode: ScrollBehaviorMode;
  // 8. Adjustable scroll speed (level 1..10)
  scrollSpeedLevel: number;
  // 9. Reading margins (px 0..96)
  pageMargin: number;
  // 10. Reading column width (px 560..1180)
  columnWidth: number;
  // 11. Focus mode preference
  focusDimUI: boolean;
  // 12. Auto-save reading position
  autoSavePosition: boolean;
  // 13. Bookmark indicator on page
  showBookmarkRibbon: boolean;
  // 14. Keyboard shortcut customization
  shortcuts: KeyboardShortcuts;
  // 15. Automatic theme selection
  theme: ThemePreference;
  // Advanced UI style & accent system
  uiStyle: UiStyle;
  uiAccent: UiAccent;
  // Toolbar & panel preferences
  toolbarVisible: boolean;
  sidebarCollapsed: boolean;
  toolbarCompact: boolean;
  fontFamily: 'serif' | 'sans';
}

export const DEFAULT_SHORTCUTS: KeyboardShortcuts = {
  toggleToolbar: 'Ctrl+Shift+T',
  fullscreen: 'F11',
  search: 'Ctrl+F',
  goToPage: 'Ctrl+G',
  bookmark: 'Ctrl+B',
  toggleFocus: 'Ctrl+Shift+F',
  toggleAutoScroll: 'Space',
  nextPage: 'ArrowRight',
  prevPage: 'ArrowLeft',
  cycleReadingMode: 'Ctrl+Shift+M',
};

export const DEFAULT_SETTINGS: ReaderSettings = {
  readingMode: 'original',
  customBackground: '#101826',
  customText: '#e6edf7',
  brightness: 100,
  contrast: 100,
  inversionIntensity: 100,
  colorIntensity: 100,
  zoom: 1,
  fitMode: 'fitWidth',
  pageLayout: 'single',
  scrollMode: 'pageLock',
  scrollSpeedLevel: 3,
  pageMargin: 28,
  columnWidth: 820,
  focusDimUI: true,
  autoSavePosition: true,
  showBookmarkRibbon: true,
  shortcuts: DEFAULT_SHORTCUTS,
  theme: 'light',
  uiStyle: 'blurGlass',
  uiAccent: 'sapphire',
  toolbarVisible: true,
  sidebarCollapsed: false,
  toolbarCompact: false,
  fontFamily: 'serif',
};

export const APP_IDENTITY = {
  name: 'Study Zone',
  tagline: 'Lightweight Ebook & PDF Reader',
  creator: 'Kajol Sardar',
  developer: 'Kajol Sir',
  facebook: 'https://www.facebook.com/kajol.bro100',
  tiktok: 'Kajol_Sardar',
  tiktokUrl: 'https://www.tiktok.com/@Kajol_Sardar',
  telegram: 'ksbd100',
  telegramUrl: 'https://t.me/ksbd100',
  iconPath: '/src/assets/images/study_zone_icon_1797845581003.jpg',
};
