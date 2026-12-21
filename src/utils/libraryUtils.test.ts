import test from 'node:test';
import assert from 'node:assert/strict';
import {
  calculateProgressPercent,
  classifyFileExtension,
  cleanBookTitle,
  filterAndSortBooks,
  findShortcutConflicts,
} from './libraryUtils';
import { DEFAULT_SHORTCUTS, type BookItem } from '../types/studyZone';

const mockBooks: BookItem[] = [
  {
    id: 'b1',
    title: 'Quantum Optics',
    author: 'Dr. Elena',
    format: 'PDF',
    folderId: 'f1',
    coverAccent: '#0067c0',
    coverPalette: ['#111', '#222'],
    pageCount: 10,
    currentPage: 5,
    lastOpenedAt: 200,
    addedAt: 100,
    fileSizeBytes: 1024,
    isFavorite: true,
    isSample: true,
    category: 'Physics',
    description: '',
  },
  {
    id: 'b2',
    title: 'Architecture Monographs',
    author: 'Marco Bellini',
    format: 'EPUB',
    folderId: 'f2',
    coverAccent: '#444',
    coverPalette: ['#333', '#444'],
    pageCount: 20,
    currentPage: 2,
    lastOpenedAt: 300,
    addedAt: 150,
    fileSizeBytes: 2048,
    isFavorite: false,
    isSample: true,
    category: 'Design',
    description: '',
  },
];

test('classifyFileExtension accepts DRM-free open formats and explains unsupported/DRM ones', () => {
  assert.equal(classifyFileExtension('book.pdf').supported, true);
  assert.equal(classifyFileExtension('novel.EPUB').format, 'EPUB');
  assert.equal(classifyFileExtension('notes.txt').format, 'TXT');
  assert.equal(classifyFileExtension('paper.rtf').format, 'RTF');
  assert.equal(classifyFileExtension('article.html').format, 'HTML');
  assert.equal(classifyFileExtension('classic.fb2').format, 'FB2');

  const azw = classifyFileExtension('kindle.azw3');
  assert.equal(azw.supported, false);
  assert.ok(azw.reason?.includes('DRM'));

  const mobi = classifyFileExtension('legacy.mobi');
  assert.equal(mobi.supported, false);
});

test('calculateProgressPercent handles boundaries cleanly', () => {
  assert.equal(calculateProgressPercent(1, 0), 0);
  assert.equal(calculateProgressPercent(1, 1), 100);
  assert.equal(calculateProgressPercent(5, 10), 50);
  assert.equal(calculateProgressPercent(99, 10), 100);
});

test('filterAndSortBooks filters by query, format, favorite and sorts properly', () => {
  assert.equal(filterAndSortBooks(mockBooks, 'quantum', 'ALL', 'lastOpened').length, 1);
  assert.equal(filterAndSortBooks(mockBooks, '', 'EPUB', 'lastOpened')[0].id, 'b2');
  assert.equal(filterAndSortBooks(mockBooks, '', 'ALL', 'lastOpened', true)[0].id, 'b1');
  assert.equal(filterAndSortBooks(mockBooks, '', 'ALL', 'title')[0].id, 'b2');
  assert.equal(filterAndSortBooks(mockBooks, '', 'ALL', 'progress')[0].id, 'b1');
});

test('findShortcutConflicts detects duplicate keybindings and accepts defaults', () => {
  assert.equal(findShortcutConflicts(DEFAULT_SHORTCUTS).length, 0);
  const broken = { ...DEFAULT_SHORTCUTS, bookmark: DEFAULT_SHORTCUTS.search };
  assert.equal(findShortcutConflicts(broken).length, 1);
});

test('cleanBookTitle formats filenames into readable book titles', () => {
  assert.equal(cleanBookTitle('modern_physics-volume_2.pdf'), 'modern physics volume 2');
});
