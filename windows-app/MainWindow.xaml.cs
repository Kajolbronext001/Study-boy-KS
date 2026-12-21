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
using Microsoft.Win32;
using StudyZone.Services;

namespace StudyZone
{
    public partial class MainWindow : Window
    {
        private readonly string[] _startupArgs;
        private readonly PdfRenderService _pdfService = new PdfRenderService();
        private readonly List<BookRecord> _books = new List<BookRecord>();
        private readonly List<string> _watchedFolders = new List<string>();
        private readonly List<BookmarkEntry> _bookmarks = new List<BookmarkEntry>();
        private readonly List<HistoryEntry> _history = new List<HistoryEntry>();
        private readonly List<int> _searchHitPages = new List<int>();
        private int _searchHitIndex = -1;
        private AppSettings _settings = new AppSettings();
        private BookRecord _activeBook;
        private string _libraryMode = "all"; // all | recent | favorites
        private string _utilityMode = "history"; // history | folders
        private bool _toolbarVisible = true;
        private bool _focusMode;
        private bool _autoScrolling;
        private int _scrollDirection = 1;
        private bool _isReady;
        private bool _suppressUiEvents;
        private CancellationTokenSource _renderCts;

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastTickSec;

        public MainWindow() : this(Array.Empty<string>())
        {
        }

        public MainWindow(string[] startupArgs)
        {
            _startupArgs = startupArgs ?? Array.Empty<string>();
            InitializeComponent();
            LoadPersistedState();
            ApplyAccentAndTheme(_settings.Theme, _settings.Accent);
            SyncSettingsToControls();
            RefreshLibrary();
            CompositionTarget.Rendering += OnRenderFrame;
            _isReady = true;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            DwmHelper.ApplyWindowChrome(this, _settings.Theme == "dark" || _settings.Theme == "neon");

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
            _renderCts?.Cancel();
            _pdfService.Dispose();
            PersistState();
        }

        private void LoadPersistedState()
        {
            PersistedAppState state = StorageService.Load();
            if (state.Settings != null) _settings = state.Settings;
            if (state.WatchedFolders != null) _watchedFolders.AddRange(state.WatchedFolders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase));
            if (state.Bookmarks != null) _bookmarks.AddRange(state.Bookmarks);
            if (state.History != null) _history.AddRange(state.History);

            // Always include the single About Study Zone example book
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
                CmbReadingMode.SelectedIndex = Math.Max(0, Math.Min(6, _settings.ReadingModeIndex));
                SldScrollSpeed.Value = Math.Max(1, Math.Min(10, _settings.ScrollSpeed));
                TxtSpeedVal.Text = _settings.ScrollSpeed.ToString();
                SldBrightness.Value = _settings.Brightness;
                SldContrast.Value = _settings.Contrast;
                SldInvert.Value = _settings.InversionIntensity;
                SldColorIntensity.Value = _settings.ColorIntensity;
                TxtCustomBg.Text = _settings.CustomBgHex;
                TxtCustomText.Text = _settings.CustomTextHex;
                SldColumnWidth.Value = _settings.ColumnWidth;
                SldFontSize.Value = _settings.TextFontSize;
                ChkAutoSave.IsChecked = _settings.AutoSavePosition;
                BtnScrollMode.Content = _settings.ScrollMode == "continuous" ? "Continuous" : "Page-Lock";
                BtnLayoutToggle.Content = _settings.PageLayout == "double" ? "2-Page" : "1-Page";
                BtnFitToggle.Content = _settings.FitMode == "fitPage" ? "Fit Page" : "Fit Width";
                TxtZoomPercent.Text = ((int)Math.Round(_settings.Zoom * 100)) + "%";
                UpdateSliderLabels();
            }
            finally
            {
                _suppressUiEvents = false;
            }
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

        private void OnRenderFrame(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastTickSec;
            _lastTickSec = now;
            if (dt <= 0 || dt > 0.08 || !_autoScrolling || ReaderPanel.Visibility != Visibility.Visible) return;

            double speed = 22.0 + (_settings.ScrollSpeed * 22.0);
            double next = ReaderScrollViewer.VerticalOffset + (speed * _scrollDirection * dt);
            if (next < 0)
            {
                next = 0;
                _autoScrolling = false;
                BtnAutoScroll.Content = "▶ Play";
            }
            else if (next > ReaderScrollViewer.ScrollableHeight)
            {
                next = ReaderScrollViewer.ScrollableHeight;
                _autoScrolling = false;
                BtnAutoScroll.Content = "▶ Play";
            }
            ReaderScrollViewer.ScrollToVerticalOffset(next);
        }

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

        private void ApplyAccentAndTheme(string mode, string accent)
        {
            _settings.Theme = mode;
            _settings.Accent = accent;

            Color accentColor = accent switch
            {
                "cyan" => Color.FromRgb(6, 182, 212),
                "violet" => Color.FromRgb(139, 92, 246),
                "emerald" => Color.FromRgb(16, 185, 129),
                "amber" => Color.FromRgb(245, 158, 11),
                "rose" => Color.FromRgb(244, 63, 94),
                _ => Color.FromRgb(0, 103, 192)
            };

            Color accentText = accent == "amber" || (mode == "neon" && accent == "cyan")
                ? Color.FromRgb(12, 18, 28)
                : Colors.White;

            if (mode == "day")
            {
                SetBrush("BgBrush", Color.FromRgb(231, 239, 250));
                SetBrush("BgBrushAlt", Color.FromRgb(243, 247, 253));
                SetBrush("PanelBrush", Color.FromArgb(238, 246, 249, 254));
                SetBrush("CardBrush", Color.FromRgb(255, 255, 255));
                SetBrush("BorderBrushSoft", Color.FromArgb(30, 15, 23, 42));
                SetBrush("TextPrimary", Color.FromRgb(16, 24, 40));
                SetBrush("TextMuted", Color.FromRgb(86, 101, 122));
                SetBrush("StageBrush", Color.FromRgb(216, 225, 238));
                SetBrush("AccentBrush", accentColor);
                SetBrush("AccentSoftBrush", Color.FromArgb(30, accentColor.R, accentColor.G, accentColor.B));
                SetBrush("AccentTextBrush", accentText);
            }
            else if (mode == "color")
            {
                Application.Current.Resources["BgBrush"] = new LinearGradientBrush(Color.FromRgb(219, 234, 254), Color.FromRgb(237, 219, 255), 35);
                SetBrush("BgBrushAlt", Color.FromArgb(190, 255, 255, 255));
                SetBrush("PanelBrush", Color.FromArgb(215, 248, 250, 255));
                SetBrush("CardBrush", Color.FromArgb(228, 255, 255, 255));
                SetBrush("BorderBrushSoft", Color.FromArgb(95, 255, 255, 255));
                SetBrush("TextPrimary", Color.FromRgb(15, 23, 42));
                SetBrush("TextMuted", Color.FromRgb(71, 85, 105));
                Application.Current.Resources["StageBrush"] = new LinearGradientBrush(Color.FromRgb(206, 222, 248), Color.FromRgb(225, 206, 248), 45);
                Color colorAccent = accent == "sapphire" ? Color.FromRgb(124, 58, 237) : accentColor;
                SetBrush("AccentBrush", colorAccent);
                SetBrush("AccentSoftBrush", Color.FromArgb(36, colorAccent.R, colorAccent.G, colorAccent.B));
                SetBrush("AccentTextBrush", Colors.White);
            }
            else if (mode == "neon")
            {
                Application.Current.Resources["BgBrush"] = new LinearGradientBrush(Color.FromRgb(6, 9, 18), Color.FromRgb(19, 10, 38), 45);
                SetBrush("BgBrushAlt", Color.FromRgb(13, 18, 34));
                SetBrush("PanelBrush", Color.FromArgb(240, 11, 16, 30));
                SetBrush("CardBrush", Color.FromRgb(16, 22, 40));
                Color neonAccent = accent == "sapphire" ? Color.FromRgb(34, 211, 238) : accentColor;
                SetBrush("BorderBrushSoft", Color.FromArgb(105, neonAccent.R, neonAccent.G, neonAccent.B));
                SetBrush("TextPrimary", Color.FromRgb(236, 254, 255));
                SetBrush("TextMuted", Color.FromRgb(148, 194, 214));
                SetBrush("StageBrush", Color.FromRgb(5, 7, 14));
                SetBrush("AccentBrush", neonAccent);
                SetBrush("AccentSoftBrush", Color.FromArgb(42, neonAccent.R, neonAccent.G, neonAccent.B));
                SetBrush("AccentTextBrush", Color.FromRgb(6, 16, 26));
            }
            else // dark
            {
                SetBrush("BgBrush", Color.FromRgb(13, 17, 25));
                SetBrush("BgBrushAlt", Color.FromRgb(20, 26, 37));
                SetBrush("PanelBrush", Color.FromRgb(19, 25, 36));
                SetBrush("CardBrush", Color.FromRgb(25, 32, 46));
                SetBrush("BorderBrushSoft", Color.FromArgb(42, 255, 255, 255));
                SetBrush("TextPrimary", Color.FromRgb(241, 245, 249));
                SetBrush("TextMuted", Color.FromRgb(148, 163, 184));
                SetBrush("StageBrush", Color.FromRgb(9, 12, 18));
                Color darkAccent = accent == "sapphire" ? Color.FromRgb(76, 194, 255) : accentColor;
                SetBrush("AccentBrush", darkAccent);
                SetBrush("AccentSoftBrush", Color.FromArgb(38, darkAccent.R, darkAccent.G, darkAccent.B));
                SetBrush("AccentTextBrush", Color.FromRgb(8, 18, 28));
            }

            if (IsLoaded) DwmHelper.ApplyWindowChrome(this, mode == "dark" || mode == "neon");
        }

        private static void SetBrush(string key, Color color)
        {
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }

        private void ShowPanel(string panel)
        {
            LibraryPanel.Visibility = panel == "library" ? Visibility.Visible : Visibility.Collapsed;
            UtilityListPanel.Visibility = panel == "utility" ? Visibility.Visible : Visibility.Collapsed;
            ReaderPanel.Visibility = panel == "reader" ? Visibility.Visible : Visibility.Collapsed;
            SettingsPanel.Visibility = panel == "settings" ? Visibility.Visible : Visibility.Collapsed;
            AboutPanel.Visibility = panel == "about" ? Visibility.Visible : Visibility.Collapsed;

            bool hideSide = panel == "reader" && _focusMode;
            SidebarCol.Width = hideSide ? new GridLength(0) : new GridLength(244);
            SidebarPanel.Visibility = hideSide ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RefreshLibrary()
        {
            string query = TxtLibrarySearch?.Text?.Trim().ToLowerInvariant() ?? string.Empty;
            string formatFilter = (CmbFormatFilter?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All Formats";
            int sortIdx = CmbSortBooks?.SelectedIndex ?? 0;

            IEnumerable<BookRecord> items = _books;
            if (_libraryMode == "favorites") items = items.Where(b => b.IsFavorite);
            if (_libraryMode == "recent") items = items.Where(b => b.LastOpenedAtUtc.HasValue);
            if (formatFilter != "All Formats") items = items.Where(b => string.Equals(b.Format, formatFilter, StringComparison.OrdinalIgnoreCase));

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

        private async Task OpenBookAsync(BookRecord book, int? overridePage = null)
        {
            if (book == null) return;

            _activeBook = book;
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
            PersistState();
            await RenderCurrentSpreadAsync();
        }

        private async Task RenderCurrentSpreadAsync()
        {
            if (_activeBook == null) return;

            _renderCts?.Cancel();
            _renderCts = new CancellationTokenSource();
            CancellationToken token = _renderCts.Token;

            _activeBook.CurrentPage = Math.Max(1, Math.Min(Math.Max(1, _activeBook.PageCount), _activeBook.CurrentPage));
            BtnPageIndicator.Content = _activeBook.CurrentPage + " / " + _activeBook.PageCount;
            TxtReaderTitle.Text = _activeBook.Title;
            TxtZoomPercent.Text = ((int)Math.Round(_settings.Zoom * 100)) + "%";
            TxtReaderStatus.Visibility = Visibility.Collapsed;
            SpreadPanel.Visibility = Visibility.Visible;

            bool twoPage = _settings.PageLayout == "double" && _activeBook.CurrentPage < _activeBook.PageCount;
            ColorEffectSettings colorSettings = BuildColorSettings();

            double slotWidth = twoPage ? Math.Max(340, _settings.ColumnWidth * 0.72) : _settings.ColumnWidth;
            double renderWidth = Math.Max(380, Math.Min(1600, slotWidth * _settings.Zoom));

            await RenderSlotAsync(
                _activeBook, _activeBook.CurrentPage, renderWidth, colorSettings,
                PrimaryPageSurface, PrimaryPageImage, PrimaryTextPanel,
                TxtPageHeader, TxtPageTitle, TxtPageBody, token);

            if (twoPage)
            {
                SecondaryPageSurface.Visibility = Visibility.Visible;
                await RenderSlotAsync(
                    _activeBook, _activeBook.CurrentPage + 1, renderWidth, colorSettings,
                    SecondaryPageSurface, SecondaryPageImage, SecondaryTextPanel,
                    TxtPageHeader2, TxtPageTitle2, TxtPageBody2, token);
            }
            else
            {
                SecondaryPageSurface.Visibility = Visibility.Collapsed;
            }

            ReaderScrollViewer.ScrollToTop();
            if (_settings.AutoSavePosition) PersistState();
        }

        private async Task RenderSlotAsync(
            BookRecord book,
            int pageNum,
            double widthPx,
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
                    BitmapSource bmp = isNativePdf
                        ? await _pdfService.RenderPageAsync(pageNum, (uint)Math.Round(widthPx * 1.45), colorSettings, token)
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
            bodyTarget.FontSize = Math.Max(12, Math.Min(34, _settings.TextFontSize * _settings.Zoom));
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
                default:
                    surface.Background = Brushes.White;
                    header.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                    title.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                    body.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                    break;
            }
        }

        private async Task ImportPathsAsync(IEnumerable<string> rawPaths, bool openFirst)
        {
            List<string> filePaths = new List<string>();
            foreach (string raw in rawPaths)
            {
                if (Directory.Exists(raw))
                {
                    if (!_watchedFolders.Contains(raw, StringComparer.OrdinalIgnoreCase))
                        _watchedFolders.Add(raw);

                    try
                    {
                        foreach (string f in Directory.EnumerateFiles(raw, "*.*", SearchOption.AllDirectories))
                        {
                            if (BookParser.SupportedExtensions.Contains(Path.GetExtension(f)))
                                filePaths.Add(f);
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

        private void TxtLibrarySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isReady) RefreshLibrary();
        }

        private void CmbFormatFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isReady) RefreshLibrary();
        }

        private void CmbSortBooks_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isReady) RefreshLibrary();
        }

        private async void BtnPrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null || _activeBook.CurrentPage <= 1) return;
            int step = _settings.PageLayout == "double" ? 2 : 1;
            _activeBook.CurrentPage = Math.Max(1, _activeBook.CurrentPage - step);
            await RenderCurrentSpreadAsync();
        }

        private async void BtnNextPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null || _activeBook.CurrentPage >= _activeBook.PageCount) return;
            int step = _settings.PageLayout == "double" ? 2 : 1;
            _activeBook.CurrentPage = Math.Min(_activeBook.PageCount, _activeBook.CurrentPage + step);
            await RenderCurrentSpreadAsync();
        }

        private async void BtnGoToPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null) return;
            Window dialog = new Window
            {
                Title = "Go to Page",
                Width = 300,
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
            Button ok = new Button { Content = "Jump", IsDefault = true, Style = (Style)Application.Current.Resources["AccentButton"], Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, Width = 80 };
            ok.Click += (s, args) => { dialog.DialogResult = true; dialog.Close(); };
            stack.Children.Add(ok);
            dialog.Content = stack;
            input.SelectAll();
            input.Focus();

            if (dialog.ShowDialog() == true && int.TryParse(input.Text.Trim(), out int page))
            {
                _activeBook.CurrentPage = Math.Max(1, Math.Min(_activeBook.PageCount, page));
                await RenderCurrentSpreadAsync();
            }
        }

        private async void CmbReadingMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.ReadingModeIndex = CmbReadingMode.SelectedIndex;
            PersistState();
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentSpreadAsync();
        }

        private async void BtnQuickInvert_Click(object sender, RoutedEventArgs e)
        {
            _settings.ReadingModeIndex = _settings.ReadingModeIndex == 3 ? 0 : 3;
            _suppressUiEvents = true;
            CmbReadingMode.SelectedIndex = _settings.ReadingModeIndex;
            _suppressUiEvents = false;
            PersistState();
            await RenderCurrentSpreadAsync();
        }

        private async void BtnLayoutToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.PageLayout = _settings.PageLayout == "double" ? "single" : "double";
            BtnLayoutToggle.Content = _settings.PageLayout == "double" ? "2-Page" : "1-Page";
            PersistState();
            await RenderCurrentSpreadAsync();
        }

        private void BtnScrollMode_Click(object sender, RoutedEventArgs e)
        {
            _settings.ScrollMode = _settings.ScrollMode == "continuous" ? "pageLock" : "continuous";
            BtnScrollMode.Content = _settings.ScrollMode == "continuous" ? "Continuous" : "Page-Lock";
            PersistState();
        }

        private async void BtnFitToggle_Click(object sender, RoutedEventArgs e)
        {
            _settings.FitMode = _settings.FitMode == "fitPage" ? "fitWidth" : "fitPage";
            _settings.Zoom = _settings.FitMode == "fitPage" ? 0.92 : 1.0;
            BtnFitToggle.Content = _settings.FitMode == "fitPage" ? "Fit Page" : "Fit Width";
            PersistState();
            await RenderCurrentSpreadAsync();
        }

        private async void BtnZoomIn_Click(object sender, RoutedEventArgs e)
        {
            _settings.Zoom = Math.Min(2.4, Math.Round(_settings.Zoom + 0.12, 2));
            PersistState();
            await RenderCurrentSpreadAsync();
        }

        private async void BtnZoomOut_Click(object sender, RoutedEventArgs e)
        {
            _settings.Zoom = Math.Max(0.55, Math.Round(_settings.Zoom - 0.12, 2));
            PersistState();
            await RenderCurrentSpreadAsync();
        }

        private async void ReaderScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                _settings.Zoom = e.Delta > 0
                    ? Math.Min(2.4, Math.Round(_settings.Zoom + 0.1, 2))
                    : Math.Max(0.55, Math.Round(_settings.Zoom - 0.1, 2));
                await RenderCurrentSpreadAsync();
                return;
            }

            if (_settings.ScrollMode == "pageLock" && _activeBook != null)
            {
                bool atBottom = ReaderScrollViewer.VerticalOffset >= ReaderScrollViewer.ScrollableHeight - 2;
                bool atTop = ReaderScrollViewer.VerticalOffset <= 2;
                if (e.Delta < -60 && atBottom && _activeBook.CurrentPage < _activeBook.PageCount)
                {
                    e.Handled = true;
                    _activeBook.CurrentPage++;
                    await RenderCurrentSpreadAsync();
                }
                else if (e.Delta > 60 && atTop && _activeBook.CurrentPage > 1)
                {
                    e.Handled = true;
                    _activeBook.CurrentPage--;
                    await RenderCurrentSpreadAsync();
                }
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
            await RenderCurrentSpreadAsync();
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

        private void BtnFocusMode_Click(object sender, RoutedEventArgs e)
        {
            _focusMode = !_focusMode;
            _toolbarVisible = !_focusMode;
            ApplyChromeVisibility();
        }

        private void BtnToggleToolbar_Click(object sender, RoutedEventArgs e)
        {
            _toolbarVisible = !_toolbarVisible;
            ApplyChromeVisibility();
        }

        private void BtnRestoreControls_Click(object sender, RoutedEventArgs e)
        {
            _focusMode = false;
            _toolbarVisible = true;
            ApplyChromeVisibility();
        }

        private void ApplyChromeVisibility()
        {
            ReaderToolbar.Visibility = _toolbarVisible ? Visibility.Visible : Visibility.Collapsed;
            FloatingScrollBar.Visibility = _toolbarVisible ? Visibility.Visible : Visibility.Collapsed;
            BtnRestoreToolbar.Visibility = _toolbarVisible ? Visibility.Collapsed : Visibility.Visible;
            SidebarCol.Width = _focusMode ? new GridLength(0) : new GridLength(244);
            SidebarPanel.Visibility = _focusMode ? Visibility.Collapsed : Visibility.Visible;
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
            BtnAutoScroll.Content = _autoScrolling ? "⏸ Pause" : "▶ Play";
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
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentSpreadAsync();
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
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentSpreadAsync();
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
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentSpreadAsync();
        }

        private async void LayoutSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.ColumnWidth = SldColumnWidth.Value;
            _settings.TextFontSize = SldFontSize.Value;
            UpdateSliderLabels();
            if (ReaderPanel.Visibility == Visibility.Visible) await RenderCurrentSpreadAsync();
        }

        private void ChkAutoSave_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isReady || _suppressUiEvents) return;
            _settings.AutoSavePosition = ChkAutoSave.IsChecked == true;
            PersistState();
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

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            bool inText = Keyboard.FocusedElement is TextBox;

            if (e.Key == Key.F11) { BtnFullscreen_Click(sender, e); e.Handled = true; return; }
            if (ctrl && shift && e.Key == Key.T) { BtnToggleToolbar_Click(sender, e); e.Handled = true; return; }
            if (ctrl && shift && e.Key == Key.F && ReaderPanel.Visibility == Visibility.Visible) { BtnFocusMode_Click(sender, e); e.Handled = true; return; }
            if (inText) return;

            if (ctrl && e.Key == Key.B && ReaderPanel.Visibility == Visibility.Visible) { BtnBookmark_Click(sender, e); e.Handled = true; }
            else if (ctrl && e.Key == Key.G && ReaderPanel.Visibility == Visibility.Visible) { BtnGoToPage_Click(sender, e); e.Handled = true; }
            else if (ctrl && e.Key == Key.F && ReaderPanel.Visibility == Visibility.Visible) { BtnToggleSearch_Click(sender, e); e.Handled = true; }
            else if (e.Key == Key.Right && ReaderPanel.Visibility == Visibility.Visible) { BtnNextPage_Click(sender, e); e.Handled = true; }
            else if (e.Key == Key.Left && ReaderPanel.Visibility == Visibility.Visible) { BtnPrevPage_Click(sender, e); e.Handled = true; }
            else if (e.Key == Key.Space && ReaderPanel.Visibility == Visibility.Visible) { BtnAutoScroll_Click(sender, e); e.Handled = true; }
        }
    }
}
