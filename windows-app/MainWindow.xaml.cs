using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using StudyZone.Services;

namespace StudyZone
{
    public partial class MainWindow : Window
    {
        private sealed class ContinuousSlot
        {
            public int PageNumber { get; set; }
            public Border Surface { get; set; }
            public Image ImageTarget { get; set; }
            public StackPanel TextPanel { get; set; }
            public bool IsRendered { get; set; }
            public bool IsRendering { get; set; }
            public string RenderedSignature { get; set; }
        }

        private readonly string[] _startupArgs;
        private readonly PdfRenderService _pdfService = new PdfRenderService();
        private readonly List<BookRecord> _books = new List<BookRecord>();
        private readonly List<string> _watchedFolders = new List<string>();
        private readonly List<BookmarkEntry> _bookmarks = new List<BookmarkEntry>();
        private readonly List<HistoryEntry> _history = new List<HistoryEntry>();
        private readonly List<int> _searchHitPages = new List<int>();
        private readonly List<ContinuousSlot> _continuousSlots = new List<ContinuousSlot>();

        private int _searchHitIndex = -1;
        private AppSettings _settings = new AppSettings();
        private BookRecord _activeBook;
        private string _libraryMode = "all"; // all | recent | favorites
        private string _utilityMode = "history"; // history | folders
        private bool _toolbarVisible = true;
        private bool _focusMode;
        private bool _autoScrolling;
        private int _scrollDirection = 1;
        private int _pageRotation;
        private bool _isReady;
        private bool _suppressUiEvents;
        private bool _isHoveringOverlay;
        private bool _inReader;
        private CancellationTokenSource _renderCts;

        // 800ms auto-hide timer for floating panels, zoom bar, and Show Controls
        private readonly DispatcherTimer _mouseIdleTimer;
        // Focus mode page number blink timer (150ms blink every 1000ms)
        private readonly DispatcherTimer _focusBlinkCycleTimer;
        private readonly DispatcherTimer _focusBlinkRestoreTimer;
        // Debounce timer for continuous visible-page rendering
        private readonly DispatcherTimer _continuousRenderTimer;
        // Debounce timer for smooth vertical zoom slider dragging
        private readonly DispatcherTimer _zoomDebounceTimer;
        // Lightweight Neon DJ RGB light timer (active ONLY in Neon Mode; 0% CPU in other themes)
        private readonly DispatcherTimer _neonTimer;
        private LinearGradientBrush _neonBorderBrush;
        private LinearGradientBrush _neonHaloBrush;
        private double _neonPhase;

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastTickSec;

        public MainWindow() : this(Array.Empty<string>())
        {
        }

        public MainWindow(string[] startupArgs)
        {
            _startupArgs = startupArgs ?? Array.Empty<string>();
            InitializeComponent();

            _mouseIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _mouseIdleTimer.Tick += OnMouseIdleTimeout;

            _focusBlinkCycleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _focusBlinkCycleTimer.Tick += OnFocusBlinkStart;

            _focusBlinkRestoreTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _focusBlinkRestoreTimer.Tick += OnFocusBlinkEnd;

            _continuousRenderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            _continuousRenderTimer.Tick += async (s, e) =>
            {
                _continuousRenderTimer.Stop();
                await RenderVisibleContinuousPagesAsync();
            };

            _zoomDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(65) };
            _zoomDebounceTimer.Tick += async (s, e) =>
            {
                _zoomDebounceTimer.Stop();
                if (_inReader) await RenderCurrentViewAsync(scrollToActivePage: false);
            };

            _neonTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
            _neonTimer.Tick += OnNeonAnimationTick;

            LoadPersistedState();
            ApplyAccentAndTheme(_settings.Theme, _settings.Accent);
            SyncSettingsToControls();
            RefreshLibrary();

            // Runs natively at the monitor's true refresh rate (50Hz–144Hz+)
            CompositionTarget.Rendering += OnRenderFrame;
            _isReady = true;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            DwmHelper.ApplyWindowChrome(
                this,
                _settings.Theme == "dark" || _settings.Theme == "neon",
                useAcrylicBackdrop: _settings.Theme == "color" || _settings.Theme == "neon");

            if (_startupArgs.Length > 0)
            {
                List<string> valid = _startupArgs.Where(File.Exists).ToList();
                if (valid.Count > 0)
                {
                    await ImportPathsAsync(valid, openFirst: true);
                }
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _mouseIdleTimer.Stop();
            _focusBlinkCycleTimer.Stop();
            _focusBlinkRestoreTimer.Stop();
            _continuousRenderTimer.Stop();
            _zoomDebounceTimer.Stop();
            _neonTimer.Stop();
            _renderCts?.Cancel();
            _pdfService.CancelPreload();
            _pdfService.Dispose();
            PowerHelper.AllowSleep();
            PersistState();
        }

        private void LoadPersistedState()
        {
            PersistedAppState state = StorageService.Load();
            if (state.Settings != null) _settings = state.Settings;
            if (state.WatchedFolders != null)
            {
                _watchedFolders.AddRange(state.WatchedFolders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase));
            }
            if (state.Bookmarks != null) _bookmarks.AddRange(state.Bookmarks);
            if (state.History != null) _history.AddRange(state.History);

            BookRecord about = BookParser.CreateAboutExample();
            SavedBookMeta savedAbout = state.Books?.FirstOrDefault(b => b.Id == about.Id);
            if (savedAbout != null)
            {
                about.CurrentPage = Math.Max(1, Math.Min(about.PageCount, savedAbout.CurrentPage));
                about.IsFavorite = savedAbout.IsFavorite;
                about.LastOpenedAtUtc = savedAbout.LastOpenedAtUtc;
            }
            _books.Add(about);

            if (state.Books != null)
            {
                foreach (SavedBookMeta meta in state.Books)
                {
                    if (meta.IsSample || string.IsNullOrEmpty(meta.FilePath) || !File.Exists(meta.FilePath)) continue;
                    if (_books.Any(b => b.Id == meta.Id)) continue;
                    _books.Add(new BookRecord
                    {
                        Id = meta.Id,
                        Title = meta.Title,
                        Author = meta.Author,
                        Format = meta.Format,
                        FilePath = meta.FilePath,
                        FolderPath = meta.FolderPath,
                        PageCount = Math.Max(1, meta.PageCount),
                        CurrentPage = Math.Max(1, meta.CurrentPage),
                        FileSizeBytes = meta.FileSizeBytes,
                        IsFavorite = meta.IsFavorite,
                        AddedAtUtc = meta.AddedAtUtc,
                        LastOpenedAtUtc = meta.LastOpenedAtUtc
                    });
                }
            }

            _activeBook = _books.FirstOrDefault();
            RefreshBookmarksList();
        }

        private void PersistState()
        {
            PersistedAppState state = new PersistedAppState
            {
                Settings = _settings,
                WatchedFolders = _watchedFolders.ToList(),
                Bookmarks = _bookmarks.ToList(),
                History = _history.Take(120).ToList(),
                Books = _books.Select(b => new SavedBookMeta
                {
                    Id = b.Id,
                    Title = b.Title,
                    Author = b.Author,
                    Format = b.Format,
                    FilePath = b.FilePath,
                    FolderPath = b.FolderPath,
                    PageCount = b.PageCount,
                    CurrentPage = b.CurrentPage,
                    FileSizeBytes = b.FileSizeBytes,
                    IsFavorite = b.IsFavorite,
                    IsSample = b.IsSample,
                    AddedAtUtc = b.AddedAtUtc,
                    LastOpenedAtUtc = b.LastOpenedAtUtc
                }).ToList()
            };
            StorageService.Save(state);
        }

        private void SyncSettingsToControls()
        {
            _suppressUiEvents = true;
            try
            {
                CmbReadingMode.SelectedIndex = Math.Max(0, Math.Min(9, _settings.ReadingModeIndex));
                SldScrollSpeed.Value = Math.Max(1, Math.Min(10, _settings.ScrollSpeed));
                TxtSpeedVal.Text = _settings.ScrollSpeed.ToString();
                SldBrightness.Value = _settings.Brightness;
                SldContrast.Value = _settings.Contrast;
                SldInvert.Value = _settings.InversionIntensity;
                SldColorIntensity.Value = _settings.ColorIntensity;
                TxtCustomBg.Text = _settings.CustomBgHex;
                TxtCustomText.Text = _settings.CustomTextHex;
                SldColumnWidth.Value = Math.Max(520, Math.Min(1800, _settings.ColumnWidth));
                SldFontSize.Value = Math.Max(12, Math.Min(34, _settings.TextFontSize));
                ChkAutoSave.IsChecked = _settings.AutoSavePosition;
                BtnScrollMode.Content = _settings.ScrollMode == "continuous" ? "Continuous" : "Page-Lock";
                BtnLayoutToggle.Content = _settings.PageLayout == "double" ? "2-Page" : "1-Page";
                BtnFitToggle.Content = _settings.FitMode switch
                {
                    "fitPage" => "Fit Page",
                    "manual" => "Actual",
                    _ => "Fit Width"
                };
                SldFocusZoom.Value = Math.Max(0.4, Math.Min(4.0, _settings.Zoom));
                UpdateZoomLabels();
                UpdateSliderLabels();
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        private void UpdateZoomLabels()
        {
            string pct = ((int)Math.Round(_settings.Zoom * 100)) + "%";
            TxtZoomPercent.Text = pct;
            TxtFocusZoomVal.Text = pct;
        }

        private void UpdateSliderLabels()
        {
            TxtBrightnessVal.Text = ((int)Math.Round(_settings.Brightness * 100)) + "%";
            TxtContrastVal.Text = ((int)Math.Round(_settings.Contrast * 100)) + "%";
            TxtInvertVal.Text = ((int)Math.Round(_settings.InversionIntensity * 100)) + "%";
            TxtColorIntensityVal.Text = ((int)Math.Round(_settings.ColorIntensity * 100)) + "%";
            TxtColumnWidthVal.Text = ((int)Math.Round(_settings.ColumnWidth)).ToString();
            TxtFontSizeVal.Text = ((int)Math.Round(_settings.TextFontSize)).ToString();
        }

        // ============ 50Hz–144Hz+ SMOOTH HARDWARE-PACED AUTO-SCROLL ============

        private void OnRenderFrame(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastTickSec;
            _lastTickSec = now;
            if (dt <= 0 || dt > 0.08 || !_autoScrolling || ReaderPanel.Visibility != Visibility.Visible) return;

            double speed = 24.0 + (_settings.ScrollSpeed * 28.0);
            double next = ReaderScrollViewer.VerticalOffset + (speed * _scrollDirection * dt);

            if (next < 0)
            {
                next = 0;
                _autoScrolling = false;
                BtnAutoScroll.Content = "▶ Scroll";
            }
            else if (next > ReaderScrollViewer.ScrollableHeight)
            {
                next = ReaderScrollViewer.ScrollableHeight;
                _autoScrolling = false;
                BtnAutoScroll.Content = "▶ Scroll";
            }
            ReaderScrollViewer.ScrollToVerticalOffset(next);
        }

        // ============ FOCUS MODE BLINK & 800ms MOUSE-IDLE AUTO-HIDE ============

        private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_inReader || ReaderPanel.Visibility != Visibility.Visible) return;
            ShowAutoHideOverlays();
            RestartIdleTimer();
        }

        private void OverlayControl_MouseEnter(object sender, MouseEventArgs e)
        {
            _isHoveringOverlay = true;
            _mouseIdleTimer.Stop();
        }

        private void OverlayControl_MouseLeave(object sender, MouseEventArgs e)
        {
            _isHoveringOverlay = false;
            RestartIdleTimer();
        }

        private void ShowAutoHideOverlays()
        {
            FloatingScrollBar.Visibility = Visibility.Visible;
            if (_focusMode)
            {
                BtnRestoreToolbar.Visibility = Visibility.Visible;
                FocusZoomPanel.Visibility = Visibility.Visible;
            }
            else if (!_toolbarVisible)
            {
                BtnRestoreToolbar.Visibility = Visibility.Visible;
                FocusZoomPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                BtnRestoreToolbar.Visibility = Visibility.Collapsed;
                FocusZoomPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void RestartIdleTimer()
        {
            if (_isHoveringOverlay) return;
            _mouseIdleTimer.Stop();
            _mouseIdleTimer.Start();
        }

        private void OnMouseIdleTimeout(object sender, EventArgs e)
        {
            _mouseIdleTimer.Stop();
            if (_isHoveringOverlay) return;
            if (!_inReader) return;

            FloatingScrollBar.Visibility = Visibility.Collapsed;
            if (_focusMode)
            {
                FocusZoomPanel.Visibility = Visibility.Collapsed;
                BtnRestoreToolbar.Visibility = Visibility.Collapsed;
            }
            else if (!_toolbarVisible)
            {
                BtnRestoreToolbar.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateFocusBlinkState()
        {
            if (_focusMode && _inReader)
            {
                FocusPageBadge.Visibility = Visibility.Visible;
                FocusPageBadge.Opacity = 1.0;
                TxtFocusPageNumber.Text = _activeBook != null ? _activeBook.CurrentPage.ToString() : "1";
                _focusBlinkCycleTimer.Start();
            }
            else
            {
                _focusBlinkCycleTimer.Stop();
                _focusBlinkRestoreTimer.Stop();
                FocusPageBadge.Visibility = Visibility.Collapsed;
                FocusPageBadge.Opacity = 1.0;
            }
        }

        private void OnFocusBlinkStart(object sender, EventArgs e)
        {
            if (!_focusMode || !_inReader) return;
            FocusPageBadge.Opacity = 0.08;
            _focusBlinkRestoreTimer.Stop();
            _focusBlinkRestoreTimer.Start();
        }

        private void OnFocusBlinkEnd(object sender, EventArgs e)
        {
            _focusBlinkRestoreTimer.Stop();
            FocusPageBadge.Opacity = 1.0;
        }

        // ============ WATER GLASS THEME & ACCENT ENGINE ============

        private ColorEffectSettings BuildColorSettings()
        {
            ReadingMode mode = _settings.ReadingModeIndex switch
            {
                1 => ReadingMode.PureDark,
                2 => ReadingMode.EyeProtection,
                3 => ReadingMode.FullInvert,
                4 => ReadingMode.Sepia,
                5 => ReadingMode.Grayscale,
                6 => ReadingMode.Custom,
                7 => ReadingMode.SoftAmberNight,
                8 => ReadingMode.MintCalm,
                9 => ReadingMode.TwilightBlue,
                _ => ReadingMode.Original
            };

            return new ColorEffectSettings
            {
                Mode = mode,
                Brightness = _settings.Brightness,
                Contrast = _settings.Contrast,
                InversionIntensity = _settings.InversionIntensity,
                ColorIntensity = _settings.ColorIntensity,
                CustomBackground = ParseHexColor(_settings.CustomBgHex, Color.FromRgb(16, 24, 38)),
                CustomText = ParseHexColor(_settings.CustomTextHex, Color.FromRgb(230, 237, 247))
            };
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(hex)) return fallback;
                object converted = ColorConverter.ConvertFromString(hex.Trim());
                return converted is Color c ? c : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private void EnsureNeonBrushes()
        {
            if (_neonBorderBrush == null)
            {
                _neonBorderBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1)
                };
                _neonBorderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 245, 255), 0.0));
                _neonBorderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(168, 85, 247), 0.33));
                _neonBorderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 46, 151), 0.66));
                _neonBorderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(57, 255, 20), 1.0));
            }
            if (_neonHaloBrush == null)
            {
                _neonHaloBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(1, 0),
                    EndPoint = new Point(0, 1)
                };
                _neonHaloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(145, 0, 245, 255), 0.0));
                _neonHaloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(145, 255, 46, 151), 0.5));
                _neonHaloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(145, 57, 255, 20), 1.0));
            }
        }

        private void OnNeonAnimationTick(object sender, EventArgs e)
        {
            if (_settings.Theme != "neon" || _neonBorderBrush == null || _neonHaloBrush == null)
            {
                _neonTimer.Stop();
                return;
            }

            _neonPhase += 0.09;
            double twoPi = Math.PI * 2.0;

            // Smooth rotating gradient direction (DJ moving light orbit around every button)
            double cx = 0.5 + 0.5 * Math.Cos(_neonPhase);
            double cy = 0.5 + 0.5 * Math.Sin(_neonPhase);
            _neonBorderBrush.StartPoint = new Point(cx, cy);
            _neonBorderBrush.EndPoint = new Point(1.0 - cx, 1.0 - cy);
            _neonHaloBrush.StartPoint = new Point(1.0 - cy, cx);
            _neonHaloBrush.EndPoint = new Point(cy, 1.0 - cx);

            // Subtle RGB DJ hue rotation + gentle flickering intensity (easy on eyes, futuristic vibe)
            double flicker = 0.78 + 0.22 * Math.Sin(_neonPhase * 2.7);
            byte haloA = (byte)Math.Max(90, Math.Min(210, Math.Round(175 * flicker)));

            Color c0 = HsvToRgb((_neonPhase * 52.0) % 360.0, 0.96, 1.0);
            Color c1 = HsvToRgb((_neonPhase * 52.0 + 95.0) % 360.0, 0.95, 1.0);
            Color c2 = HsvToRgb((_neonPhase * 52.0 + 190.0) % 360.0, 0.96, 1.0);
            Color c3 = HsvToRgb((_neonPhase * 52.0 + 285.0) % 360.0, 0.92, 1.0);

            _neonBorderBrush.GradientStops[0].Color = c0;
            _neonBorderBrush.GradientStops[1].Color = c1;
            _neonBorderBrush.GradientStops[2].Color = c2;
            _neonBorderBrush.GradientStops[3].Color = c3;

            _neonHaloBrush.GradientStops[0].Color = Color.FromArgb(haloA, c1.R, c1.G, c1.B);
            _neonHaloBrush.GradientStops[1].Color = Color.FromArgb(haloA, c2.R, c2.G, c2.B);
            _neonHaloBrush.GradientStops[2].Color = Color.FromArgb(haloA, c0.R, c0.G, c0.B);
            _ = twoPi;
        }

        private static Color HsvToRgb(double h, double s, double v)
        {
            h = ((h % 360.0) + 360.0) % 360.0;
            double c = v * s;
            double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
            double m = v - c;
            double r1 = 0, g1 = 0, b1 = 0;

            if (h < 60) { r1 = c; g1 = x; }
            else if (h < 120) { r1 = x; g1 = c; }
            else if (h < 180) { g1 = c; b1 = x; }
            else if (h < 240) { g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; b1 = c; }
            else { r1 = c; b1 = x; }

            return Color.FromRgb(
                (byte)Math.Round((r1 + m) * 255.0),
                (byte)Math.Round((g1 + m) * 255.0),
                (byte)Math.Round((b1 + m) * 255.0));
        }

        private void AnimateSmoothTransition(UIElement target)
        {
            if (target == null || !_isReady) return;
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0.76, 1.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            target.BeginAnimation(OpacityProperty, fade);
        }

        private void ApplyAccentAndTheme(string mode, string accent)
        {
            _settings.Theme = mode;
            _settings.Accent = accent;
            var res = Application.Current.Resources;

            Color accentColor = accent switch
            {
                "cyan" => Color.FromRgb(6, 182, 212),
                "violet" => Color.FromRgb(139, 92, 246),
                "emerald" => Color.FromRgb(16, 185, 129),
                "amber" => Color.FromRgb(245, 158, 11),
                "rose" => Color.FromRgb(244, 63, 94),
                _ => Color.FromRgb(37, 99, 235)
            };

            if (mode == "day")
            {
                // Theme 1: Day Mode — White background, Blue transparent buttons & popups, Black text
                _neonTimer.Stop();
                SetBrush("BgBrush", Color.FromRgb(255, 255, 255));
                SetBrush("BgBrushAlt", Color.FromRgb(248, 251, 255));
                SetBrush("PanelBrush", Color.FromArgb(242, 250, 252, 255));
                SetBrush("GlassBrush", Color.FromArgb(228, 239, 246, 255));
                SetBrush("GlassBorderBrush", Color.FromArgb(140, 37, 99, 235));
                SetBrush("CardBrush", Color.FromArgb(246, 255, 255, 255));
                SetBrush("CardHoverBrush", Color.FromArgb(240, 235, 244, 255));
                SetBrush("BorderBrushSoft", Color.FromArgb(62, 37, 99, 235));
                SetBrush("TextPrimary", Color.FromRgb(15, 23, 42));
                SetBrush("TextMuted", Color.FromRgb(51, 65, 85));
                res["StageBrush"] = new LinearGradientBrush(Color.FromRgb(241, 245, 249), Color.FromRgb(226, 236, 252), 55);
                SetBrush("AccentBrush", Color.FromRgb(37, 99, 235));
                SetBrush("AccentSoftBrush", Color.FromArgb(34, 37, 99, 235));
                SetBrush("AccentTextBrush", Colors.White);

                // Blue transparent glass buttons
                SetBrush("ButtonBgBrush", Color.FromArgb(44, 37, 99, 235));
                SetBrush("ButtonHoverBgBrush", Color.FromArgb(88, 37, 99, 235));
                SetBrush("ButtonBorderBrush", Color.FromArgb(145, 37, 99, 235));
                SetBrush("ButtonHoverBorderBrush", Color.FromRgb(29, 78, 216));
                SetBrush("ButtonHaloBrush", Color.FromArgb(72, 59, 130, 246));
                SetBrush("ButtonTextBrush", Color.FromRgb(10, 20, 42));
                SetBrush("AccentBtnBgBrush", Color.FromArgb(215, 37, 99, 235));
                SetBrush("AccentBtnHoverBgBrush", Color.FromArgb(242, 29, 78, 216));
                SetBrush("AccentBtnBorderBrush", Color.FromArgb(180, 96, 165, 250));
                SetBrush("AccentBtnTextBrush", Colors.White);
                SetBrush("NavHoverBgBrush", Color.FromArgb(42, 37, 99, 235));
                SetBrush("NavBorderBrush", Color.FromArgb(100, 37, 99, 235));
            }
            else if (mode == "color")
            {
                // Theme 3: Color Mode (RGB) — Multicolor RGB gradient background & distinct stylish gradient buttons
                _neonTimer.Stop();
                var bgRgb = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                bgRgb.GradientStops.Add(new GradientStop(Color.FromRgb(12, 22, 62), 0.0));
                bgRgb.GradientStops.Add(new GradientStop(Color.FromRgb(59, 23, 108), 0.38));
                bgRgb.GradientStops.Add(new GradientStop(Color.FromRgb(124, 19, 87), 0.72));
                bgRgb.GradientStops.Add(new GradientStop(Color.FromRgb(13, 100, 114), 1.0));
                res["BgBrush"] = bgRgb;

                var stageRgb = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                stageRgb.GradientStops.Add(new GradientStop(Color.FromRgb(10, 18, 48), 0.0));
                stageRgb.GradientStops.Add(new GradientStop(Color.FromRgb(42, 18, 76), 0.55));
                stageRgb.GradientStops.Add(new GradientStop(Color.FromRgb(11, 70, 86), 1.0));
                res["StageBrush"] = stageRgb;

                SetBrush("BgBrushAlt", Color.FromArgb(205, 24, 18, 56));
                SetBrush("PanelBrush", Color.FromArgb(208, 20, 18, 52));
                SetBrush("GlassBrush", Color.FromArgb(224, 24, 18, 58));
                SetBrush("GlassBorderBrush", Color.FromArgb(170, 236, 72, 153));
                SetBrush("CardBrush", Color.FromArgb(198, 24, 22, 60));
                SetBrush("CardHoverBrush", Color.FromArgb(226, 42, 28, 84));
                SetBrush("BorderBrushSoft", Color.FromArgb(100, 192, 132, 252));
                SetBrush("TextPrimary", Color.FromRgb(250, 252, 255));
                SetBrush("TextMuted", Color.FromRgb(220, 230, 255));
                SetBrush("AccentBrush", Color.FromRgb(34, 211, 238));
                SetBrush("AccentSoftBrush", Color.FromArgb(56, 236, 72, 153));
                SetBrush("AccentTextBrush", Color.FromRgb(10, 16, 36));

                // Distinct stylish RGB gradient buttons
                var btnGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                btnGrad.GradientStops.Add(new GradientStop(Color.FromArgb(150, 6, 182, 212), 0.0));
                btnGrad.GradientStops.Add(new GradientStop(Color.FromArgb(165, 139, 92, 246), 0.5));
                btnGrad.GradientStops.Add(new GradientStop(Color.FromArgb(155, 236, 72, 153), 1.0));
                res["ButtonBgBrush"] = btnGrad;

                var btnHoverGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                btnHoverGrad.GradientStops.Add(new GradientStop(Color.FromArgb(220, 34, 211, 238), 0.0));
                btnHoverGrad.GradientStops.Add(new GradientStop(Color.FromArgb(225, 168, 85, 247), 0.5));
                btnHoverGrad.GradientStops.Add(new GradientStop(Color.FromArgb(220, 244, 114, 182), 1.0));
                res["ButtonHoverBgBrush"] = btnHoverGrad;

                var borderGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
                borderGrad.GradientStops.Add(new GradientStop(Color.FromRgb(56, 189, 248), 0.0));
                borderGrad.GradientStops.Add(new GradientStop(Color.FromRgb(244, 114, 182), 0.5));
                borderGrad.GradientStops.Add(new GradientStop(Color.FromRgb(52, 211, 153), 1.0));
                res["ButtonBorderBrush"] = borderGrad;
                SetBrush("ButtonHoverBorderBrush", Colors.White);
                res["ButtonHaloBrush"] = borderGrad;
                SetBrush("ButtonTextBrush", Colors.White);

                res["AccentBtnBgBrush"] = btnHoverGrad;
                res["AccentBtnHoverBgBrush"] = btnGrad;
                SetBrush("AccentBtnBorderBrush", Color.FromArgb(200, 255, 255, 255));
                SetBrush("AccentBtnTextBrush", Colors.White);
                SetBrush("NavHoverBgBrush", Color.FromArgb(72, 168, 85, 247));
                SetBrush("NavBorderBrush", Color.FromArgb(145, 34, 211, 238));
            }
            else if (mode == "neon")
            {
                // Theme 4: Neon Mode — Lightly dark futuristic gaming style with live moving RGB DJ button lights!
                EnsureNeonBrushes();

                var bgNeon = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                bgNeon.GradientStops.Add(new GradientStop(Color.FromRgb(18, 20, 38), 0.0));
                bgNeon.GradientStops.Add(new GradientStop(Color.FromRgb(28, 22, 54), 0.55));
                bgNeon.GradientStops.Add(new GradientStop(Color.FromRgb(14, 30, 48), 1.0));
                res["BgBrush"] = bgNeon;

                var stageNeon = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                stageNeon.GradientStops.Add(new GradientStop(Color.FromRgb(14, 16, 32), 0.0));
                stageNeon.GradientStops.Add(new GradientStop(Color.FromRgb(22, 16, 42), 1.0));
                res["StageBrush"] = stageNeon;

                SetBrush("BgBrushAlt", Color.FromArgb(228, 20, 24, 46));
                SetBrush("PanelBrush", Color.FromArgb(222, 18, 21, 42));
                SetBrush("GlassBrush", Color.FromArgb(232, 20, 22, 44));
                res["GlassBorderBrush"] = _neonBorderBrush;
                SetBrush("CardBrush", Color.FromArgb(218, 24, 28, 54));
                SetBrush("CardHoverBrush", Color.FromArgb(238, 34, 30, 68));
                SetBrush("BorderBrushSoft", Color.FromArgb(120, 0, 245, 255));
                SetBrush("TextPrimary", Color.FromRgb(242, 253, 255));
                SetBrush("TextMuted", Color.FromRgb(175, 212, 232));
                Color na = accent == "sapphire" ? Color.FromRgb(0, 245, 255) : accentColor;
                SetBrush("AccentBrush", na);
                SetBrush("AccentSoftBrush", Color.FromArgb(56, na.R, na.G, na.B));
                SetBrush("AccentTextBrush", Color.FromRgb(6, 14, 26));

                // Live animated RGB DJ moving border & halo around ALL buttons
                SetBrush("ButtonBgBrush", Color.FromArgb(185, 22, 24, 52));
                SetBrush("ButtonHoverBgBrush", Color.FromArgb(225, 38, 28, 76));
                res["ButtonBorderBrush"] = _neonBorderBrush;
                SetBrush("ButtonHoverBorderBrush", Colors.White);
                res["ButtonHaloBrush"] = _neonHaloBrush;
                SetBrush("ButtonTextBrush", Color.FromRgb(245, 254, 255));

                var neonAccentFill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                neonAccentFill.GradientStops.Add(new GradientStop(Color.FromArgb(220, 0, 215, 245), 0.0));
                neonAccentFill.GradientStops.Add(new GradientStop(Color.FromArgb(220, 168, 85, 247), 1.0));
                res["AccentBtnBgBrush"] = neonAccentFill;
                res["AccentBtnHoverBgBrush"] = _neonBorderBrush;
                res["AccentBtnBorderBrush"] = _neonBorderBrush;
                SetBrush("AccentBtnTextBrush", Colors.White);
                SetBrush("NavHoverBgBrush", Color.FromArgb(62, 0, 245, 255));
                res["NavBorderBrush"] = _neonBorderBrush;

                _neonTimer.Start();
            }
            else
            {
                // Theme 2: Dark Mode — Black/Dark background, Red transparent buttons & popups, White text
                _neonTimer.Stop();
                SetBrush("BgBrush", Color.FromRgb(9, 9, 13));
                SetBrush("BgBrushAlt", Color.FromRgb(16, 16, 23));
                SetBrush("PanelBrush", Color.FromArgb(232, 14, 14, 21));
                SetBrush("GlassBrush", Color.FromArgb(236, 20, 12, 16));
                SetBrush("GlassBorderBrush", Color.FromArgb(150, 239, 68, 68));
                SetBrush("CardBrush", Color.FromArgb(228, 18, 18, 27));
                SetBrush("CardHoverBrush", Color.FromArgb(240, 38, 16, 22));
                SetBrush("BorderBrushSoft", Color.FromArgb(72, 248, 113, 113));
                SetBrush("TextPrimary", Color.FromRgb(255, 255, 255));
                SetBrush("TextMuted", Color.FromRgb(203, 213, 225));
                SetBrush("StageBrush", Color.FromRgb(6, 6, 10));
                SetBrush("AccentBrush", Color.FromRgb(239, 68, 68));
                SetBrush("AccentSoftBrush", Color.FromArgb(48, 239, 68, 68));
                SetBrush("AccentTextBrush", Colors.White);

                // Red transparent glass buttons
                SetBrush("ButtonBgBrush", Color.FromArgb(58, 239, 68, 68));
                SetBrush("ButtonHoverBgBrush", Color.FromArgb(110, 239, 68, 68));
                SetBrush("ButtonBorderBrush", Color.FromArgb(155, 248, 113, 113));
                SetBrush("ButtonHoverBorderBrush", Color.FromRgb(254, 202, 202));
                SetBrush("ButtonHaloBrush", Color.FromArgb(92, 239, 68, 68));
                SetBrush("ButtonTextBrush", Colors.White);
                SetBrush("AccentBtnBgBrush", Color.FromArgb(200, 220, 38, 38));
                SetBrush("AccentBtnHoverBgBrush", Color.FromArgb(235, 239, 68, 68));
                SetBrush("AccentBtnBorderBrush", Color.FromArgb(190, 254, 202, 202));
                SetBrush("AccentBtnTextBrush", Colors.White);
                SetBrush("NavHoverBgBrush", Color.FromArgb(52, 239, 68, 68));
                SetBrush("NavBorderBrush", Color.FromArgb(130, 248, 113, 113));
            }

            if (IsLoaded)
            {
                DwmHelper.ApplyWindowChrome(this, mode != "day", mode == "color" || mode == "neon");
                AnimateSmoothTransition(Content as UIElement);
            }
        }

        private static void SetBrush(string key, Color color)
        {
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }

        private void ShowPanel(string panel)
        {
            bool goingReader = panel == "reader";
            _inReader = goingReader;

            LibraryPanel.Visibility = panel == "library" ? Visibility.Visible : Visibility.Collapsed;
            UtilityListPanel.Visibility = panel == "utility" ? Visibility.Visible : Visibility.Collapsed;
            ReaderPanel.Visibility = goingReader ? Visibility.Visible : Visibility.Collapsed;
            SettingsPanel.Visibility = panel == "settings" ? Visibility.Visible : Visibility.Collapsed;
            AboutPanel.Visibility = panel == "about" ? Visibility.Visible : Visibility.Collapsed;

            // Requirement 6: Left sidebar ALWAYS hides completely when a PDF/book is opened!
            if (goingReader)
            {
                SidebarCol.Width = new GridLength(0);
                SidebarPanel.Visibility = Visibility.Collapsed;
                PowerHelper.PreventSleep(); // Requirement 12: prevent sleep & lock while reading
            }
            else
            {
                SidebarCol.Width = new GridLength(248);
                SidebarPanel.Visibility = Visibility.Visible;
                _autoScrolling = false;
                BtnAutoScroll.Content = "▶ Scroll";
                _mouseIdleTimer.Stop();
                FloatingScrollBar.Visibility = Visibility.Collapsed;
                FocusZoomPanel.Visibility = Visibility.Collapsed;
                BtnRestoreToolbar.Visibility = Visibility.Collapsed;
                PowerHelper.AllowSleep(); // Requirement 12: restore Windows power & timeout immediately
            }

            UpdateFocusBlinkState();
        }

        // ============ LIBRARY ============

        private void RefreshLibrary()
        {
            string query = TxtLibrarySearch?.Text?.Trim().ToLowerInvariant() ?? string.Empty;
            string formatFilter = (CmbFormatFilter?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All Formats";
            int sortIdx = CmbSortBooks?.SelectedIndex ?? 0;

            IEnumerable<BookRecord> items = _books;
            if (_libraryMode == "favorites") items = items.Where(b => b.IsFavorite);
            if (_libraryMode == "recent") items = items.Where(b => b.LastOpenedAtUtc.HasValue);
            if (formatFilter != "All Formats")
            {
                items = items.Where(b => string.Equals(b.Format, formatFilter, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrEmpty(query))
            {
                items = items.Where(b =>
                    (b.Title ?? "").ToLowerInvariant().Contains(query) ||
                    (b.Author ?? "").ToLowerInvariant().Contains(query) ||
                    (b.Format ?? "").ToLowerInvariant().Contains(query));
            }

            items = sortIdx switch
            {
                1 => items.OrderBy(b => b.Title),
                2 => items.OrderByDescending(b => b.PageCount > 0 ? (double)b.CurrentPage / b.PageCount : 0),
                3 => items.OrderByDescending(b => b.PageCount),
                4 => items.OrderByDescending(b => b.AddedAtUtc),
                _ => items.OrderByDescending(b => b.LastOpenedAtUtc ?? DateTime.MinValue).ThenByDescending(b => b.AddedAtUtc)
            };

            List<BookRecord> filtered = items.ToList();
            BooksItemsControl.ItemsSource = null;
            BooksItemsControl.ItemsSource = filtered;

            TxtLibraryHeading.Text = _libraryMode switch
            {
                "favorites" => "Favorites",
                "recent" => "Recently Opened",
                _ => "Library"
            };

            int favCount = _books.Count(b => b.IsFavorite);
            BtnNavFavorites.Content = favCount > 0 ? "Favorites (" + favCount + ")" : "Favorites";

            string folderWord = _watchedFolders.Count == 1 ? "folder" : "folders";
            string bookWord = filtered.Count == 1 ? "book" : "books";
            TxtLibraryCount.Text = filtered.Count + " " + bookWord + " · " + _watchedFolders.Count + " " + folderWord + " · Offline local shelf";

            BookRecord latest = _books.OrderByDescending(b => b.LastOpenedAtUtc ?? DateTime.MinValue).FirstOrDefault();
            if (latest != null)
            {
                ContinueCard.Visibility = Visibility.Visible;
                TxtContinueBadge.Text = latest.IsSample ? "EXAMPLE PDF · READY TO READ" : "CONTINUE READING";
                TxtContinueTitle.Text = latest.Title;
                TxtContinueMeta.Text = latest.Author + " · " + latest.Format + " · Page " + latest.CurrentPage + " of " + latest.PageCount + " (" + latest.ProgressText + ")";
                BtnContinueReading.Content = "Open at Page " + latest.CurrentPage;
                BtnContinueReading.Tag = latest.Id;
            }
            else
            {
                ContinueCard.Visibility = Visibility.Collapsed;
            }
        }

        private void RefreshTocDrawer()
        {
            if (_activeBook == null) return;

            List<PdfOutlineItem> outlines = !_activeBook.IsSample && _activeBook.Format == "PDF" && _pdfService.IsLoaded
                ? _pdfService.Outlines
                : new List<PdfOutlineItem>();

            PdfOutlineList.ItemsSource = null;
            PdfOutlineList.ItemsSource = outlines;
            TxtNoOutlineHint.Visibility = outlines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            List<BookmarkEntry> bookMarks = _bookmarks
                .Where(b => b.BookId == _activeBook.Id)
                .OrderBy(b => b.Page)
                .ToList();
            ReaderBookmarksList.ItemsSource = null;
            ReaderBookmarksList.ItemsSource = bookMarks;

            _suppressUiEvents = true;
            try
            {
                SldPageScrub.Minimum = 1;
                SldPageScrub.Maximum = Math.Max(1, _activeBook.PageCount);
                SldPageScrub.Value = Math.Max(1, Math.Min(Math.Max(1, _activeBook.PageCount), _activeBook.CurrentPage));
                TxtScrubLabel.Text = _activeBook.CurrentPage + " / " + _activeBook.PageCount;
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        private async Task OpenBookAsync(BookRecord book, int? overridePage = null)
        {
            if (book == null) return;

            _activeBook = book;
            _pageRotation = 0;
            if (overridePage.HasValue)
            {
                book.CurrentPage = Math.Max(1, overridePage.Value);
            }
            book.LastOpenedAtUtc = DateTime.UtcNow;

            ShowPanel("reader");
            TxtReaderTitle.Text = book.Title;
            TxtReaderStatus.Visibility = Visibility.Visible;
            TxtReaderStatus.Text = "Loading " + book.Format + "...";
            SpreadPanel.Visibility = Visibility.Collapsed;
            ContinuousPagesHost.Visibility = Visibility.Collapsed;

            if (!book.IsSample && !string.IsNullOrEmpty(book.FilePath))
            {
                if (!File.Exists(book.FilePath))
                {
                    TxtReaderStatus.Text = "File was moved or deleted: " + book.FilePath;
                    return;
                }

                if (book.Format == "PDF")
                {
                    var result = await _pdfService.OpenAsync(book.FilePath);
                    if (!result.Success)
                    {
                        TxtReaderStatus.Text = result.Error ?? "Could not render this PDF.";
                        return;
                    }
                    book.PageCount = (int)Math.Max(1u, result.PageCount);
                    book.CurrentPage = Math.Max(1, Math.Min(book.PageCount, book.CurrentPage));
                }
                else if (book.Pages == null || book.Pages.Count == 0)
                {
                    var parsed = await Task.Run(() => BookParser.LoadFromFileAsync(book.FilePath));
                    if (parsed.Record == null)
                    {
                        TxtReaderStatus.Text = parsed.Error ?? "Unable to open this file.";
                        return;
                    }
                    book.Pages = parsed.Record.Pages;
                    book.PageCount = parsed.Record.PageCount;
                    book.Author = parsed.Record.Author;
                    book.CurrentPage = Math.Max(1, Math.Min(book.PageCount, book.CurrentPage));
                }
            }

            _history.RemoveAll(h => h.BookId == book.Id && (DateTime.UtcNow - h.OpenedAtUtc).TotalMinutes < 2);
            _history.Insert(0, new HistoryEntry
            {
                BookId = book.Id,
                BookTitle = book.Title,
                Format = book.Format,
                Page = book.CurrentPage,
                OpenedAtUtc = DateTime.UtcNow
            });

            RefreshLibrary();
            RefreshTocDrawer();
            PersistState();
            await RenderCurrentViewAsync(scrollToActivePage: true);
        }

        // ============ FULL-SCREEN DPI-AWARE PAGE WIDTH CALCULATION ============

        private double CalculateDisplayWidth(bool twoPage)
        {
            double viewportW = ReaderScrollViewer.ActualWidth > 120
                ? ReaderScrollViewer.ActualWidth - 56
                : Math.Max(600, ActualWidth - 80);

            double viewportH = ReaderScrollViewer.ActualHeight > 120
                ? ReaderScrollViewer.ActualHeight - 48
                : Math.Max(460, ActualHeight - 140);

            double slotW = twoPage ? Math.Max(300, (viewportW - 22) / 2.0) : viewportW;

            if (_settings.FitMode == "fitPage")
            {
                double aspect = (_activeBook != null && _activeBook.Format == "PDF" && !_activeBook.IsSample && _pdfService.IsLoaded)
                    ? _pdfService.GetPageAspectRatio(_activeBook.CurrentPage, _pageRotation)
                    : 1.38;
                double fitW = viewportH / Math.Max(0.45, aspect);
                return Math.Max(320, Math.Min(3600, fitW * _settings.Zoom));
            }

            if (_settings.FitMode == "fitWidth")
            {
                return Math.Max(340, Math.Min(3800, slotW * _settings.Zoom));
            }

            // Actual / manual full-display zoom (40% to 400%)
            double baseW = Math.Max(640, Math.Min(slotW, _settings.ColumnWidth));
            return Math.Max(320, Math.Min(3800, baseW * _settings.Zoom));
        }

        private uint CalculateSharpPixelWidth(double displayWidth)
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            double scaleX = Math.Max(1.0, dpi.DpiScaleX);
            // 1.6x supersampling on top of real physical monitor DPI keeps text razor sharp!
            double sharp = displayWidth * scaleX * 1.6;
            return (uint)Math.Max(640, Math.Min(4096, Math.Round(sharp)));
        }

        private void UpdatePageIndicators()
        {
            if (_activeBook == null) return;
            _activeBook.CurrentPage = Math.Max(1, Math.Min(Math.Max(1, _activeBook.PageCount), _activeBook.CurrentPage));
            BtnPageIndicator.Content = _activeBook.CurrentPage + " / " + _activeBook.PageCount;
            TxtFocusPageNumber.Text = _activeBook.CurrentPage.ToString();
            TxtReaderTitle.Text = _activeBook.Title;
            ReadingProgressBar.Value = _activeBook.PageCount > 1
                ? ((_activeBook.CurrentPage - 1.0) / (_activeBook.PageCount - 1.0)) * 100.0
                : 100.0;
            UpdateZoomLabels();

            _suppressUiEvents = true;
            try
            {
                SldPageScrub.Maximum = Math.Max(1, _activeBook.PageCount);
                SldPageScrub.Value = _activeBook.CurrentPage;
                TxtScrubLabel.Text = _activeBook.CurrentPage + " / " + _activeBook.PageCount;
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        private async Task RenderCurrentViewAsync(bool scrollToActivePage = false)
        {
            if (_activeBook == null) return;

            TxtReaderStatus.Visibility = Visibility.Collapsed;
            UpdatePageIndicators();

            if (_settings.ScrollMode == "continuous")
            {
                SpreadPanel.Visibility = Visibility.Collapsed;
                ContinuousPagesHost.Visibility = Visibility.Visible;
                BuildContinuousHost();
                if (scrollToActivePage)
                {
                    ScrollToContinuousPage(_activeBook.CurrentPage);
                }
                await RenderVisibleContinuousPagesAsync();
            }
            else
            {
                ContinuousPagesHost.Visibility = Visibility.Collapsed;
                SpreadPanel.Visibility = Visibility.Visible;
                await RenderLockedSpreadAsync();
                if (scrollToActivePage)
                {
                    ReaderScrollViewer.ScrollToTop();
                }
            }

            if (_settings.AutoSavePosition) PersistState();
        }

        // ============ STRICT PAGE-LOCK SPREAD RENDERER ============

        private async Task RenderLockedSpreadAsync()
        {
            _renderCts?.Cancel();
            _renderCts = new CancellationTokenSource();
            CancellationToken token = _renderCts.Token;

            bool twoPage = _settings.PageLayout == "double" && _activeBook.CurrentPage < _activeBook.PageCount;
            double widthPx = CalculateDisplayWidth(twoPage);
            uint sharpPx = CalculateSharpPixelWidth(widthPx);
            ColorEffectSettings colorSettings = BuildColorSettings();

            await RenderSlotAsync(
                _activeBook, _activeBook.CurrentPage, widthPx, sharpPx, colorSettings,
                PrimaryPageSurface, PrimaryPageImage, PrimaryTextPanel,
                TxtPageHeader, TxtPageTitle, TxtPageBody, token);

            if (twoPage)
            {
                SecondaryPageSurface.Visibility = Visibility.Visible;
                await RenderSlotAsync(
                    _activeBook, _activeBook.CurrentPage + 1, widthPx, sharpPx, colorSettings,
                    SecondaryPageSurface, SecondaryPageImage, SecondaryTextPanel,
                    TxtPageHeader2, TxtPageTitle2, TxtPageBody2, token);
            }
            else
            {
                SecondaryPageSurface.Visibility = Visibility.Collapsed;
            }

            // Smart ±5 background preloading (previous 5 & next 5 pages) for instant next/prev turns
            if (!token.IsCancellationRequested && !_activeBook.IsSample && _activeBook.Format == "PDF" && _pdfService.IsLoaded)
            {
                _pdfService.SchedulePreloadWindow(_activeBook.CurrentPage, sharpPx, colorSettings, _pageRotation, radius: 5);
            }
        }

        // ============ TRUE SEAMLESS FULL-DOCUMENT CONTINUOUS MODE ============

        private void BuildContinuousHost()
        {
            _continuousSlots.Clear();
            ContinuousPagesHost.Children.Clear();

            double widthPx = CalculateDisplayWidth(twoPage: false);
            bool isNativePdf = !_activeBook.IsSample && _activeBook.Format == "PDF" && _pdfService.IsLoaded;
            ColorEffectSettings colorSettings = BuildColorSettings();

            for (int p = 1; p <= _activeBook.PageCount; p++)
            {
                double estHeight = isNativePdf
                    ? Math.Round(widthPx * _pdfService.GetPageAspectRatio(p, _pageRotation))
                    : Math.Max(420, Math.Round(widthPx * 1.25));

                Border surface = new Border
                {
                    Width = widthPx,
                    MinHeight = isNativePdf ? estHeight : 320,
                    Height = isNativePdf ? estHeight : double.NaN,
                    Margin = new Thickness(0, 0, 0, 18),
                    CornerRadius = new CornerRadius(6),
                    Background = isNativePdf ? Brushes.White : Brushes.White,
                    UseLayoutRounding = true,
                    SnapsToDevicePixels = true
                };

                Grid grid = new Grid();
                Image img = new Image
                {
                    Stretch = Stretch.Uniform,
                    Visibility = Visibility.Collapsed
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

                StackPanel textPanel = new StackPanel
                {
                    Margin = new Thickness(44, 36, 44, 36),
                    Visibility = Visibility.Collapsed
                };

                if (!isNativePdf && _activeBook.Pages != null && p - 1 < _activeBook.Pages.Count && string.IsNullOrEmpty(_activeBook.Pages[p - 1].ImageEntryName))
                {
                    BookPage bp = _activeBook.Pages[p - 1];
                    TextBlock h = new TextBlock { Text = bp.Header ?? (_activeBook.Title + " · Page " + p), FontSize = 11.5, Margin = new Thickness(0, 0, 0, 12) };
                    TextBlock t = new TextBlock { Text = bp.Title ?? string.Empty, FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 16), TextWrapping = TextWrapping.Wrap, Visibility = string.IsNullOrWhiteSpace(bp.Title) ? Visibility.Collapsed : Visibility.Visible };
                    double fSize = Math.Max(12, Math.Min(38, _settings.TextFontSize * _settings.Zoom));
                    TextBlock b = new TextBlock { Text = bp.Body ?? string.Empty, FontSize = fSize, LineHeight = fSize * 1.7, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Georgia") };
                    ApplyTextSurfaceColors(surface, h, t, b, colorSettings);
                    textPanel.Children.Add(h);
                    textPanel.Children.Add(t);
                    textPanel.Children.Add(b);
                    textPanel.Visibility = Visibility.Visible;
                }

                grid.Children.Add(img);
                grid.Children.Add(textPanel);
                surface.Child = grid;
                ContinuousPagesHost.Children.Add(surface);

                _continuousSlots.Add(new ContinuousSlot
                {
                    PageNumber = p,
                    Surface = surface,
                    ImageTarget = img,
                    TextPanel = textPanel
                });
            }

            ContinuousPagesHost.UpdateLayout();
        }

        private void ScrollToContinuousPage(int pageNumber)
        {
            if (_continuousSlots.Count == 0) return;
            int idx = Math.Max(0, Math.Min(_continuousSlots.Count - 1, pageNumber - 1));
            ContinuousPagesHost.UpdateLayout();
            double offset = 0;
            for (int i = 0; i < idx; i++)
            {
                double h = double.IsNaN(_continuousSlots[i].Surface.Height)
                    ? Math.Max(360, _continuousSlots[i].Surface.ActualHeight)
                    : _continuousSlots[i].Surface.Height;
                offset += h + 18;
            }
            ReaderScrollViewer.ScrollToVerticalOffset(offset);
        }

        private void ReaderScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (!_inReader || _activeBook == null || _settings.ScrollMode != "continuous" || _continuousSlots.Count == 0) return;

            // Update visible current page number smoothly from scroll position
            double midY = ReaderScrollViewer.VerticalOffset + (ReaderScrollViewer.ViewportHeight * 0.35);
            double acc = 0;
            int detectedPage = 1;
            for (int i = 0; i < _continuousSlots.Count; i++)
            {
                double h = double.IsNaN(_continuousSlots[i].Surface.Height)
                    ? Math.Max(360, _continuousSlots[i].Surface.ActualHeight)
                    : _continuousSlots[i].Surface.Height;
                if (midY <= acc + h + 18)
                {
                    detectedPage = i + 1;
                    break;
                }
                acc += h + 18;
                detectedPage = i + 1;
            }

            if (_activeBook.CurrentPage != detectedPage)
            {
                _activeBook.CurrentPage = detectedPage;
                UpdatePageIndicators();
            }

            _continuousRenderTimer.Stop();
            _continuousRenderTimer.Start();
        }

        private async Task RenderVisibleContinuousPagesAsync()
        {
            if (_activeBook == null || _settings.ScrollMode != "continuous" || _continuousSlots.Count == 0) return;

            bool isNativePdf = !_activeBook.IsSample && _activeBook.Format == "PDF" && _pdfService.IsLoaded;
            bool isCbz = _activeBook.Format == "CBZ";
            if (!isNativePdf && !isCbz) return;

            double widthPx = CalculateDisplayWidth(twoPage: false);
            uint sharpPx = CalculateSharpPixelWidth(widthPx);
            ColorEffectSettings colorSettings = BuildColorSettings();
            string signature = sharpPx + "|" + _settings.ReadingModeIndex + "|" + _settings.Brightness + "|" + _settings.Contrast + "|" + _settings.InversionIntensity + "|" + _settings.ColorIntensity + "|" + _pageRotation + "|" + _settings.CustomBgHex + "|" + _settings.CustomTextHex;

            double viewTop = ReaderScrollViewer.VerticalOffset - 1400;
            double viewBottom = ReaderScrollViewer.VerticalOffset + ReaderScrollViewer.ViewportHeight + 1600;
            int activePage = _activeBook.CurrentPage;
            double acc = 0;

            List<ContinuousSlot> toRender = new List<ContinuousSlot>();
            foreach (ContinuousSlot slot in _continuousSlots)
            {
                double h = double.IsNaN(slot.Surface.Height)
                    ? Math.Max(360, slot.Surface.ActualHeight)
                    : slot.Surface.Height;
                bool nearViewport = (acc + h >= viewTop) && (acc <= viewBottom);
                bool inPreloadWindow = Math.Abs(slot.PageNumber - activePage) <= 5;
                acc += h + 18;

                if (nearViewport || inPreloadWindow)
                {
                    if ((!slot.IsRendered || slot.RenderedSignature != signature) && !slot.IsRendering)
                    {
                        toRender.Add(slot);
                    }
                }
                else if (slot.IsRendered)
                {
                    // Release far-off decoded bitmaps outside ±5 buffer to keep RAM healthy
                    slot.ImageTarget.Source = null;
                    slot.IsRendered = false;
                }
            }

            // Render nearest pages to current view first for zero perceived delay
            toRender.Sort((a, b) => Math.Abs(a.PageNumber - activePage).CompareTo(Math.Abs(b.PageNumber - activePage)));

            foreach (ContinuousSlot slot in toRender)
            {
                slot.IsRendering = true;
                try
                {
                    // Instant 0ms fast path if already warm in PDF two-tier cache
                    BitmapSource bmp = null;
                    if (isNativePdf)
                    {
                        bmp = _pdfService.TryGetCachedPage(slot.PageNumber, sharpPx, colorSettings, _pageRotation)
                              ?? await _pdfService.RenderPageAsync(slot.PageNumber, sharpPx, colorSettings, _pageRotation);
                    }
                    else
                    {
                        bmp = await Task.Run(() => BookParser.LoadCbzPageBitmap(_activeBook.FilePath, _activeBook.Pages[slot.PageNumber - 1].ImageEntryName, colorSettings));
                    }

                    if (bmp != null && _settings.ScrollMode == "continuous")
                    {
                        slot.ImageTarget.Source = bmp;
                        slot.ImageTarget.Visibility = Visibility.Visible;
                        slot.TextPanel.Visibility = Visibility.Collapsed;
                        slot.Surface.Background = Brushes.Transparent;
                        slot.IsRendered = true;
                        slot.RenderedSignature = signature;
                    }
                }
                catch
                {
                    // Keep slot safely intact if skipped
                }
                finally
                {
                    slot.IsRendering = false;
                }
            }

            // Keep ±5 pages warm in background cache after current view updates
            if (isNativePdf)
            {
                _pdfService.SchedulePreloadWindow(_activeBook.CurrentPage, sharpPx, colorSettings, _pageRotation, radius: 5);
            }
        }

        private async Task RenderSlotAsync(
            BookRecord book,
            int pageNum,
            double widthPx,
            uint sharpPx,
            ColorEffectSettings colorSettings,
            Border surface,
            Image imageTarget,
            StackPanel textPanel,
            TextBlock headerTarget,
            TextBlock titleTarget,
            TextBlock bodyTarget,
            CancellationToken token)
        {
            bool isNativePdf = !book.IsSample && book.Format == "PDF" && _pdfService.IsLoaded;
            bool isCbz = book.Format == "CBZ" && book.Pages != null && pageNum <= book.Pages.Count && !string.IsNullOrEmpty(book.Pages[pageNum - 1].ImageEntryName);

            if (isNativePdf || isCbz)
            {
                textPanel.Visibility = Visibility.Collapsed;
                imageTarget.Visibility = Visibility.Visible;
                imageTarget.Width = widthPx;
                surface.Width = widthPx;
                surface.Background = Brushes.Transparent;

                try
                {
                    if (isNativePdf)
                    {
                        // Instant 0ms display when page was preloaded in the ±5 cache window
                        BitmapSource cached = _pdfService.TryGetCachedPage(pageNum, sharpPx, colorSettings, _pageRotation);
                        if (cached != null)
                        {
                            imageTarget.Source = cached;
                            return;
                        }
                    }

                    BitmapSource bmp = isNativePdf
                        ? await _pdfService.RenderPageAsync(pageNum, sharpPx, colorSettings, _pageRotation, token)
                        : await Task.Run(() => BookParser.LoadCbzPageBitmap(book.FilePath, book.Pages[pageNum - 1].ImageEntryName, colorSettings), token);

                    if (!token.IsCancellationRequested)
                    {
                        imageTarget.Source = bmp;
                    }
                }
                catch (OperationCanceledException)
                {
                    // Superseded by newer page navigation
                }
                catch (Exception ex)
                {
                    textPanel.Visibility = Visibility.Visible;
                    imageTarget.Visibility = Visibility.Collapsed;
                    headerTarget.Text = "Render Error";
                    titleTarget.Text = "Could not display page " + pageNum;
                    bodyTarget.Text = ex.Message;
                }
                return;
            }

            // Styled Text Book Page (EPUB, FB2, HTML, RTF, TXT, and About example PDF)
            imageTarget.Visibility = Visibility.Collapsed;
            textPanel.Visibility = Visibility.Visible;
            surface.Width = widthPx;
            ApplyTextSurfaceColors(surface, headerTarget, titleTarget, bodyTarget, colorSettings);

            BookPage page = (book.Pages != null && pageNum - 1 < book.Pages.Count) ? book.Pages[pageNum - 1] : null;
            headerTarget.Text = page?.Header ?? (book.Title + " · Page " + pageNum);
            titleTarget.Text = page?.Title ?? string.Empty;
            titleTarget.Visibility = string.IsNullOrWhiteSpace(titleTarget.Text) ? Visibility.Collapsed : Visibility.Visible;
            bodyTarget.Text = page?.Body ?? string.Empty;
            bodyTarget.FontSize = Math.Max(12, Math.Min(38, _settings.TextFontSize * _settings.Zoom));
            bodyTarget.LineHeight = bodyTarget.FontSize * 1.7;
        }

        private static void ApplyTextSurfaceColors(
            Border surface, TextBlock header, TextBlock title, TextBlock body, ColorEffectSettings settings)
        {
            switch (settings.Mode)
            {
                case ReadingMode.PureDark:
                    surface.Background = Brushes.Black;
                    header.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                    title.Foreground = Brushes.White;
                    body.Foreground = new SolidColorBrush(Color.FromRgb(242, 245, 250));
                    break;
                case ReadingMode.EyeProtection:
                    surface.Background = new SolidColorBrush(Color.FromRgb(242, 232, 207));
                    header.Foreground = new SolidColorBrush(Color.FromRgb(107, 94, 72));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(42, 34, 24));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(56, 46, 32));
                    break;
                case ReadingMode.FullInvert:
                    surface.Background = new SolidColorBrush(Color.FromRgb(11, 15, 24));
                    header.Foreground = new SolidColorBrush(Color.FromRgb(120, 175, 235));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(226, 240, 255));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(215, 230, 250));
                    break;
                case ReadingMode.Sepia:
                    surface.Background = new SolidColorBrush(Color.FromRgb(244, 230, 200));
                    header.Foreground = new SolidColorBrush(Color.FromRgb(115, 92, 62));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(58, 42, 24));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(68, 50, 28));
                    break;
                case ReadingMode.Grayscale:
                    surface.Background = new SolidColorBrush(Color.FromRgb(240, 240, 240));
                    header.Foreground = new SolidColorBrush(Color.FromRgb(95, 95, 95));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(25, 25, 25));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(40, 40, 40));
                    break;
                case ReadingMode.Custom:
                    surface.Background = new SolidColorBrush(settings.CustomBackground);
                    header.Foreground = new SolidColorBrush(settings.CustomText);
                    title.Foreground = new SolidColorBrush(settings.CustomText);
                    body.Foreground = new SolidColorBrush(settings.CustomText);
                    break;
                case ReadingMode.SoftAmberNight:
                    surface.Background = new SolidColorBrush(Color.FromRgb(32, 24, 18));
                    header.Foreground = new SolidColorBrush(Color.FromRgb(186, 152, 106));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(250, 228, 184));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(244, 218, 170));
                    break;
                case ReadingMode.MintCalm:
                    surface.Background = new SolidColorBrush(Color.FromRgb(231, 243, 234));
                    header.Foreground = new SolidColorBrush(Color.FromRgb(74, 107, 86));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(22, 46, 32));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(34, 58, 44));
                    break;
                case ReadingMode.TwilightBlue:
                    surface.Background = new SolidColorBrush(Color.FromRgb(17, 26, 44));
                    header.Foreground = new SolidColorBrush(Color.FromRgb(138, 165, 206));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(236, 242, 252));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(224, 234, 248));
                    break;
                default:
                    surface.Background = Brushes.White;
                    header.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                    break;
            }
        }

        // ============ IMPORT & UTILITY ============

        private async Task ImportPathsAsync(IEnumerable<string> rawPaths, bool openFirst)
        {
            List<string> filePaths = new List<string>();
            foreach (string raw in rawPaths)
            {
                if (Directory.Exists(raw))
                {
                    if (!_watchedFolders.Contains(raw, StringComparer.OrdinalIgnoreCase))
                    {
                        _watchedFolders.Add(raw);
                    }
                    try
                    {
                        foreach (string f in Directory.EnumerateFiles(raw, "*.*", SearchOption.AllDirectories))
                        {
                            if (BookParser.SupportedExtensions.Contains(Path.GetExtension(f)))
                            {
                                filePaths.Add(f);
                            }
                        }
                    }
                    catch
                    {
                        // Skip inaccessible subfolders
                    }
                }
                else if (File.Exists(raw))
                {
                    filePaths.Add(raw);
                }
            }

            BookRecord firstAdded = null;
            List<string> errors = new List<string>();

            foreach (string path in filePaths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string stableId = BookParser.MakeStableId(path);
                BookRecord existing = _books.FirstOrDefault(b => b.Id == stableId);
                if (existing != null)
                {
                    firstAdded ??= existing;
                    continue;
                }

                var result = await Task.Run(() => BookParser.LoadFromFileAsync(path));
                if (result.Record != null)
                {
                    _books.Insert(0, result.Record);
                    firstAdded ??= result.Record;
                }
                else if (!string.IsNullOrEmpty(result.Error))
                {
                    errors.Add(result.Error);
                }
            }

            RefreshLibrary();
            PersistState();

            if (errors.Count > 0)
            {
                MessageBox.Show(string.Join("\n\n", errors.Take(4)), "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            if (openFirst && firstAdded != null)
            {
                await OpenBookAsync(firstAdded);
            }
        }

        private void RefreshBookmarksList()
        {
            BookmarksList.ItemsSource = null;
            BookmarksList.ItemsSource = _bookmarks;
        }

        private void RefreshUtilityPanel(string mode)
        {
            _utilityMode = mode;
            UtilityListBox.ItemsSource = null;

            if (mode == "folders")
            {
                TxtUtilityTitle.Text = "Watched Folders";
                TxtUtilitySub.Text = "Folders scanned for DRM-free books";
                BtnUtilityAction.Content = "Add Folder";
                UtilityListBox.ItemsSource = _watchedFolders.Count > 0
                    ? _watchedFolders.ToList()
                    : new List<string> { "No folders added yet. Click 'Add Folder' or 'Scan Folder...'." };
            }
            else
            {
                TxtUtilityTitle.Text = "Reading History";
                TxtUtilitySub.Text = "Double-click any entry to jump back in";
                BtnUtilityAction.Content = "Clear History";
                UtilityListBox.ItemsSource = _history.Count > 0
                    ? _history.Select(h => h.DisplayText).ToList()
                    : new List<string> { "No reading history yet." };
            }

            ShowPanel("utility");
        }

        // ============ EVENT HANDLERS ============

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private async void Window_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (dropped != null && dropped.Length > 0)
                {
                    await ImportPathsAsync(dropped, openFirst: true);
                }
            }
        }

        private void BtnShowLibrary_Click(object sender, RoutedEventArgs e)
        {
            _libraryMode = "all";
            _focusMode = false;
            TocDrawer.Visibility = Visibility.Collapsed;
            RefreshLibrary();
            ShowPanel("library");
        }

        private void BtnShowRecent_Click(object sender, RoutedEventArgs e)
        {
            _libraryMode = "recent";
            _focusMode = false;
            RefreshLibrary();
            ShowPanel("library");
        }

        private void BtnShowFavorites_Click(object sender, RoutedEventArgs e)
        {
            _libraryMode = "favorites";
            _focusMode = false;
            RefreshLibrary();
            ShowPanel("library");
        }

        private void BtnShowHistory_Click(object sender, RoutedEventArgs e) => RefreshUtilityPanel("history");
        private void BtnShowFolders_Click(object sender, RoutedEventArgs e) => RefreshUtilityPanel("folders");

        private async void BtnShowReader_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook != null) await OpenBookAsync(_activeBook);
        }

        private void BtnShowSettings_Click(object sender, RoutedEventArgs e)
        {
            _focusMode = false;
            RefreshBookmarksList();
            ShowPanel("settings");
        }

        private void BtnShowAbout_Click(object sender, RoutedEventArgs e)
        {
            _focusMode = false;
            ShowPanel("about");
        }

        private void BtnThemeDay_Click(object sender, RoutedEventArgs e) { ApplyAccentAndTheme("day", _settings.Accent); PersistState(); }
        private void BtnThemeDark_Click(object sender, RoutedEventArgs e) { ApplyAccentAndTheme("dark", _settings.Accent); PersistState(); }
        private void BtnThemeColor_Click(object sender, RoutedEventArgs e) { ApplyAccentAndTheme("color", _settings.Accent); PersistState(); }
        private void BtnThemeNeon_Click(object sender, RoutedEventArgs e) { ApplyAccentAndTheme("neon", _settings.Accent); PersistState(); }

        private void BtnAccent_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string accent)
            {
                ApplyAccentAndTheme(_settings.Theme, accent);
                PersistState();
            }
        }

        private async void BtnAddBooks_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "Open Books in Study Zone",
                Multiselect = true,
                Filter = "All Supported Books|*.pdf;*.epub;*.cbz;*.fb2;*.html;*.htm;*.xhtml;*.rtf;*.txt;*.md;*.csv;*.json;*.xml|PDF Documents|*.pdf|EPUB Ebooks|*.epub|Comic Archives (CBZ)|*.cbz|All Files|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                await ImportPathsAsync(dlg.FileNames, openFirst: true);
            }
        }

        private async void BtnScanFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolderDialog dlg = new OpenFolderDialog
            {
                Title = "Select a Book Folder to Scan",
                Multiselect = false
            };
            if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FolderName))
            {
                await ImportPathsAsync(new[] { dlg.FolderName }, openFirst: false);
            }
        }

        private async void BtnUtilityAction_Click(object sender, RoutedEventArgs e)
        {
            if (_utilityMode == "folders")
            {
                OpenFolderDialog dlg = new OpenFolderDialog { Title = "Add Watched Book Folder" };
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FolderName))
                {
                    await ImportPathsAsync(new[] { dlg.FolderName }, openFirst: false);
                    RefreshUtilityPanel("folders");
                }
            }
            else
            {
                _history.Clear();
                PersistState();
                RefreshUtilityPanel("history");
            }
        }

        private async void UtilityListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_utilityMode == "history" && UtilityListBox.SelectedIndex >= 0 && UtilityListBox.SelectedIndex < _history.Count)
            {
                HistoryEntry entry = _history[UtilityListBox.SelectedIndex];
                BookRecord match = _books.FirstOrDefault(b => b.Id == entry.BookId);
                if (match != null) await OpenBookAsync(match, entry.Page);
            }
        }

        private async void BtnContinueReading_Click(object sender, RoutedEventArgs e)
        {
            string id = BtnContinueReading.Tag as string;
            BookRecord match = _books.FirstOrDefault(b => b.Id == id) ?? _books.FirstOrDefault();
            if (match != null) await OpenBookAsync(match);
        }

        private async void BtnOpenBookFromItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string id)
            {
                BookRecord match = _books.FirstOrDefault(b => b.Id == id);
                if (match != null) await OpenBookAsync(match);
            }
        }

        private void BtnToggleFavorite_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string id)
            {
                BookRecord match = _books.FirstOrDefault(b => b.Id == id);
                if (match != null)
                {
                    match.IsFavorite = !match.IsFavorite;
                    RefreshLibrary();
                    PersistState();
                }
            }
        }

        private void BtnRemoveBook_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string id)
            {
                BookRecord match = _books.FirstOrDefault(b => b.Id == id);
                if (match == null) return;
                if (match.IsSample)
                {
                    MessageBox.Show("The built-in 'Study Zone — About' example cannot be deleted.", "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _books.Remove(match);
                _bookmarks.RemoveAll(b => b.BookId == id);
                if (_activeBook?.Id == id) _activeBook = _books.FirstOrDefault();
                RefreshLibrary();
                RefreshBookmarksList();
                PersistState();
            }
        }

        private void TxtLibrarySearch_TextChanged(object sender, TextChangedEventArgs e) { if (_isReady) RefreshLibrary(); }
        private void CmbFormatFilter_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (_isReady) RefreshLibrary(); }
        private void CmbSortBooks_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (_isReady) RefreshLibrary(); }

        // ============ NAVIGATION, ZOOM, ROTATE & TOC ============

        private async void BtnPrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null || _activeBook.CurrentPage <= 1) return;
            int step = (_settings.ScrollMode == "pageLock" && _settings.PageLayout == "double") ? 2 : 1;
            _activeBook.CurrentPage = Math.Max(1, _activeBook.CurrentPage - step);
            await RenderCurrentViewAsync(scrollToActivePage: true);
        }

        private async void BtnNextPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null || _activeBook.CurrentPage >= _activeBook.PageCount) return;
            int step = (_settings.ScrollMode == "pageLock" && _settings.PageLayout == "double") ? 2 : 1;
            _activeBook.CurrentPage = Math.Min(_activeBook.PageCount, _activeBook.CurrentPage + step);
            await RenderCurrentViewAsync(scrollToActivePage: true);
        }

        private async void BtnGoToPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null) return;
            Window dialog = new Window
            {
                Title = "Go to Page",
                Width = 310,
                Height = 165,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = (Brush)Application.Current.Resources["PanelBrush"]
            };
            StackPanel stack = new StackPanel { Margin = new Thickness(18) };
            stack.Children.Add(new TextBlock { Text = "Enter page (1 – " + _activeBook.PageCount + "):", Foreground = (Brush)Application.Current.Resources["TextPrimary"], Margin = new Thickness(0, 0, 0, 8) });
            TextBox input = new TextBox { Text = _activeBook.CurrentPage.ToString(), Style = (Style)Application.Current.Resources["ModernTextBox"] };
            stack.Children.Add(input);
            Button ok = new Button { Content = "Jump", IsDefault = true, Style = (Style)Application.Current.Resources["AccentButton"], Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, Width = 84 };
            ok.Click += (s, args) => { dialog.DialogResult = true; dialog.Close(); };
            stack.Children.Add(ok);
            dialog.Content = stack;
            input.SelectAll();
            input.Focus();

            if (dialog.ShowDialog() == true && int.TryParse(input.Text.Trim(), out int page))
            {
                _activeBook.CurrentPage = Math.Max(1, Math.Min(_activeBook.PageCount, page));
                await RenderCurrentViewAsync(scrollToActivePage: true);
            }
        }

        private void BtnToggleToc_Click(object sender, RoutedEventArgs e)
        {
            bool open = TocDrawer.Visibility != Visibility.Visible;
            if (open) RefreshTocDrawer();
            TocDrawer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void PdfOutlineList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PdfOutlineList.SelectedItem is PdfOutlineItem item && _activeBook != null && item.PageNumber > 0)
            {
                int target = item.PageNumber;
                PdfOutlineList.SelectedItem = null;
                _activeBook.CurrentPage = Math.Max(1, Math.Min(_activeBook.PageCount, target));
                TocDrawer.Visibility = Visibility.Collapsed;
                await RenderCurrentViewAsync(scrollToActivePage: true);
            }
        }

        private async void ReaderBookmarksList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReaderBookmarksList.SelectedItem is BookmarkEntry bm && _activeBook != null)
            {
                int target = bm.Page;
                ReaderBookmarksList.SelectedItem = null;
                _activeBook.CurrentPage = Math.Max(1, Math.Min(_activeBook.PageCount, target));
                TocDrawer.Visibility = Visibility.Collapsed;
                await RenderCurrentViewAsync(scrollToActivePage: true);
            }
        }

        private async void SldPageScrub_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _suppressUiEvents || _activeBook == null) return;
            int target = (int)Math.Round(e.NewValue);
            if (target != _activeBook.CurrentPage)
            {
                _activeBook.CurrentPage = Math.Max(1, Math.Min(_activeBook.PageCount, target));
                TxtScrubLabel.Text = _activeBook.CurrentPage + " / " + _activeBook.PageCount;
                await RenderCurrentViewAsync(scrollToActivePage: true);
            }
        }

        private async void BtnRotatePage_Click(object sender, RoutedEventArgs e)
        {
            _pageRotation = (_pageRotation + 90) % 360;
            await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private async void CmbReadingMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.ReadingModeIndex = CmbReadingMode.SelectedIndex;
            PersistState();
            if (ReaderPanel.Visibility == Visibility.Visible)
            {
                await RenderCurrentViewAsync(scrollToActivePage: false);
                AnimateSmoothTransition(ReaderScrollViewer);
            }
        }

        private async void BtnQuickReadingMode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tagStr && int.TryParse(tagStr, out int idx))
            {
                _settings.ReadingModeIndex = Math.Max(0, Math.Min(9, idx));
                _suppressUiEvents = true;
                CmbReadingMode.SelectedIndex = _settings.ReadingModeIndex;
                _suppressUiEvents = false;
                PersistState();
                if (ReaderPanel.Visibility == Visibility.Visible)
                {
                    await RenderCurrentViewAsync(scrollToActivePage: false);
                    AnimateSmoothTransition(ReaderScrollViewer);
                }
                else
                {
                    string modeName = (CmbReadingMode.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Selected";
                    MessageBox.Show("Reading mode updated to: " + modeName, "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        private async void BtnQuickInvert_Click(object sender, RoutedEventArgs e)
        {
            _settings.ReadingModeIndex = _settings.ReadingModeIndex == 3 ? 0 : 3;
            _suppressUiEvents = true;
            CmbReadingMode.SelectedIndex = _settings.ReadingModeIndex;
            _suppressUiEvents = false;
            PersistState();
            await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private async void BtnLayoutToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.PageLayout = _settings.PageLayout == "double" ? "single" : "double";
            BtnLayoutToggle.Content = _settings.PageLayout == "double" ? "2-Page" : "1-Page";
            PersistState();
            await RenderCurrentViewAsync(scrollToActivePage: true);
        }

        private async void BtnScrollMode_Click(object sender, RoutedEventArgs e)
        {
            _settings.ScrollMode = _settings.ScrollMode == "continuous" ? "pageLock" : "continuous";
            BtnScrollMode.Content = _settings.ScrollMode == "continuous" ? "Continuous" : "Page-Lock";
            PersistState();
            await RenderCurrentViewAsync(scrollToActivePage: true);
        }

        private async void BtnFitToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_settings.FitMode == "fitWidth")
            {
                _settings.FitMode = "fitPage";
                _settings.Zoom = 1.0;
                BtnFitToggle.Content = "Fit Page";
            }
            else if (_settings.FitMode == "fitPage")
            {
                _settings.FitMode = "manual";
                _settings.Zoom = 1.0;
                BtnFitToggle.Content = "Actual";
            }
            else
            {
                _settings.FitMode = "fitWidth";
                _settings.Zoom = 1.0;
                BtnFitToggle.Content = "Fit Width";
            }
            SyncSettingsToControls();
            PersistState();
            await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private async void BtnZoomIn_Click(object sender, RoutedEventArgs e)
        {
            _settings.Zoom = Math.Min(4.0, Math.Round(_settings.Zoom + 0.15, 2));
            SyncSettingsToControls();
            PersistState();
            await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private async void BtnZoomOut_Click(object sender, RoutedEventArgs e)
        {
            _settings.Zoom = Math.Max(0.4, Math.Round(_settings.Zoom - 0.15, 2));
            SyncSettingsToControls();
            PersistState();
            await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private void SldFocusZoom_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _suppressUiEvents || !_inReader) return;
            _settings.Zoom = Math.Max(0.4, Math.Min(4.0, Math.Round(e.NewValue, 2)));
            UpdateZoomLabels();
            _zoomDebounceTimer.Stop();
            _zoomDebounceTimer.Start();
        }

        // Strict Page-Lock wheel behavior: NEVER advances to next/previous page on wheel!
        // Only Ctrl+Wheel zooms (up to 400% full screen).
        private async void ReaderScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                _settings.Zoom = e.Delta > 0
                    ? Math.Min(4.0, Math.Round(_settings.Zoom + 0.12, 2))
                    : Math.Max(0.4, Math.Round(_settings.Zoom - 0.12, 2));
                SyncSettingsToControls();
                await RenderCurrentViewAsync(scrollToActivePage: false);
            }
        }

        private void BtnToggleSearch_Click(object sender, RoutedEventArgs e)
        {
            bool open = SearchBar.Visibility != Visibility.Visible;
            SearchBar.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open) TxtSearchBook.Focus();
        }

        private async void TxtSearchBook_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) await RunBookSearchAsync();
        }

        private async void BtnSearchNext_Click(object sender, RoutedEventArgs e) => await RunBookSearchAsync();

        private async Task RunBookSearchAsync()
        {
            if (_activeBook == null) return;
            string q = TxtSearchBook.Text.Trim();
            if (string.IsNullOrEmpty(q))
            {
                TxtSearchStatus.Text = "";
                return;
            }

            if (_activeBook.Pages == null || _activeBook.Pages.Count == 0)
            {
                TxtSearchStatus.Text = "Text search works for EPUB/TXT/RTF/HTML/FB2";
                return;
            }

            _searchHitPages.Clear();
            foreach (BookPage p in _activeBook.Pages)
            {
                string blob = ((p.Title ?? "") + " " + (p.Body ?? ""));
                if (blob.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _searchHitPages.Add(p.PageNumber);
                }
            }

            if (_searchHitPages.Count == 0)
            {
                TxtSearchStatus.Text = "0 matches";
                return;
            }

            _searchHitIndex = (_searchHitIndex + 1) % _searchHitPages.Count;
            int target = _searchHitPages[_searchHitIndex];
            TxtSearchStatus.Text = (_searchHitIndex + 1) + " / " + _searchHitPages.Count + " (p." + target + ")";
            _activeBook.CurrentPage = target;
            await RenderCurrentViewAsync(scrollToActivePage: true);
        }

        private void BtnBookmark_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null) return;
            BookmarkEntry existing = _bookmarks.FirstOrDefault(b => b.BookId == _activeBook.Id && b.Page == _activeBook.CurrentPage);
            if (existing != null)
            {
                _bookmarks.Remove(existing);
                MessageBox.Show("Bookmark removed from page " + _activeBook.CurrentPage + ".", "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                _bookmarks.Insert(0, new BookmarkEntry
                {
                    Id = Guid.NewGuid().ToString("N"),
                    BookId = _activeBook.Id,
                    BookTitle = _activeBook.Title,
                    Page = _activeBook.CurrentPage
                });
                MessageBox.Show("Bookmarked: " + _activeBook.Title + " — Page " + _activeBook.CurrentPage, "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            RefreshBookmarksList();
            if (TocDrawer.Visibility == Visibility.Visible) RefreshTocDrawer();
            PersistState();
        }

        private void BtnDeleteBookmark_Click(object sender, RoutedEventArgs e)
        {
            if (BookmarksList.SelectedItem is BookmarkEntry entry)
            {
                _bookmarks.Remove(entry);
                RefreshBookmarksList();
                PersistState();
            }
        }

        private async void BookmarksList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (BookmarksList.SelectedItem is BookmarkEntry entry)
            {
                BookRecord match = _books.FirstOrDefault(b => b.Id == entry.BookId);
                if (match != null) await OpenBookAsync(match, entry.Page);
            }
        }

        private void BtnDocInfo_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null) return;
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            double mb = _activeBook.FileSizeBytes / (1024.0 * 1024.0);
            int outlineCount = _activeBook.Format == "PDF" && !_activeBook.IsSample ? _pdfService.Outlines.Count : 0;
            MessageBox.Show(
                "Title: " + _activeBook.Title + "\n" +
                "Format: " + _activeBook.Format + "\n" +
                "Pages: " + _activeBook.PageCount + "\n" +
                "Current Page: " + _activeBook.CurrentPage + "\n" +
                "File Size: " + mb.ToString("0.00") + " MB\n" +
                "Embedded PDF Topics: " + outlineCount + "\n" +
                "Display DPI Scale: " + (int)Math.Round(dpi.DpiScaleX * 100) + "%\n" +
                "Screen Sleep Lock: Active (Restores automatically on exit)\n" +
                "Scroll Mode: " + (_settings.ScrollMode == "continuous" ? "Continuous Full-PDF" : "Strict Page-Lock") + "\n" +
                "Path: " + (string.IsNullOrEmpty(_activeBook.FilePath) ? "Built-in Example" : _activeBook.FilePath),
                "Study Zone — Document Info",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async void BtnTranslate_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null) return;
            if (!_settings.TranslateConsentGranted)
            {
                MessageBoxResult consent = MessageBox.Show(
                    "Study Zone works 100% offline by default.\n\nDo you allow sending the current page's text to Google Translate (internet required)?",
                    "Translation Permission",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (consent != MessageBoxResult.Yes) return;
                _settings.TranslateConsentGranted = true;
                PersistState();
            }

            string text = string.Empty;
            if (_activeBook.Pages != null && _activeBook.CurrentPage >= 1 && _activeBook.CurrentPage <= _activeBook.Pages.Count)
            {
                text = _activeBook.Pages[_activeBook.CurrentPage - 1].Body ?? string.Empty;
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                MessageBox.Show("No selectable text detected on this page (for scanned PDFs, use a text-layer document or copy text manually).", "Study Zone Translate", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var res = await TranslateService.TranslateAsync(text, "bn", "auto");
            MessageBox.Show(res.Result, res.Ok ? "Translated to Bengali (" + res.DetectedLang + ")" : "Translate Unavailable", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ============ FOCUS MODE & TOOLBAR TOGGLES ============

        private void BtnFocusMode_Click(object sender, RoutedEventArgs e)
        {
            _focusMode = !_focusMode;
            _toolbarVisible = !_focusMode;
            ApplyReaderChrome();
            UpdateFocusBlinkState();

            if (_focusMode)
            {
                ShowAutoHideOverlays();
                RestartIdleTimer();
            }
        }

        private void BtnToggleToolbar_Click(object sender, RoutedEventArgs e)
        {
            _toolbarVisible = !_toolbarVisible;
            ApplyReaderChrome();
            if (!_toolbarVisible)
            {
                ShowAutoHideOverlays();
                RestartIdleTimer();
            }
        }

        private void BtnRestoreControls_Click(object sender, RoutedEventArgs e)
        {
            _focusMode = false;
            _toolbarVisible = true;
            _mouseIdleTimer.Stop();
            ApplyReaderChrome();
            UpdateFocusBlinkState();
        }

        private void ApplyReaderChrome()
        {
            ReaderToolbar.Visibility = _toolbarVisible ? Visibility.Visible : Visibility.Collapsed;
            if (_toolbarVisible && !_focusMode)
            {
                BtnRestoreToolbar.Visibility = Visibility.Collapsed;
                FocusZoomPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnFullscreen_Click(object sender, RoutedEventArgs e)
        {
            if (WindowStyle == WindowStyle.None)
            {
                WindowStyle = WindowStyle.SingleBorderWindow;
                WindowState = WindowState.Normal;
            }
            else
            {
                WindowStyle = WindowStyle.None;
                WindowState = WindowState.Maximized;
            }
        }

        private void BtnAutoScroll_Click(object sender, RoutedEventArgs e)
        {
            _autoScrolling = !_autoScrolling;
            _scrollDirection = 1;
            BtnAutoScroll.Content = _autoScrolling ? "⏸ Pause" : "▶ Scroll";
        }

        private void BtnReverseScroll_Click(object sender, RoutedEventArgs e)
        {
            _scrollDirection = -1;
            _autoScrolling = true;
            BtnAutoScroll.Content = "⏸ Pause";
        }

        private void SldScrollSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.ScrollSpeed = (int)Math.Round(e.NewValue);
            if (TxtSpeedVal != null) TxtSpeedVal.Text = _settings.ScrollSpeed.ToString();
        }

        private async void ColorSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.Brightness = SldBrightness.Value;
            _settings.Contrast = SldContrast.Value;
            _settings.InversionIntensity = SldInvert.Value;
            _settings.ColorIntensity = SldColorIntensity.Value;
            UpdateSliderLabels();
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private async void BtnApplyCustomColors_Click(object sender, RoutedEventArgs e)
        {
            _settings.CustomBgHex = TxtCustomBg.Text.Trim();
            _settings.CustomTextHex = TxtCustomText.Text.Trim();
            _settings.ReadingModeIndex = 6;
            _suppressUiEvents = true;
            CmbReadingMode.SelectedIndex = 6;
            _suppressUiEvents = false;
            PersistState();
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private async void BtnResetColors_Click(object sender, RoutedEventArgs e)
        {
            _settings.Brightness = 1.0;
            _settings.Contrast = 1.0;
            _settings.InversionIntensity = 1.0;
            _settings.ColorIntensity = 1.0;
            _settings.ReadingModeIndex = 0;
            SyncSettingsToControls();
            PersistState();
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private async void LayoutSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.ColumnWidth = SldColumnWidth.Value;
            _settings.TextFontSize = SldFontSize.Value;
            UpdateSliderLabels();
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentViewAsync(scrollToActivePage: false);
        }

        private void ChkAutoSave_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.AutoSavePosition = ChkAutoSave.IsChecked == true;
            PersistState();
        }

        private void BtnCopyBkash_Click(object sender, RoutedEventArgs e)
        {
            const string bkashNumber = "01787850840";
            try
            {
                Clipboard.SetText(bkashNumber);
                MessageBox.Show("bKash number copied: " + bkashNumber, "Donate & Support Developer", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch
            {
                MessageBox.Show("bKash Number: " + bkashNumber, "Donate & Support Developer", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnOpenLink_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string url)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                catch
                {
                    MessageBox.Show(url, "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            bool inText = Keyboard.FocusedElement is TextBox;

            if (e.Key == Key.F11) { BtnFullscreen_Click(sender, e); e.Handled = true; return; }
            if (ctrl && shift && e.Key == Key.T && _inReader) { BtnToggleToolbar_Click(sender, e); e.Handled = true; return; }
            if (ctrl && shift && e.Key == Key.F && _inReader) { BtnFocusMode_Click(sender, e); e.Handled = true; return; }
            if (ctrl && e.Key == Key.O) { BtnAddBooks_Click(sender, e); e.Handled = true; return; }
            if (inText || !_inReader) return;

            if (ctrl && e.Key == Key.B) { BtnBookmark_Click(sender, e); e.Handled = true; }
            else if (ctrl && e.Key == Key.G) { BtnGoToPage_Click(sender, e); e.Handled = true; }
            else if (ctrl && e.Key == Key.F) { BtnToggleSearch_Click(sender, e); e.Handled = true; }
            else if (ctrl && e.Key == Key.R) { BtnRotatePage_Click(sender, e); e.Handled = true; }
            else if (ctrl && (e.Key == Key.OemPlus || e.Key == Key.Add)) { BtnZoomIn_Click(sender, e); e.Handled = true; }
            else if (ctrl && (e.Key == Key.OemMinus || e.Key == Key.Subtract)) { BtnZoomOut_Click(sender, e); e.Handled = true; }
            else if (ctrl && e.Key == Key.D0) { _settings.FitMode = "fitWidth"; _settings.Zoom = 1.0; SyncSettingsToControls(); await RenderCurrentViewAsync(); e.Handled = true; }
            else if (ctrl && e.Key == Key.D1) { _settings.FitMode = "manual"; _settings.Zoom = 1.0; SyncSettingsToControls(); await RenderCurrentViewAsync(); e.Handled = true; }
            else if (e.Key == Key.Home && _activeBook != null) { _activeBook.CurrentPage = 1; await RenderCurrentViewAsync(true); e.Handled = true; }
            else if (e.Key == Key.End && _activeBook != null) { _activeBook.CurrentPage = _activeBook.PageCount; await RenderCurrentViewAsync(true); e.Handled = true; }
            else if (e.Key == Key.Right) { BtnNextPage_Click(sender, e); e.Handled = true; }
            else if (e.Key == Key.Left) { BtnPrevPage_Click(sender, e); e.Handled = true; }
            else if (e.Key == Key.Space) { BtnAutoScroll_Click(sender, e); e.Handled = true; }
        }
    }
}
