import type {
  BookFormat,
  BookItem,
  KeyboardShortcuts,
  SortOption,
  UnsupportedFormat,
} from '../types/studyZone';

export const SUPPORTED_FORMATS: BookFormat[] = ['PDF', 'EPUB', 'TXT', 'RTF', 'HTML', 'FB2'];

export interface FormatClassification {
  supported: boolean;
  format: BookFormat | UnsupportedFormat;
  extension: string;
  reason?: string;
}

export function classifyFileExtension(fileName: string): FormatClassification {
  const parts = fileName.trim().toLowerCase().split('.');
  const ext = parts.length > 1 ? parts[parts.length - 1] : '';

  switch (ext) {
    case 'pdf':
      return { supported: true, format: 'PDF', extension: ext };
    case 'epub':
      return { supported: true, format: 'EPUB', extension: ext };
    case 'txt':
    case 'md':
    case 'log':
    case 'csv':
    case 'json':
    case 'xml':
      return { supported: true, format: 'TXT', extension: ext };
    case 'rtf':
      return { supported: true, format: 'RTF', extension: ext };
    case 'html':
    case 'htm':
    case 'xhtml':
      return { supported: true, format: 'HTML', extension: ext };
    case 'fb2':
      return { supported: true, format: 'FB2', extension: ext };
    case 'mobi':
      return {
        supported: false,
        format: 'MOBI',
        extension: ext,
        reason:
          'MOBI is not decoded in this lightweight web preview. Native Windows C# package documents optional Calibre/Libmobi plugin guidance.',
      };
    case 'azw':
    case 'azw3':
    case 'kfx':
      return {
        supported: false,
        format: ext.toUpperCase() as UnsupportedFormat,
        extension: ext,
        reason: 'Proprietary Kindle format — often DRM-protected. Study Zone strictly supports DRM-free open formats.',
      };
    case 'lit':
      return {
        supported: false,
        format: 'LIT',
        extension: ext,
        reason: 'Legacy Microsoft LIT format is not supported due to DRM and discontinued specification.',
      };
    case 'cbr':
    case 'cbz':
      return {
        supported: false,
        format: ext.toUpperCase() as UnsupportedFormat,
        extension: ext,
        reason: 'Comic archive format is not currently enabled in this lightweight reader build.',
      };
    default:
      return {
        supported: false,
        format: 'UNKNOWN',
        extension: ext || 'none',
        reason: `Unsupported file type (.${ext || 'unknown'}). Supported formats: PDF, EPUB, TXT, RTF, HTML, FB2.`,
      };
  }
}

export function calculateProgressPercent(currentPage: number, totalPages: number): number {
  if (totalPages <= 0) return 0;
  const clamped = Math.max(1, Math.min(totalPages, Math.round(currentPage)));
  if (totalPages === 1) return 100;
  return Math.round((clamped / totalPages) * 100);
}

export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export function formatRelativeTime(timestamp: number | null): string {
  if (!timestamp) return 'Not opened yet';
  const diffMs = Date.now() - timestamp;
  const diffMin = Math.floor(diffMs / 60000);
  if (diffMin < 1) return 'Just now';
  if (diffMin < 60) return `${diffMin}m ago`;
  const diffHours = Math.floor(diffMin / 60);
  if (diffHours < 24) return `${diffHours}h ago`;
  const diffDays = Math.floor(diffHours / 24);
  if (diffDays === 1) return 'Yesterday';
  if (diffDays < 30) return `${diffDays}d ago`;
  return new Date(timestamp).toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
}

export function filterAndSortBooks(
  books: BookItem[],
  query: string,
  formatFilter: 'ALL' | BookFormat,
  sortBy: SortOption,
  onlyFavorites = false,
  folderFilter: string | null = null
): BookItem[] {
  const normalizedQuery = query.trim().toLowerCase();

  const filtered = books.filter((book) => {
    if (onlyFavorites && !book.isFavorite) return false;
    if (folderFilter && book.folderId !== folderFilter) return false;
    if (formatFilter !== 'ALL' && book.format !== formatFilter) return false;
    if (!normalizedQuery) return true;
    return (
      book.title.toLowerCase().includes(normalizedQuery) ||
      book.author.toLowerCase().includes(normalizedQuery) ||
      book.category.toLowerCase().includes(normalizedQuery) ||
      book.format.toLowerCase().includes(normalizedQuery)
    );
  });

  return [...filtered].sort((a, b) => {
    switch (sortBy) {
      case 'title':
        return a.title.localeCompare(b.title);
      case 'progress':
        return calculateProgressPercent(b.currentPage, b.pageCount) - calculateProgressPercent(a.currentPage, a.pageCount);
      case 'pageCount':
        return b.pageCount - a.pageCount;
      case 'addedAt':
        return b.addedAt - a.addedAt;
      case 'lastOpened':
      default:
        return (b.lastOpenedAt ?? 0) - (a.lastOpenedAt ?? 0) || b.addedAt - a.addedAt;
    }
  });
}

export function eventToShortcutString(e: KeyboardEvent): string | null {
  const key = e.key;
  if (['Control', 'Shift', 'Alt', 'Meta'].includes(key)) return null;

  const parts: string[] = [];
  if (e.ctrlKey || e.metaKey) parts.push('Ctrl');
  if (e.altKey) parts.push('Alt');
  if (e.shiftKey) parts.push('Shift');

  let normalizedKey = key;
  if (key === ' ') normalizedKey = 'Space';
  else if (key.length === 1) normalizedKey = key.toUpperCase();

  parts.push(normalizedKey);
  return parts.join('+');
}

export function findShortcutConflicts(shortcuts: KeyboardShortcuts): Array<[keyof KeyboardShortcuts, keyof KeyboardShortcuts, string]> {
  const seen = new Map<string, keyof KeyboardShortcuts>();
  const conflicts: Array<[keyof KeyboardShortcuts, keyof KeyboardShortcuts, string]> = [];

  (Object.keys(shortcuts) as Array<keyof KeyboardShortcuts>).forEach((action) => {
    const combo = shortcuts[action].trim().toLowerCase();
    if (!combo) return;
    const existing = seen.get(combo);
    if (existing) {
      conflicts.push([existing, action, shortcuts[action]]);
    } else {
      seen.set(combo, action);
    }
  });

  return conflicts;
}

export function cleanBookTitle(fileName: string): string {
  return fileName
    .replace(/\.[^/.]+$/, '')
    .replace(/[_-]+/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
}
