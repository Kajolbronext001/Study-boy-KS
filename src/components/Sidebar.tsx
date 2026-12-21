import {
  BookOpen,
  Clock,
  FolderOpen,
  Heart,
  History,
  Home,
  Info,
  Moon,
  Package,
  Palette,
  PanelLeftClose,
  PanelLeftOpen,
  Settings,
  Sparkles,
  Sun,
} from 'lucide-react';
import {
  APP_IDENTITY,
  type AppView,
  type ThemePreference,
  type UiStyle,
} from '../types/studyZone';

interface SidebarProps {
  activeView: AppView;
  collapsed: boolean;
  onSelectView: (view: AppView) => void;
  onToggleCollapse: () => void;
  hasActiveBook: boolean;
  favoritesCount: number;
  theme: ThemePreference;
  uiStyle: UiStyle;
  onChangeTheme: (theme: ThemePreference) => void;
  onToggleNeon: () => void;
}

interface NavEntry {
  id: AppView;
  label: string;
  icon: typeof Home;
  badge?: number;
}

export function Sidebar({
  activeView,
  collapsed,
  onSelectView,
  onToggleCollapse,
  hasActiveBook,
  favoritesCount,
  theme,
  uiStyle,
  onChangeTheme,
  onToggleNeon,
}: SidebarProps) {
  const primaryItems: NavEntry[] = [
    { id: 'library', label: 'Home Library', icon: Home },
    ...(hasActiveBook ? [{ id: 'reader' as AppView, label: 'Now Reading', icon: BookOpen }] : []),
    { id: 'recent', label: 'Recently Opened', icon: Clock },
    { id: 'favorites', label: 'Favorites', icon: Heart, badge: favoritesCount || undefined },
    { id: 'history', label: 'Reading History', icon: History },
    { id: 'folders', label: 'Watched Folders', icon: FolderOpen },
  ];

  const utilityItems: NavEntry[] = [
    { id: 'settings', label: 'Control Center', icon: Settings },
    { id: 'windowsPackage', label: 'Windows App & EXE', icon: Package },
    { id: 'about', label: 'About Study Zone', icon: Info },
  ];

  return (
    <aside
      aria-label="Primary navigation"
      className={`acrylic-panel flex flex-col shrink-0 h-full transition-[width] duration-200 ease-out select-none z-20 border-y-0 border-l-0 ${
        collapsed ? 'w-[68px]' : 'w-[236px]'
      }`}
    >
      {/* Brand header */}
      <div className="flex items-center justify-between px-3.5 h-14 shrink-0 border-b border-slate-900/6 dark:border-white/10">
        <button
          type="button"
          onClick={() => onSelectView('library')}
          className="flex items-center gap-2.5 min-w-0 text-left focus-visible:outline-2 rounded-lg"
          title="Study Zone Home"
        >
          <img
            src={APP_IDENTITY.iconPath}
            alt="Study Zone logo"
            referrerPolicy="no-referrer"
            className="w-8 h-8 rounded-lg object-cover shrink-0 shadow-sm"
          />
          {!collapsed && (
            <span className="text-[15.5px] font-bold tracking-tight text-slate-900 dark:text-slate-100 whitespace-nowrap truncate">
              {APP_IDENTITY.name}
            </span>
          )}
        </button>

        {!collapsed && (
          <button
            type="button"
            onClick={onToggleCollapse}
            aria-label="Collapse sidebar"
            title="Collapse sidebar"
            className="p-1.5 rounded-md text-slate-500 hover:text-slate-900 dark:text-slate-400 dark:hover:text-white hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors shrink-0"
          >
            <PanelLeftClose className="w-4 h-4" />
          </button>
        )}
      </div>

      {/* Expand button when collapsed */}
      {collapsed && (
        <div className="flex justify-center pt-2.5">
          <button
            type="button"
            onClick={onToggleCollapse}
            aria-label="Expand sidebar"
            title="Expand sidebar"
            className="p-2 rounded-lg text-slate-500 hover:text-slate-900 dark:text-slate-400 dark:hover:text-white hover:bg-slate-900/6 dark:hover:bg-white/8 transition-colors"
          >
            <PanelLeftOpen className="w-4 h-4" />
          </button>
        </div>
      )}

      {/* Primary links */}
      <nav className="flex-1 overflow-y-auto px-2.5 py-3 flex flex-col gap-0.5">
        {primaryItems.map((item) => {
          const Icon = item.icon;
          const active = activeView === item.id;
          return (
            <button
              key={item.id}
              type="button"
              onClick={() => onSelectView(item.id)}
              title={item.label}
              aria-current={active ? 'page' : undefined}
              className={`group flex items-center gap-3 w-full h-9 rounded-lg px-2.5 text-[13.5px] font-medium transition-all whitespace-nowrap ${
                collapsed ? 'justify-center px-0' : ''
              } ${
                active
                  ? 'accent-active-bg font-semibold'
                  : 'text-slate-700 dark:text-slate-300 hover:bg-slate-900/5 dark:hover:bg-white/6 hover:text-slate-950 dark:hover:text-white'
              }`}
            >
              <Icon className="w-4 h-4 shrink-0" />
              {!collapsed && <span className="truncate flex-1 text-left">{item.label}</span>}
              {!collapsed && item.badge !== undefined && (
                <span className="text-[11px] font-mono tabular-nums text-slate-500 dark:text-slate-400">
                  {item.badge}
                </span>
              )}
            </button>
          );
        })}
      </nav>

      {/* Quick Theme & UI Style Bar */}
      {!collapsed && (
        <div className="px-3 pb-2.5">
          <div
            role="group"
            aria-label="Quick appearance switcher"
            className="flex items-center justify-between gap-1 p-1 rounded-xl bg-slate-900/5 dark:bg-white/6 border border-slate-900/6 dark:border-white/8"
          >
            <button
              type="button"
              onClick={() => onChangeTheme('light')}
              title="Day Mode"
              aria-label="Switch to Day Mode"
              className={`flex-1 flex items-center justify-center py-1.5 rounded-lg transition-all ${
                theme === 'light'
                  ? 'bg-white text-slate-950 shadow-sm'
                  : 'text-slate-600 dark:text-slate-300 hover:text-slate-950 dark:hover:text-white'
              }`}
            >
              <Sun className="w-3.5 h-3.5" />
            </button>
            <button
              type="button"
              onClick={() => onChangeTheme('dark')}
              title="Dark Mode"
              aria-label="Switch to Dark Mode"
              className={`flex-1 flex items-center justify-center py-1.5 rounded-lg transition-all ${
                theme === 'dark'
                  ? 'bg-slate-800 text-white shadow-sm'
                  : 'text-slate-600 dark:text-slate-300 hover:text-slate-950 dark:hover:text-white'
              }`}
            >
              <Moon className="w-3.5 h-3.5" />
            </button>
            <button
              type="button"
              onClick={() => onChangeTheme('color')}
              title="Color Mode"
              aria-label="Switch to Color Mode"
              className={`flex-1 flex items-center justify-center py-1.5 rounded-lg transition-all ${
                theme === 'color'
                  ? 'accent-btn shadow-sm'
                  : 'text-slate-600 dark:text-slate-300 hover:text-slate-950 dark:hover:text-white'
              }`}
            >
              <Palette className="w-3.5 h-3.5" />
            </button>
            <button
              type="button"
              onClick={onToggleNeon}
              title={uiStyle === 'neonGaming' ? 'Neon Gaming active — click for Blur Glass' : 'Enable Neon Gaming Style'}
              aria-label="Toggle Neon Gaming UI Style"
              className={`flex-1 flex items-center justify-center py-1.5 rounded-lg transition-all ${
                uiStyle === 'neonGaming'
                  ? 'accent-btn shadow-sm'
                  : 'text-slate-600 dark:text-slate-300 hover:text-slate-950 dark:hover:text-white'
              }`}
            >
              <Sparkles className="w-3.5 h-3.5" />
            </button>
          </div>
        </div>
      )}

      {/* Utility links */}
      <div className="px-2.5 py-3 border-t border-slate-900/6 dark:border-white/10 flex flex-col gap-0.5 shrink-0">
        {utilityItems.map((item) => {
          const Icon = item.icon;
          const active = activeView === item.id;
          return (
            <button
              key={item.id}
              type="button"
              onClick={() => onSelectView(item.id)}
              title={item.label}
              aria-current={active ? 'page' : undefined}
              className={`group flex items-center gap-3 w-full h-9 rounded-lg px-2.5 text-[13.5px] font-medium transition-all whitespace-nowrap ${
                collapsed ? 'justify-center px-0' : ''
              } ${
                active
                  ? 'accent-active-bg font-semibold'
                  : 'text-slate-700 dark:text-slate-300 hover:bg-slate-900/5 dark:hover:bg-white/6 hover:text-slate-950 dark:hover:text-white'
              }`}
            >
              <Icon className="w-4 h-4 shrink-0" />
              {!collapsed && <span className="truncate text-left">{item.label}</span>}
            </button>
          );
        })}
      </div>
    </aside>
  );
}
