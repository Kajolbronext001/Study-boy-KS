import { useMemo, useRef, useState } from 'react';
import {
  AlertTriangle,
  ArrowUpRight,
  BookOpen,
  FilePlus2,
  FolderPlus,
  Heart,
  RefreshCw,
  Search,
  Trash2,
  X,
} from 'lucide-react';
import type {
  AppView,
  BookFormat,
  BookItem,
  LibraryFolder,
  ReadingHistoryEntry,
  RejectedFileNotice,
  SortOption,
} from '../types/studyZone';
import {
  calculateProgressPercent,
  filterAndSortBooks,
  formatFileSize,
  formatRelativeTime,
  SUPPORTED_FORMATS,
} from '../utils/libraryUtils';

interface LibraryViewProps {
  mode: Extract<AppView, 'library' | 'recent' | 'favorites' | 'history' | 'folders'>;
  books: BookItem[];
  folders: LibraryFolder[];
  history: ReadingHistoryEntry[];
  rejectedNotices: RejectedFileNotice[];
  onDismissNotice: (idx: number) => void;
  onOpenBook: (book: BookItem) => void;
  onToggleFavorite: (bookId: string) => void;
  onRemoveBook: (bookId: string) => void;
  onImportFiles: (files: FileList | File[], folderName?: string) => void;
  onAddFolderPath: () => void;
  onRemoveFolder: (folderId: string) => void;
  onClearHistory: () => void;
  onJumpToView: (view: AppView) => void;
}

export function LibraryView({
  mode,
  books,
  folders,
  history,
  rejectedNotices,
  onDismissNotice,
  onOpenBook,
  onToggleFavorite,
  onRemoveBook,
  onImportFiles,
  onAddFolderPath,
  onRemoveFolder,
  onClearHistory,
  onJumpToView,
}: LibraryViewProps) {
  const [query, setQuery] = useState('');
  const [formatFilter, setFormatFilter] = useState<'ALL' | BookFormat>('ALL');
  const [sortBy, setSortBy] = useState<SortOption>('lastOpened');
  const [selectedFolderId, setSelectedFolderId] = useState<string | null>(null);
  const [isDragging, setIsDragging] = useState(false);

  const fileInputRef = useRef<HTMLInputElement>(null);
  const folderInputRef = useRef<HTMLInputElement>(null);

  const continueBook = useMemo(() => {
    const opened = [...books].filter((b) => b.lastOpenedAt !== null);
    opened.sort((a, b) => (b.lastOpenedAt ?? 0) - (a.lastOpenedAt ?? 0));
    return opened[0] ?? books[0] ?? null;
  }, [books]);

  const filteredBooks = useMemo(() => {
    return filterAndSortBooks(
      books,
      query,
      formatFilter,
      sortBy,
      mode === 'favorites',
      mode === 'folders' ? selectedFolderId : null
    );
  }, [books, query, formatFilter, sortBy, mode, selectedFolderId]);

  const handleDrop = (e: React.DragEvent) => {
    e.preventDefault();
    setIsDragging(false);
    if (e.dataTransfer.files && e.dataTransfer.files.length > 0) {
      onImportFiles(e.dataTransfer.files);
    }
  };

  const sectionHeading =
    mode === 'favorites'
      ? 'Favorites'
      : mode === 'recent'
        ? 'Recently Opened'
        : mode === 'history'
          ? 'Reading History'
          : mode === 'folders'
            ? 'Watched Folders'
            : 'Library';

  return (
    <div
      className="flex-1 h-full overflow-y-auto px-6 lg:px-10 py-6"
      onDragOver={(e) => {
        e.preventDefault();
        setIsDragging(true);
      }}
      onDragLeave={() => setIsDragging(false)}
      onDrop={handleDrop}
    >
      {/* Hidden file pickers */}
      <input
        ref={fileInputRef}
        type="file"
        multiple
        accept=".pdf,.epub,.txt,.md,.rtf,.html,.htm,.fb2,.mobi,.azw3"
        className="hidden"
        onChange={(e) => {
          if (e.target.files?.length) onImportFiles(e.target.files);
          e.target.value = '';
        }}
      />
      <input
        ref={folderInputRef}
        type="file"
        multiple
        webkitdirectory="true"
        className="hidden"
        onChange={(e) => {
          if (e.target.files?.length) {
            const first = e.target.files[0] as File & { webkitRelativePath?: string };
            const rel = first.webkitRelativePath ?? '';
            const folderName = rel.includes('/') ? rel.split('/')[0] : 'Imported Folder';
            onImportFiles(e.target.files, folderName);
          }
          e.target.value = '';
        }}
      />

      {/* Drag-and-drop overlay */}
      {isDragging && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/35 backdrop-blur-sm pointer-events-none">
          <div className="acrylic-elevated rounded-2xl px-10 py-8 text-center">
            <FilePlus2 className="w-10 h-10 mx-auto mb-3 text-[#0067c0] dark:text-[#4cc2ff]" />
            <p className="text-lg font-semibold text-slate-900 dark:text-white">Drop books to add locally</p>
            <p className="text-sm text-slate-600 dark:text-slate-300 mt-1">
              Supports PDF, EPUB, TXT, RTF, HTML &amp; FB2 · Stored offline in your browser
            </p>
          </div>
        </div>
      )}

      <div className="max-w-[1220px] mx-auto flex flex-col gap-6 pb-10">
        {/* Page Header */}
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-[28px] font-bold tracking-tight text-slate-950 dark:text-white leading-tight">
              {sectionHeading}
            </h1>
            <p className="text-[13.5px] text-slate-600 dark:text-slate-400 mt-1 tabular-nums">
              {books.length} {books.length === 1 ? 'book' : 'books'} · {folders.length}{' '}
              {folders.length === 1 ? 'folder' : 'folders'} · Offline local shelf
            </p>
          </div>

          <div className="flex items-center gap-2.5 shrink-0">
            <button
              type="button"
              onClick={() => folderInputRef.current?.click()}
              className="flex items-center gap-2 px-3.5 py-2 text-[13px] font-medium rounded-lg border border-slate-900/12 dark:border-white/14 bg-white/70 dark:bg-white/6 text-slate-800 dark:text-slate-100 hover:bg-white dark:hover:bg-white/10 transition-colors whitespace-nowrap"
            >
              <FolderPlus className="w-4 h-4 shrink-0" />
              Scan Folder
            </button>
            <button
              type="button"
              onClick={() => fileInputRef.current?.click()}
              className="accent-btn flex items-center gap-2 px-4 py-2 text-[13px] font-semibold rounded-lg shadow-sm whitespace-nowrap"
            >
              <FilePlus2 className="w-4 h-4 shrink-0" />
              Add Books
            </button>
          </div>
        </div>

        {/* Unsupported / DRM file notices */}
        {rejectedNotices.length > 0 && (
          <div className="flex flex-col gap-2">
            {rejectedNotices.map((notice, idx) => (
              <div
                key={`${notice.fileName}-${notice.timestamp}`}
                className="flex items-start gap-3 px-4 py-3 rounded-xl bg-amber-50/90 dark:bg-amber-950/40 border border-amber-300/70 dark:border-amber-700/60 text-amber-950 dark:text-amber-100 text-[13px]"
              >
                <AlertTriangle className="w-4 h-4 mt-0.5 shrink-0 text-amber-600 dark:text-amber-400" />
                <div className="flex-1 min-w-0">
                  <span className="font-semibold">{notice.fileName}</span>
                  <span className="mx-1.5 text-amber-600/70 dark:text-amber-400/70">·</span>
                  <span>{notice.reason}</span>
                </div>
                <button
                  type="button"
                  onClick={() => onDismissNotice(idx)}
                  aria-label={`Dismiss notice for ${notice.fileName}`}
                  className="p-0.5 text-amber-700 dark:text-amber-300 hover:opacity-75"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>
            ))}
          </div>
        )}

        {/* Continue Reading Spotlight (Home Dashboard only) */}
        {mode === 'library' && continueBook && !query && formatFilter === 'ALL' && (
          <section
            aria-label="Continue reading"
            className="acrylic-panel rounded-2xl p-5 flex flex-col sm:flex-row items-stretch gap-6"
          >
            <button
              type="button"
              onClick={() => onOpenBook(continueBook)}
              className="w-28 sm:w-32 shrink-0 rounded-xl overflow-hidden shadow-md bg-slate-200 dark:bg-slate-800 aspect-[3/4] relative group focus-visible:outline-2"
              aria-label={`Continue reading ${continueBook.title}`}
            >
              {continueBook.coverUrl ? (
                <img
                  src={continueBook.coverUrl}
                  alt={continueBook.title}
                  referrerPolicy="no-referrer"
                  className="w-full h-full object-cover transition-transform duration-300 group-hover:scale-105"
                />
              ) : (
                <div
                  className="w-full h-full flex items-end p-3 text-white font-semibold text-xs text-left"
                  style={{
                    background: `linear-gradient(145deg, ${continueBook.coverPalette[0]}, ${continueBook.coverPalette[1]})`,
                  }}
                >
                  {continueBook.title}
                </div>
              )}
            </button>

            <div className="flex-1 min-w-0 flex flex-col justify-between py-1">
              <div>
                <p className="text-[12px] font-semibold accent-text">
                  {continueBook.isSample ? 'Example PDF · Ready to Read' : 'Continue Reading'}
                </p>
                <h2 className="text-[22px] font-bold text-slate-950 dark:text-white mt-1 leading-snug text-balance">
                  {continueBook.title}
                </h2>
                <p className="text-[13.5px] text-slate-600 dark:text-slate-300 mt-1">
                  {continueBook.author}
                  <span className="mx-1.5 text-slate-400">·</span>
                  {continueBook.format}
                  <span className="mx-1.5 text-slate-400">·</span>
                  <span className="tabular-nums">
                    Page {continueBook.currentPage} of {continueBook.pageCount}
                  </span>
                  <span className="mx-1.5 text-slate-400">·</span>
                  {formatRelativeTime(continueBook.lastOpenedAt)}
                </p>
                <p className="text-[13.5px] text-slate-600 dark:text-slate-400 mt-3 max-w-2xl leading-relaxed">
                  {continueBook.description}
                </p>
              </div>

              <div className="mt-5 flex flex-wrap items-center gap-4">
                <button
                  type="button"
                  onClick={() => onOpenBook(continueBook)}
                  className="accent-btn flex items-center gap-2 px-5 py-2.5 text-[13.5px] font-semibold rounded-lg whitespace-nowrap"
                >
                  <BookOpen className="w-4 h-4 shrink-0" />
                  Open PDF at Page {continueBook.currentPage}
                </button>

                <div className="flex items-center gap-3 min-w-[180px] flex-1 max-w-xs">
                  <div className="flex-1 h-1.5 rounded-full bg-slate-900/10 dark:bg-white/12 overflow-hidden">
                    <div
                      className="h-full rounded-full accent-bar transition-[width] duration-300"
                      style={{
                        width: `${calculateProgressPercent(continueBook.currentPage, continueBook.pageCount)}%`,
                      }}
                    />
                  </div>
                  <span className="text-[12px] font-mono tabular-nums text-slate-600 dark:text-slate-300 shrink-0">
                    {calculateProgressPercent(continueBook.currentPage, continueBook.pageCount)}%
                  </span>
                </div>
              </div>
            </div>
          </section>
        )}

        {/* Folders management view */}
        {mode === 'folders' && (
          <section className="acrylic-panel rounded-2xl p-5 flex flex-col gap-4">
            <div className="flex items-center justify-between gap-4">
              <div>
                <h2 className="text-[16px] font-semibold text-slate-900 dark:text-white">
                  Library Folders
                </h2>
                <p className="text-[13px] text-slate-600 dark:text-slate-400">
                  Add multiple local folders to automatically detect supported DRM-free books.
                </p>
              </div>
              <button
                type="button"
                onClick={() => folderInputRef.current?.click()}
                className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-[12.5px] font-medium bg-slate-900/6 dark:bg-white/8 text-slate-800 dark:text-slate-100 hover:bg-slate-900/10 dark:hover:bg-white/14 transition-colors whitespace-nowrap"
              >
                <RefreshCw className="w-3.5 h-3.5" />
                Scan New Folder
              </button>
            </div>

            <div className="divide-y divide-slate-900/6 dark:divide-white/8">
              {folders.map((folder) => {
                const count = books.filter((b) => b.folderId === folder.id).length;
                const active = selectedFolderId === folder.id;
                return (
                  <div
                    key={folder.id}
                    className={`flex items-center justify-between gap-4 py-3 px-2 rounded-lg transition-colors ${
                      active ? 'bg-[#0067c0]/8 dark:bg-[#4cc2ff]/10' : 'hover:bg-slate-900/3 dark:hover:bg-white/4'
                    }`}
                  >
                    <button
                      type="button"
                      onClick={() => setSelectedFolderId(active ? null : folder.id)}
                      className="flex-1 min-w-0 text-left"
                    >
                      <p className="text-[14px] font-semibold text-slate-900 dark:text-white truncate">
                        {folder.name}
                      </p>
                      <p className="text-[12px] font-mono text-slate-500 dark:text-slate-400 truncate mt-0.5">
                        {folder.pathLabel}
                      </p>
                    </button>
                    <span className="text-[12.5px] tabular-nums text-slate-600 dark:text-slate-300 whitespace-nowrap">
                      {count} {count === 1 ? 'book' : 'books'}
                    </span>
                    <button
                      type="button"
                      onClick={() => onRemoveFolder(folder.id)}
                      aria-label={`Remove folder ${folder.name}`}
                      title="Remove folder from list"
                      className="p-1.5 rounded-md text-slate-400 hover:text-rose-600 dark:hover:text-rose-400 hover:bg-rose-500/8 transition-colors"
                    >
                      <Trash2 className="w-4 h-4" />
                    </button>
                  </div>
                );
              })}
            </div>

            <div className="pt-1 flex justify-end">
              <button
                type="button"
                onClick={onAddFolderPath}
                className="text-[12.5px] font-medium text-[#0067c0] dark:text-[#4cc2ff] hover:underline"
              >
                Or open a single book file directly
              </button>
            </div>
          </section>
        )}

        {/* History table view */}
        {mode === 'history' ? (
          <section className="acrylic-panel rounded-2xl overflow-hidden">
            <div className="flex items-center justify-between px-5 py-4 border-b border-slate-900/6 dark:border-white/8">
              <p className="text-[14px] font-semibold text-slate-900 dark:text-white tabular-nums">
                {history.length} recent sessions
              </p>
              {history.length > 0 && (
                <button
                  type="button"
                  onClick={onClearHistory}
                  className="text-[12.5px] font-medium text-slate-500 hover:text-rose-600 dark:text-slate-400 dark:hover:text-rose-400 transition-colors"
                >
                  Clear history
                </button>
              )}
            </div>

            {history.length === 0 ? (
              <div className="px-6 py-14 text-center">
                <p className="text-[14px] font-medium text-slate-700 dark:text-slate-300">
                  No reading history recorded yet
                </p>
                <p className="text-[13px] text-slate-500 dark:text-slate-400 mt-1">
                  Open any book from your library and Study Zone will remember your reading timeline locally.
                </p>
                <button
                  type="button"
                  onClick={() => onJumpToView('library')}
                  className="mt-4 px-4 py-2 text-[13px] font-semibold rounded-lg bg-[#0067c0] text-white dark:bg-[#4cc2ff] dark:text-slate-950"
                >
                  Browse Library
                </button>
              </div>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="text-[12px] font-medium text-slate-500 dark:text-slate-400 border-b border-slate-900/6 dark:border-white/8">
                      <th className="py-2.5 px-5">Book</th>
                      <th className="py-2.5 px-3">Format</th>
                      <th className="py-2.5 px-3 text-right">Position</th>
                      <th className="py-2.5 px-5 text-right">Opened</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-900/5 dark:divide-white/6 text-[13.5px]">
                    {history.map((entry) => {
                      const book = books.find((b) => b.id === entry.bookId);
                      return (
                        <tr
                          key={entry.id}
                          className="hover:bg-slate-900/3 dark:hover:bg-white/4 transition-colors"
                        >
                          <td className="py-3 px-5 font-medium text-slate-900 dark:text-white">
                            {book ? (
                              <button
                                type="button"
                                onClick={() => onOpenBook(book)}
                                className="hover:text-[#0067c0] dark:hover:text-[#4cc2ff] flex items-center gap-1.5 text-left"
                              >
                                {entry.bookTitle}
                                <ArrowUpRight className="w-3.5 h-3.5 opacity-60 shrink-0" />
                              </button>
                            ) : (
                              entry.bookTitle
                            )}
                          </td>
                          <td className="py-3 px-3 text-slate-600 dark:text-slate-300 font-mono text-[12px]">
                            {entry.format}
                          </td>
                          <td className="py-3 px-3 text-right font-mono text-[12.5px] tabular-nums text-slate-700 dark:text-slate-300">
                            {entry.page} / {entry.totalPages}
                          </td>
                          <td className="py-3 px-5 text-right text-[12.5px] tabular-nums text-slate-500 dark:text-slate-400">
                            {formatRelativeTime(entry.openedAt)}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        ) : (
          <>
            {/* Search, Filter & Sort Toolbar */}
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="relative flex-1 min-w-[220px] max-w-md">
                <Search className="w-4 h-4 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400 pointer-events-none" />
                <input
                  type="search"
                  value={query}
                  onChange={(e) => setQuery(e.target.value)}
                  placeholder="Search title, author, or category..."
                  aria-label="Search library"
                  className="w-full h-9 pl-9 pr-3 text-[13.5px] rounded-lg bg-white/80 dark:bg-white/6 border border-slate-900/10 dark:border-white/10 text-slate-900 dark:text-slate-100 placeholder:text-slate-400 focus:outline-none focus:ring-2 focus:ring-[#0067c0]/40 dark:focus:ring-[#4cc2ff]/40"
                />
              </div>

              <div className="flex flex-wrap items-center gap-2">
                {/* Format segmented buttons */}
                <div
                  role="group"
                  aria-label="Filter by format"
                  className="flex items-center gap-0.5 p-1 rounded-lg bg-slate-900/5 dark:bg-white/6"
                >
                  {(['ALL', ...SUPPORTED_FORMATS] as const).map((fmt) => {
                    const active = formatFilter === fmt;
                    return (
                      <button
                        key={fmt}
                        type="button"
                        onClick={() => setFormatFilter(fmt)}
                        className={`px-2.5 py-1 text-[12px] font-medium rounded-md transition-colors whitespace-nowrap ${
                          active
                            ? 'bg-white dark:bg-slate-800 text-slate-950 dark:text-white shadow-sm'
                            : 'text-slate-600 dark:text-slate-300 hover:text-slate-950 dark:hover:text-white'
                        }`}
                      >
                        {fmt === 'ALL' ? 'All' : fmt}
                      </button>
                    );
                  })}
                </div>

                {/* Sort select */}
                <select
                  aria-label="Sort library"
                  value={sortBy}
                  onChange={(e) => setSortBy(e.target.value as SortOption)}
                  className="h-9 px-3 rounded-lg text-[12.5px] font-medium bg-white/80 dark:bg-white/6 border border-slate-900/10 dark:border-white/10 text-slate-800 dark:text-slate-200 focus:outline-none focus:ring-2 focus:ring-[#0067c0]/40"
                >
                  <option value="lastOpened">Recently opened</option>
                  <option value="title">Title (A–Z)</option>
                  <option value="progress">Progress</option>
                  <option value="pageCount">Page count</option>
                  <option value="addedAt">Date added</option>
                </select>
              </div>
            </div>

            {/* Book Cover Shelf */}
            {filteredBooks.length === 0 ? (
              <div className="acrylic-panel rounded-2xl px-6 py-16 text-center">
                <p className="text-[15px] font-semibold text-slate-900 dark:text-white">
                  No books match this view
                </p>
                <p className="text-[13px] text-slate-500 dark:text-slate-400 mt-1">
                  {mode === 'favorites'
                    ? 'Mark books with the heart button on any cover to pin them here.'
                    : 'Try clearing your search filter or drop a PDF, EPUB, TXT, RTF, HTML, or FB2 file.'}
                </p>
                {(query || formatFilter !== 'ALL' || selectedFolderId) && (
                  <button
                    type="button"
                    onClick={() => {
                      setQuery('');
                      setFormatFilter('ALL');
                      setSelectedFolderId(null);
                    }}
                    className="mt-4 px-4 py-2 text-[13px] font-medium rounded-lg bg-slate-900/8 dark:bg-white/10 text-slate-900 dark:text-white hover:bg-slate-900/12 transition-colors"
                  >
                    Clear filters
                  </button>
                )}
              </div>
            ) : (
              <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 xl:grid-cols-5 gap-x-5 gap-y-7">
                {filteredBooks.map((book) => {
                  const progress = calculateProgressPercent(book.currentPage, book.pageCount);
                  return (
                    <article key={book.id} className="group flex flex-col">
                      <div className="relative aspect-[3/4] rounded-xl overflow-hidden bg-slate-200 dark:bg-slate-800 shadow-[0_6px_18px_-8px_rgba(15,23,42,0.28)] dark:shadow-[0_10px_24px_-8px_rgba(0,0,0,0.6)] transition-transform duration-200 ease-out group-hover:-translate-y-1">
                        <button
                          type="button"
                          onClick={() => onOpenBook(book)}
                          aria-label={`Open ${book.title}`}
                          className="w-full h-full block text-left focus-visible:outline-2 focus-visible:outline-offset-2"
                        >
                          {book.coverUrl ? (
                            <img
                              src={book.coverUrl}
                              alt={book.title}
                              referrerPolicy="no-referrer"
                              className="w-full h-full object-cover"
                            />
                          ) : (
                            <div
                              className="w-full h-full p-5 flex flex-col justify-between text-white"
                              style={{
                                background: `linear-gradient(155deg, ${book.coverPalette[0]}, ${book.coverPalette[1]})`,
                              }}
                            >
                              <span className="text-[11px] font-mono opacity-80">{book.format}</span>
                              <div>
                                <p className="text-[15px] font-bold leading-snug">{book.title}</p>
                                <p className="text-[12px] opacity-80 mt-1">{book.author}</p>
                              </div>
                            </div>
                          )}
                          {/* Bottom subtle progress hairline on cover */}
                          <div className="absolute inset-x-0 bottom-0 h-1 bg-black/25">
                            <div
                              className="h-full accent-bar"
                              style={{ width: `${progress}%` }}
                            />
                          </div>
                        </button>

                        {/* Hover / active quick actions */}
                        <div className="absolute top-2.5 right-2.5 flex items-center gap-1.5">
                          <button
                            type="button"
                            onClick={(e) => {
                              e.stopPropagation();
                              onToggleFavorite(book.id);
                            }}
                            aria-label={book.isFavorite ? `Remove ${book.title} from favorites` : `Add ${book.title} to favorites`}
                            title={book.isFavorite ? 'Remove from favorites' : 'Add to favorites'}
                            className={`p-1.5 rounded-lg backdrop-blur-md transition-opacity ${
                              book.isFavorite
                                ? 'bg-black/55 text-rose-400 opacity-100'
                                : 'bg-black/45 text-white/90 opacity-0 group-hover:opacity-100 hover:bg-black/65'
                            }`}
                          >
                            <Heart className={`w-3.5 h-3.5 ${book.isFavorite ? 'fill-current' : ''}`} />
                          </button>
                          {!book.isSample && (
                            <button
                              type="button"
                              onClick={(e) => {
                                e.stopPropagation();
                                onRemoveBook(book.id);
                              }}
                              aria-label={`Remove ${book.title} from library`}
                              title="Remove imported book"
                              className="p-1.5 rounded-lg bg-black/45 text-white/90 opacity-0 group-hover:opacity-100 hover:bg-rose-600 transition-opacity backdrop-blur-md"
                            >
                              <Trash2 className="w-3.5 h-3.5" />
                            </button>
                          )}
                        </div>
                      </div>

                      {/* Clean unboxed metadata (zero pills) */}
                      <button
                        type="button"
                        onClick={() => onOpenBook(book)}
                        className="mt-3 text-left focus-visible:outline-2 rounded"
                      >
                        <h3 className="text-[14px] font-semibold text-slate-900 dark:text-slate-100 leading-snug line-clamp-2 group-hover:opacity-80 transition-opacity">
                          {book.title}
                        </h3>
                        <p className="text-[12px] text-slate-500 dark:text-slate-400 mt-1 truncate">
                          {book.author}
                        </p>
                        <p className="text-[11.5px] font-mono tabular-nums text-slate-500 dark:text-slate-400 mt-1">
                          {book.format} · {book.pageCount}p · {progress}% · {formatFileSize(book.fileSizeBytes)}
                        </p>
                      </button>
                    </article>
                  );
                })}

                {/* Clean interactive drop card to invite user's own books */}
                {!query && formatFilter === 'ALL' && mode === 'library' && (
                  <button
                    type="button"
                    onClick={() => fileInputRef.current?.click()}
                    className="group aspect-[3/4] rounded-xl border border-dashed border-slate-400/50 dark:border-white/22 bg-white/35 dark:bg-white/4 hover:bg-white/60 dark:hover:bg-white/8 transition-all flex flex-col items-center justify-center p-5 text-center gap-2.5"
                  >
                    <div className="w-11 h-11 rounded-xl accent-active-bg flex items-center justify-center transition-transform group-hover:scale-105">
                      <FilePlus2 className="w-5 h-5" />
                    </div>
                    <p className="text-[13.5px] font-semibold text-slate-900 dark:text-white">
                      Add Your Books
                    </p>
                    <p className="text-[11.5px] text-slate-500 dark:text-slate-400 leading-snug">
                      Drop or click for PDF, EPUB, TXT, RTF, HTML, FB2
                    </p>
                  </button>
                )}
              </div>
            )}
          </>
        )}
      </div>
    </div>
  );
}
