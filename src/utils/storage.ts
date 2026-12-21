import type {
  Bookmark,
  BookItem,
  LibraryFolder,
  ReaderSettings,
  ReadingHistoryEntry,
} from '../types/studyZone';
import { DEFAULT_SETTINGS } from '../types/studyZone';

const STORAGE_KEYS = {
  books: 'studyzone_books_v2',
  folders: 'studyzone_folders_v2',
  bookmarks: 'studyzone_bookmarks_v2',
  history: 'studyzone_history_v2',
  settings: 'studyzone_settings_v2',
  translateConsent: 'studyzone_translate_consent_v1',
};

const DB_NAME = 'StudyZoneOfflineDB';
const DB_VERSION = 1;
const STORE_FILES = 'book_files';

function safeReadJson<T>(key: string, fallback: T): T {
  try {
    const raw = window.localStorage.getItem(key);
    if (!raw) return fallback;
    return JSON.parse(raw) as T;
  } catch {
    return fallback;
  }
}

function safeWriteJson<T>(key: string, value: T): void {
  try {
    window.localStorage.setItem(key, JSON.stringify(value));
  } catch {
    // Ignore storage quota warnings gracefully
  }
}

export function loadStoredBooks(): BookItem[] | null {
  return safeReadJson<BookItem[] | null>(STORAGE_KEYS.books, null);
}

export function saveStoredBooks(books: BookItem[]): void {
  // Never store giant base64 payloads inside localStorage
  const slim = books.map((b) => (b.isSample ? { ...b, samplePages: undefined } : b));
  safeWriteJson(STORAGE_KEYS.books, slim);
}

export function loadStoredFolders(): LibraryFolder[] | null {
  return safeReadJson<LibraryFolder[] | null>(STORAGE_KEYS.folders, null);
}

export function saveStoredFolders(folders: LibraryFolder[]): void {
  safeWriteJson(STORAGE_KEYS.folders, folders);
}

export function loadStoredBookmarks(): Bookmark[] {
  return safeReadJson<Bookmark[]>(STORAGE_KEYS.bookmarks, []);
}

export function saveStoredBookmarks(bookmarks: Bookmark[]): void {
  safeWriteJson(STORAGE_KEYS.bookmarks, bookmarks);
}

export function loadStoredHistory(): ReadingHistoryEntry[] {
  return safeReadJson<ReadingHistoryEntry[]>(STORAGE_KEYS.history, []);
}

export function saveStoredHistory(history: ReadingHistoryEntry[]): void {
  safeWriteJson(STORAGE_KEYS.history, history.slice(0, 120));
}

export function loadStoredSettings(): ReaderSettings {
  const saved = safeReadJson<Partial<ReaderSettings> | null>(STORAGE_KEYS.settings, null);
  if (!saved) return DEFAULT_SETTINGS;
  return {
    ...DEFAULT_SETTINGS,
    ...saved,
    shortcuts: {
      ...DEFAULT_SETTINGS.shortcuts,
      ...(saved.shortcuts ?? {}),
    },
  };
}

export function saveStoredSettings(settings: ReaderSettings): void {
  safeWriteJson(STORAGE_KEYS.settings, settings);
}

export function loadTranslateConsent(): boolean {
  return safeReadJson<boolean>(STORAGE_KEYS.translateConsent, false);
}

export function saveTranslateConsent(allowed: boolean): void {
  safeWriteJson(STORAGE_KEYS.translateConsent, allowed);
}

// IndexedDB for storing real imported PDF/EPUB/TXT/RTF/HTML/FB2 file bytes offline
function openFileDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const request = window.indexedDB.open(DB_NAME, DB_VERSION);
    request.onupgradeneeded = () => {
      const db = request.result;
      if (!db.objectStoreNames.contains(STORE_FILES)) {
        db.createObjectStore(STORE_FILES);
      }
    };
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

export async function saveBookBlob(bookId: string, blob: Blob): Promise<void> {
  const db = await openFileDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_FILES, 'readwrite');
    tx.objectStore(STORE_FILES).put(blob, bookId);
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error);
  });
}

export async function getBookBlob(bookId: string): Promise<Blob | null> {
  const db = await openFileDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_FILES, 'readonly');
    const req = tx.objectStore(STORE_FILES).get(bookId);
    req.onsuccess = () => resolve((req.result as Blob | undefined) ?? null);
    req.onerror = () => reject(req.error);
  });
}

export async function deleteBookBlob(bookId: string): Promise<void> {
  const db = await openFileDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_FILES, 'readwrite');
    tx.objectStore(STORE_FILES).delete(bookId);
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error);
  });
}
