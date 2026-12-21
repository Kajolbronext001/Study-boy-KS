import { useState } from 'react';
import { Bookmark as BookmarkIcon, RotateCcw, Trash2 } from 'lucide-react';
import {
  DEFAULT_SETTINGS,
  DEFAULT_SHORTCUTS,
  type Bookmark,
  type BookItem,
  type KeyboardShortcuts,
  type ReaderSettings,
  type ReadingMode,
  type ThemePreference,
  type UiAccent,
  type UiStyle,
} from '../types/studyZone';
import { READING_MODE_META } from '../utils/colorEngine';
import { eventToShortcutString, findShortcutConflicts } from '../utils/libraryUtils';

const UI_STYLES: Array<{ value: UiStyle; label: string; desc: string }> = [
  { value: 'blurGlass', label: 'Blur Glass', desc: 'Deep frosted Acrylic translucency' },
  { value: 'neonGaming', label: 'Neon Gaming', desc: 'Luminous cyber edge glow' },
  { value: 'fluent', label: 'Fluent Classic', desc: 'Clean subtle Windows Mica' },
];

const ACCENT_SWATCHES: Array<{ value: UiAccent; label: string; color: string }> = [
  { value: 'sapphire', label: 'Sapphire', color: '#0067c0' },
  { value: 'cyan', label: 'Cyber Cyan', color: '#06b6d4' },
  { value: 'violet', label: 'Violet Pulse', color: '#7c3aed' },
  { value: 'emerald', label: 'Emerald', color: '#10b981' },
  { value: 'amber', label: 'Amber Gold', color: '#f59e0b' },
  { value: 'rose', label: 'Rose Neon', color: '#f43f5e' },
];

interface SettingsPanelProps {
  settings: ReaderSettings;
  bookmarks: Bookmark[];
  books: BookItem[];
  onUpdateSettings: (patch: Partial<ReaderSettings>) => void;
  onDeleteBookmark: (id: string) => void;
  onJumpToBookmark: (bookId: string, page: number) => void;
  isDrawer?: boolean;
  onClose?: () => void;
}

const SHORTCUT_LABELS: Record<keyof KeyboardShortcuts, string> = {
  toggleToolbar: 'Hide / Show Toolbar',
  fullscreen: 'Toggle Fullscreen',
  search: 'Search Inside Book',
  goToPage: 'Go to Page',
  bookmark: 'Bookmark Current Page',
  toggleFocus: 'Toggle Focus Mode',
  toggleAutoScroll: 'Play / Pause Auto-Scroll',
  nextPage: 'Next Page',
  prevPage: 'Previous Page',
  cycleReadingMode: 'Cycle Reading Mode',
};

const MODE_LIST: ReadingMode[] = [
  'original',
  'pureDark',
  'eyeProtection',
  'fullInvert',
  'sepia',
  'grayscale',
  'custom',
];

export function SettingsPanel({
  settings,
  bookmarks,
  books,
  onUpdateSettings,
  onDeleteBookmark,
  onJumpToBookmark,
  isDrawer = false,
  onClose,
}: SettingsPanelProps) {
  const [capturingKey, setCapturingKey] = useState<keyof KeyboardShortcuts | null>(null);
  const conflicts = findShortcutConflicts(settings.shortcuts);

  const handleShortcutKeyDown = (action: keyof KeyboardShortcuts, e: React.KeyboardEvent) => {
    e.preventDefault();
    e.stopPropagation();
    const combo = eventToShortcutString(e.nativeEvent);
    if (!combo) return;
    onUpdateSettings({
      shortcuts: {
        ...settings.shortcuts,
        [action]: combo,
      },
    });
    setCapturingKey(null);
  };

  return (
    <div
      className={
        isDrawer
          ? 'h-full overflow-y-auto px-5 py-5 flex flex-col gap-6'
          : 'flex-1 h-full overflow-y-auto px-6 lg:px-10 py-6'
      }
    >
      <div className={isDrawer ? 'flex flex-col gap-6' : 'max-w-[980px] mx-auto flex flex-col gap-6 pb-12'}>
        {/* Header */}
        <div className="flex items-start justify-between gap-4">
          <div>
            <h1 className={`${isDrawer ? 'text-[20px]' : 'text-[28px]'} font-bold tracking-tight text-slate-950 dark:text-white`}>
              Reading Control Center
            </h1>
            <p className="text-[13px] text-slate-600 dark:text-slate-400 mt-1">
              Advanced UI styles, color system &amp; top 15 reading preferences · Saved offline
            </p>
          </div>
          <div className="flex items-center gap-2 shrink-0">
            <button
              type="button"
              onClick={() => onUpdateSettings(DEFAULT_SETTINGS)}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-[12px] font-medium border border-slate-900/12 dark:border-white/14 text-slate-700 dark:text-slate-200 hover:bg-slate-900/5 dark:hover:bg-white/8 whitespace-nowrap"
            >
              <RotateCcw className="w-3.5 h-3.5" />
              Reset
            </button>
            {isDrawer && onClose && (
              <button
                type="button"
                onClick={onClose}
                className="accent-btn px-3 py-1.5 rounded-lg text-[12px] font-semibold"
              >
                Done
              </button>
            )}
          </div>
        </div>

        {/* Advanced UI Style & Color System */}
        <section className="acrylic-panel rounded-2xl p-5 flex flex-col gap-5">
          <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
            UI Style &amp; Color System
          </h2>

          <div className="grid grid-cols-1 sm:grid-cols-3 gap-2.5">
            {UI_STYLES.map((st) => {
              const active = settings.uiStyle === st.value;
              return (
                <button
                  key={st.value}
                  type="button"
                  onClick={() =>
                    onUpdateSettings({
                      uiStyle: st.value,
                      ...(st.value === 'neonGaming' && settings.theme === 'light' ? { theme: 'dark' } : {}),
                    })
                  }
                  className={`px-3.5 py-3 rounded-xl text-left border transition-all ${
                    active
                      ? 'accent-border-active'
                      : 'border-slate-900/8 dark:border-white/10 bg-white/55 dark:bg-white/4 text-slate-800 dark:text-slate-200 hover:bg-white/80 dark:hover:bg-white/8'
                  }`}
                >
                  <p className="text-[13.5px] font-semibold leading-tight">{st.label}</p>
                  <p className="text-[11.5px] text-slate-500 dark:text-slate-400 mt-0.5">{st.desc}</p>
                </button>
              );
            })}
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 items-end">
            <SegmentedField
              label="Appearance Mode"
              value={settings.theme}
              options={[
                { value: 'light', label: 'Day' },
                { value: 'dark', label: 'Dark' },
                { value: 'color', label: 'Color' },
                { value: 'auto', label: 'Auto' },
              ]}
              onChange={(v) => onUpdateSettings({ theme: v as ThemePreference })}
            />

            <div className="flex flex-col gap-1.5">
              <span className="text-[12.5px] font-medium text-slate-600 dark:text-slate-300">
                Accent Color
              </span>
              <div className="flex items-center gap-2 py-1">
                {ACCENT_SWATCHES.map((sw) => {
                  const active = settings.uiAccent === sw.value;
                  return (
                    <button
                      key={sw.value}
                      type="button"
                      onClick={() => onUpdateSettings({ uiAccent: sw.value })}
                      title={sw.label}
                      aria-label={`Set accent color to ${sw.label}`}
                      className={`w-7 h-7 rounded-full transition-transform ${
                        active ? 'scale-110 ring-2 ring-offset-2 ring-offset-transparent ring-slate-900 dark:ring-white' : 'hover:scale-105 opacity-85 hover:opacity-100'
                      }`}
                      style={{
                        backgroundColor: sw.color,
                        boxShadow: active ? `0 0 12px ${sw.color}` : undefined,
                      }}
                    />
                  );
                })}
              </div>
            </div>
          </div>
        </section>

        {/* 1–4: Color & Full-Page Effects */}
        <section className="acrylic-panel rounded-2xl p-5 flex flex-col gap-5">
          <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
            01–04. Color Modes &amp; Full-Page Pixel Adjustments
          </h2>

          <div className={`grid grid-cols-2 sm:grid-cols-4 gap-2 ${isDrawer ? '' : 'lg:grid-cols-7'}`}>
            {MODE_LIST.map((mode) => {
              const active = settings.readingMode === mode;
              return (
                <button
                  key={mode}
                  type="button"
                  onClick={() => onUpdateSettings({ readingMode: mode })}
                  className={`px-3 py-2.5 rounded-xl text-left transition-colors border ${
                    active
                      ? 'accent-border-active'
                      : 'border-slate-900/8 dark:border-white/10 bg-white/55 dark:bg-white/4 text-slate-800 dark:text-slate-200 hover:bg-white dark:hover:bg-white/8'
                  }`}
                >
                  <p className="text-[13px] font-semibold leading-tight">
                    {READING_MODE_META[mode].shortLabel}
                  </p>
                </button>
              );
            })}
          </div>

          <p className="text-[12.5px] text-slate-500 dark:text-slate-400">
            {READING_MODE_META[settings.readingMode].description} Works across vector text, photographs, charts, and scanned PDFs without modifying source files.
          </p>

          {/* 02. Custom Background & Text */}
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 pt-1">
            <label className="flex items-center justify-between gap-3 px-3.5 py-2.5 rounded-xl bg-white/60 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <span className="text-[13px] font-medium text-slate-800 dark:text-slate-200">
                Custom Background
              </span>
              <div className="flex items-center gap-2">
                <span className="text-[12px] font-mono text-slate-500">{settings.customBackground}</span>
                <input
                  type="color"
                  value={settings.customBackground}
                  onChange={(e) =>
                    onUpdateSettings({ customBackground: e.target.value, readingMode: 'custom' })
                  }
                  className="w-7 h-7 rounded border-0 bg-transparent"
                />
              </div>
            </label>

            <label className="flex items-center justify-between gap-3 px-3.5 py-2.5 rounded-xl bg-white/60 dark:bg-white/5 border border-slate-900/8 dark:border-white/10">
              <span className="text-[13px] font-medium text-slate-800 dark:text-slate-200">
                Custom Text Ink
              </span>
              <div className="flex items-center gap-2">
                <span className="text-[12px] font-mono text-slate-500">{settings.customText}</span>
                <input
                  type="color"
                  value={settings.customText}
                  onChange={(e) =>
                    onUpdateSettings({ customText: e.target.value, readingMode: 'custom' })
                  }
                  className="w-7 h-7 rounded border-0 bg-transparent"
                />
              </div>
            </label>
          </div>

          {/* 03–04. Brightness, Contrast, Inversion Intensity, Color Intensity */}
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-5 pt-1">
            <SliderRow
              label="Brightness"
              value={settings.brightness}
              min={50}
              max={180}
              suffix="%"
              onChange={(v) => onUpdateSettings({ brightness: v })}
            />
            <SliderRow
              label="Contrast"
              value={settings.contrast}
              min={50}
              max={180}
              suffix="%"
              onChange={(v) => onUpdateSettings({ contrast: v })}
            />
            <SliderRow
              label="Color Inversion Intensity"
              value={settings.inversionIntensity}
              min={0}
              max={100}
              suffix="%"
              onChange={(v) => onUpdateSettings({ inversionIntensity: v })}
            />
            <SliderRow
              label="Color Intensity / Warmth"
              value={settings.colorIntensity}
              min={0}
              max={140}
              suffix="%"
              onChange={(v) => onUpdateSettings({ colorIntensity: v })}
            />
          </div>
        </section>

        {/* 5–10: Layout, Scroll, Margins & Column Width */}
        <section className="acrylic-panel rounded-2xl p-5 flex flex-col gap-5">
          <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
            05–10. Page Layout, Scrolling &amp; Spacing
          </h2>

          <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
            <SegmentedField
              label="05. Page Fitting"
              value={settings.fitMode}
              options={[
                { value: 'fitWidth', label: 'Fit Width' },
                { value: 'fitPage', label: 'Fit Page' },
                { value: 'manual', label: 'Manual' },
              ]}
              onChange={(v) => onUpdateSettings({ fitMode: v as ReaderSettings['fitMode'] })}
            />
            <SegmentedField
              label="06. Page Spread"
              value={settings.pageLayout}
              options={[
                { value: 'single', label: 'Single' },
                { value: 'double', label: 'Double' },
              ]}
              onChange={(v) => onUpdateSettings({ pageLayout: v as ReaderSettings['pageLayout'] })}
            />
            <SegmentedField
              label="07. Scroll Behavior"
              value={settings.scrollMode}
              options={[
                { value: 'pageLock', label: 'Page-Lock' },
                { value: 'continuous', label: 'Continuous' },
              ]}
              onChange={(v) => onUpdateSettings({ scrollMode: v as ReaderSettings['scrollMode'] })}
            />
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-3 gap-5">
            <SliderRow
              label="08. Scroll Speed"
              value={settings.scrollSpeedLevel}
              min={1}
              max={10}
              suffix="/10"
              onChange={(v) => onUpdateSettings({ scrollSpeedLevel: v })}
            />
            <SliderRow
              label="09. Reading Margins"
              value={settings.pageMargin}
              min={8}
              max={96}
              suffix="px"
              onChange={(v) => onUpdateSettings({ pageMargin: v })}
            />
            <SliderRow
              label="10. Column Width"
              value={settings.columnWidth}
              min={560}
              max={1180}
              step={20}
              suffix="px"
              onChange={(v) => onUpdateSettings({ columnWidth: v })}
            />
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 pt-1">
            <SegmentedField
              label="Typography (Reflowable Books)"
              value={settings.fontFamily}
              options={[
                { value: 'serif', label: 'Lora Serif' },
                { value: 'sans', label: 'Fluent Sans' },
              ]}
              onChange={(v) => onUpdateSettings({ fontFamily: v as 'serif' | 'sans' })}
            />
            <SegmentedField
              label="15. App Theme"
              value={settings.theme}
              options={[
                { value: 'light', label: 'Day' },
                { value: 'dark', label: 'Dark' },
                { value: 'color', label: 'Color' },
                { value: 'auto', label: 'Auto' },
              ]}
              onChange={(v) => onUpdateSettings({ theme: v as ThemePreference })}
            />
          </div>
        </section>

        {/* 11–13: Focus, Auto-save, Bookmarks */}
        <section className="acrylic-panel rounded-2xl p-5 flex flex-col gap-4">
          <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
            11–13. Focus, Auto-Save &amp; Bookmark Management
          </h2>

          <div className="divide-y divide-slate-900/6 dark:divide-white/8">
            <ToggleRow
              label="11. Dim surrounding chrome in Focus Mode"
              checked={settings.focusDimUI}
              onChange={(v) => onUpdateSettings({ focusDimUI: v })}
            />
            <ToggleRow
              label="12. Auto-save last reading position"
              checked={settings.autoSavePosition}
              onChange={(v) => onUpdateSettings({ autoSavePosition: v })}
            />
            <ToggleRow
              label="13. Show bookmark ribbon on saved pages"
              checked={settings.showBookmarkRibbon}
              onChange={(v) => onUpdateSettings({ showBookmarkRibbon: v })}
            />
            <ToggleRow
              label="Compact minimal toolbar height"
              checked={settings.toolbarCompact}
              onChange={(v) => onUpdateSettings({ toolbarCompact: v })}
            />
          </div>

          <div className="pt-2">
            <p className="text-[12.5px] font-semibold text-slate-600 dark:text-slate-300 mb-2 tabular-nums">
              Saved Bookmarks ({bookmarks.length})
            </p>
            {bookmarks.length === 0 ? (
              <p className="text-[13px] text-slate-500 dark:text-slate-400">
                No bookmarks yet. Press {settings.shortcuts.bookmark} while reading to pin a page.
              </p>
            ) : (
              <div className="divide-y divide-slate-900/6 dark:divide-white/8">
                {bookmarks.map((bm) => {
                  const book = books.find((b) => b.id === bm.bookId);
                  return (
                    <div key={bm.id} className="py-2.5 flex items-center justify-between gap-3">
                      <button
                        type="button"
                        onClick={() => onJumpToBookmark(bm.bookId, bm.page)}
                        className="flex items-center gap-2.5 min-w-0 text-left hover:text-[#0067c0] dark:hover:text-[#4cc2ff]"
                      >
                        <BookmarkIcon className="w-3.5 h-3.5 shrink-0 fill-current text-[#0067c0] dark:text-[#4cc2ff]" />
                        <span className="text-[13px] font-medium truncate">
                          {book?.title ?? 'Removed Book'}
                        </span>
                        <span className="text-[12px] font-mono tabular-nums text-slate-500 shrink-0">
                          p.{bm.page}
                        </span>
                      </button>
                      <button
                        type="button"
                        onClick={() => onDeleteBookmark(bm.id)}
                        aria-label={`Delete bookmark page ${bm.page}`}
                        className="p-1 text-slate-400 hover:text-rose-500"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                      </button>
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        </section>

        {/* 14: Keyboard Shortcuts */}
        <section className="acrylic-panel rounded-2xl p-5 flex flex-col gap-4">
          <div className="flex items-center justify-between gap-4">
            <h2 className="text-[15px] font-semibold text-slate-900 dark:text-white">
              14. Keyboard Shortcut Customization
            </h2>
            <button
              type="button"
              onClick={() => onUpdateSettings({ shortcuts: DEFAULT_SHORTCUTS })}
              className="text-[12px] font-medium text-[#0067c0] dark:text-[#4cc2ff] hover:underline"
            >
              Restore defaults
            </button>
          </div>

          {conflicts.length > 0 && (
            <p className="text-[12.5px] text-amber-700 dark:text-amber-300 bg-amber-50 dark:bg-amber-950/40 px-3 py-2 rounded-lg border border-amber-300/60 dark:border-amber-700/60">
              Shortcut conflict detected on <span className="font-mono font-semibold">{conflicts[0][2]}</span>. Click either action to assign a unique key combination.
            </p>
          )}

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
            {(Object.keys(SHORTCUT_LABELS) as Array<keyof KeyboardShortcuts>).map((action) => {
              const isRecording = capturingKey === action;
              return (
                <div
                  key={action}
                  className="flex items-center justify-between gap-2 px-3 py-2 rounded-lg bg-white/55 dark:bg-white/4 border border-slate-900/6 dark:border-white/8"
                >
                  <span className="text-[13px] text-slate-800 dark:text-slate-200 truncate">
                    {SHORTCUT_LABELS[action]}
                  </span>
                  <button
                    type="button"
                    onClick={() => setCapturingKey(isRecording ? null : action)}
                    onKeyDown={isRecording ? (e) => handleShortcutKeyDown(action, e) : undefined}
                    className={`px-2.5 py-1 rounded-md text-[11.5px] font-mono transition-colors whitespace-nowrap shrink-0 ${
                      isRecording
                        ? 'bg-[#0067c0] text-white dark:bg-[#4cc2ff] dark:text-slate-950'
                        : 'bg-slate-900/6 dark:bg-white/10 text-slate-700 dark:text-slate-200 hover:bg-slate-900/12'
                    }`}
                  >
                    {isRecording ? 'Press key…' : settings.shortcuts[action]}
                  </button>
                </div>
              );
            })}
          </div>
        </section>
      </div>
    </div>
  );
}

function SliderRow({
  label,
  value,
  min,
  max,
  step = 1,
  suffix,
  onChange,
}: {
  label: string;
  value: number;
  min: number;
  max: number;
  step?: number;
  suffix: string;
  onChange: (v: number) => void;
}) {
  return (
    <label className="flex flex-col gap-2">
      <div className="flex items-center justify-between text-[13px]">
        <span className="font-medium text-slate-800 dark:text-slate-200">{label}</span>
        <span className="font-mono tabular-nums text-slate-600 dark:text-slate-400">
          {value}
          {suffix}
        </span>
      </div>
      <input
        type="range"
        min={min}
        max={max}
        step={step}
        value={value}
        onChange={(e) => onChange(Number(e.target.value))}
        className="fluent-slider w-full"
      />
    </label>
  );
}

function SegmentedField({
  label,
  value,
  options,
  onChange,
}: {
  label: string;
  value: string;
  options: Array<{ value: string; label: string }>;
  onChange: (v: string) => void;
}) {
  return (
    <div className="flex flex-col gap-1.5">
      <span className="text-[12.5px] font-medium text-slate-600 dark:text-slate-300">{label}</span>
      <div className="flex items-center gap-0.5 p-1 rounded-lg bg-slate-900/5 dark:bg-white/6">
        {options.map((opt) => (
          <button
            key={opt.value}
            type="button"
            onClick={() => onChange(opt.value)}
            className={`flex-1 py-1.5 px-2 text-[12px] font-medium rounded-md transition-colors whitespace-nowrap ${
              value === opt.value
                ? 'bg-white dark:bg-slate-800 text-slate-950 dark:text-white shadow-sm'
                : 'text-slate-600 dark:text-slate-300 hover:text-slate-950 dark:hover:text-white'
            }`}
          >
            {opt.label}
          </button>
        ))}
      </div>
    </div>
  );
}

function ToggleRow({
  label,
  checked,
  onChange,
}: {
  label: string;
  checked: boolean;
  onChange: (v: boolean) => void;
}) {
  return (
    <label className="flex items-center justify-between gap-4 py-3 cursor-pointer">
      <span className="text-[13.5px] text-slate-800 dark:text-slate-200">{label}</span>
      <button
        type="button"
        role="switch"
        aria-checked={checked}
        onClick={() => onChange(!checked)}
        className={`relative w-10 h-5 rounded-full transition-colors shrink-0 ${
          checked ? 'bg-[#0067c0] dark:bg-[#4cc2ff]' : 'bg-slate-300 dark:bg-slate-700'
        }`}
      >
        <span
          className={`absolute top-0.5 left-0.5 w-4 h-4 rounded-full bg-white shadow transition-transform ${
            checked ? 'translate-x-5' : 'translate-x-0'
          }`}
        />
      </button>
    </label>
  );
}
