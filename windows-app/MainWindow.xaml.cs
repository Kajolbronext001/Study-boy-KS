using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using StudyZone.Services;

namespace StudyZone
{
    public partial class MainWindow : Window
    {
        private readonly List<BookRecord> _books = new List<BookRecord>();
        private readonly List<string> _bookmarks = new List<string>();
        private BookRecord _activeBook;
        private bool _toolbarVisible = true;
        private bool _autoScrolling;
        private int _scrollDirection = 1;
        private double _fontSize = 17.0;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastTickSec;

        public MainWindow()
        {
            InitializeComponent();

            BookRecord aboutExample = BookParser.CreateAboutExample();
            _books.Add(aboutExample);
            _activeBook = aboutExample;
            RefreshLibrary();
            ApplyTheme("day");

            CompositionTarget.Rendering += OnRenderFrame;
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastTickSec;
            _lastTickSec = now;
            if (dt <= 0 || dt > 0.08 || !_autoScrolling) return;

            double speed = 18.0 + (SldScrollSpeed.Value * 18.0);
            double next = ReaderScrollViewer.VerticalOffset + (speed * _scrollDirection * dt);
            if (next < 0) next = 0;
            if (next > ReaderScrollViewer.ScrollableHeight) next = ReaderScrollViewer.ScrollableHeight;
            ReaderScrollViewer.ScrollToVerticalOffset(next);
        }

        private void RefreshLibrary()
        {
            BooksList.ItemsSource = null;
            BooksList.ItemsSource = _books;
            TxtLibraryCount.Text = _books.Count == 1
                ? "1 book · Offline local shelf"
                : _books.Count + " books · Offline local shelf";
        }

        private void ShowPanel(string panel)
        {
            LibraryPanel.Visibility = panel == "library" ? Visibility.Visible : Visibility.Collapsed;
            ReaderPanel.Visibility = panel == "reader" ? Visibility.Visible : Visibility.Collapsed;
            SettingsPanel.Visibility = panel == "settings" ? Visibility.Visible : Visibility.Collapsed;
            AboutPanel.Visibility = panel == "about" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OpenBook(BookRecord book)
        {
            if (book == null) return;
            _activeBook = book;
            RenderCurrentPage();
            ShowPanel("reader");
        }

        private void RenderCurrentPage()
        {
            if (_activeBook == null || _activeBook.Pages.Count == 0) return;
            int idx = _activeBook.CurrentPage - 1;
            if (idx < 0) idx = 0;
            if (idx >= _activeBook.Pages.Count) idx = _activeBook.Pages.Count - 1;
            _activeBook.CurrentPage = idx + 1;

            BookPage page = _activeBook.Pages[idx];
            TxtReaderTitle.Text = _activeBook.Title;
            TxtPageIndicator.Text = _activeBook.CurrentPage + " / " + _activeBook.Pages.Count;
            TxtPageHeader.Text = page.Header ?? string.Empty;
            TxtPageTitle.Text = page.Title ?? string.Empty;
            TxtPageTitle.Visibility = string.IsNullOrWhiteSpace(page.Title) ? Visibility.Collapsed : Visibility.Visible;
            TxtPageBody.Text = page.Body ?? string.Empty;
            TxtPageBody.FontSize = _fontSize;
            ReaderScrollViewer.ScrollToTop();
            RefreshLibrary();
        }

        private void ApplyReadingMode(int index)
        {
            if (PageSurface == null) return;
            switch (index)
            {
                case 1: // Pure Dark
                    PageSurface.Background = Brushes.Black;
                    TxtPageHeader.Foreground = new SolidColorBrush(Color.FromRgb(160, 174, 192));
                    TxtPageTitle.Foreground = Brushes.White;
                    TxtPageBody.Foreground = new SolidColorBrush(Color.FromRgb(242, 245, 248));
                    break;
                case 2: // Eye Protection
                    PageSurface.Background = new SolidColorBrush(Color.FromRgb(239, 230, 207));
                    TxtPageHeader.Foreground = new SolidColorBrush(Color.FromRgb(107, 94, 72));
                    TxtPageTitle.Foreground = new SolidColorBrush(Color.FromRgb(42, 34, 24));
                    TxtPageBody.Foreground = new SolidColorBrush(Color.FromRgb(56, 46, 32));
                    break;
                case 3: // Full Color Inversion
                    PageSurface.Background = new SolidColorBrush(Color.FromRgb(12, 16, 26));
                    TxtPageHeader.Foreground = new SolidColorBrush(Color.FromRgb(120, 165, 220));
                    TxtPageTitle.Foreground = new SolidColorBrush(Color.FromRgb(220, 238, 255));
                    TxtPageBody.Foreground = new SolidColorBrush(Color.FromRgb(212, 228, 248));
                    break;
                case 4: // Sepia
                    PageSurface.Background = new SolidColorBrush(Color.FromRgb(242, 228, 199));
                    TxtPageHeader.Foreground = new SolidColorBrush(Color.FromRgb(115, 92, 62));
                    TxtPageTitle.Foreground = new SolidColorBrush(Color.FromRgb(58, 42, 24));
                    TxtPageBody.Foreground = new SolidColorBrush(Color.FromRgb(68, 50, 28));
                    break;
                case 5: // Grayscale
                    PageSurface.Background = new SolidColorBrush(Color.FromRgb(240, 240, 240));
                    TxtPageHeader.Foreground = new SolidColorBrush(Color.FromRgb(95, 95, 95));
                    TxtPageTitle.Foreground = new SolidColorBrush(Color.FromRgb(25, 25, 25));
                    TxtPageBody.Foreground = new SolidColorBrush(Color.FromRgb(40, 40, 40));
                    break;
                default: // Original
                    PageSurface.Background = Brushes.White;
                    TxtPageHeader.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                    TxtPageTitle.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                    TxtPageBody.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                    break;
            }
        }

        private void ApplyTheme(string mode)
        {
            if (mode == "dark")
            {
                Application.Current.Resources["BgBrush"] = new SolidColorBrush(Color.FromRgb(13, 17, 24));
                Application.Current.Resources["PanelBrush"] = new SolidColorBrush(Color.FromRgb(22, 28, 39));
                Application.Current.Resources["CardBrush"] = new SolidColorBrush(Color.FromRgb(26, 33, 46));
                Application.Current.Resources["BorderBrushSoft"] = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
                Application.Current.Resources["TextPrimary"] = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                Application.Current.Resources["TextMuted"] = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                Application.Current.Resources["AccentBrush"] = new SolidColorBrush(Color.FromRgb(76, 194, 255));
                Application.Current.Resources["AccentTextBrush"] = new SolidColorBrush(Color.FromRgb(10, 16, 26));
            }
            else if (mode == "color")
            {
                Application.Current.Resources["BgBrush"] = new LinearGradientBrush(Color.FromRgb(219, 234, 254), Color.FromRgb(233, 213, 255), 35);
                Application.Current.Resources["PanelBrush"] = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255));
                Application.Current.Resources["CardBrush"] = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
                Application.Current.Resources["BorderBrushSoft"] = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
                Application.Current.Resources["TextPrimary"] = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                Application.Current.Resources["TextMuted"] = new SolidColorBrush(Color.FromRgb(71, 85, 105));
                Application.Current.Resources["AccentBrush"] = new SolidColorBrush(Color.FromRgb(124, 58, 237));
                Application.Current.Resources["AccentTextBrush"] = Brushes.White;
            }
            else if (mode == "neon")
            {
                Application.Current.Resources["BgBrush"] = new LinearGradientBrush(Color.FromRgb(7, 10, 18), Color.FromRgb(18, 12, 34), 45);
                Application.Current.Resources["PanelBrush"] = new SolidColorBrush(Color.FromRgb(12, 17, 30));
                Application.Current.Resources["CardBrush"] = new SolidColorBrush(Color.FromRgb(15, 22, 38));
                Application.Current.Resources["BorderBrushSoft"] = new SolidColorBrush(Color.FromArgb(120, 34, 211, 238));
                Application.Current.Resources["TextPrimary"] = new SolidColorBrush(Color.FromRgb(236, 254, 255));
                Application.Current.Resources["TextMuted"] = new SolidColorBrush(Color.FromRgb(148, 197, 214));
                Application.Current.Resources["AccentBrush"] = new SolidColorBrush(Color.FromRgb(34, 211, 238));
                Application.Current.Resources["AccentTextBrush"] = new SolidColorBrush(Color.FromRgb(6, 24, 31));
            }
            else // Day
            {
                Application.Current.Resources["BgBrush"] = new SolidColorBrush(Color.FromRgb(234, 240, 248));
                Application.Current.Resources["PanelBrush"] = new SolidColorBrush(Color.FromRgb(246, 249, 253));
                Application.Current.Resources["CardBrush"] = Brushes.White;
                Application.Current.Resources["BorderBrushSoft"] = new SolidColorBrush(Color.FromArgb(30, 15, 23, 42));
                Application.Current.Resources["TextPrimary"] = new SolidColorBrush(Color.FromRgb(20, 25, 35));
                Application.Current.Resources["TextMuted"] = new SolidColorBrush(Color.FromRgb(91, 103, 123));
                Application.Current.Resources["AccentBrush"] = new SolidColorBrush(Color.FromRgb(0, 103, 192));
                Application.Current.Resources["AccentTextBrush"] = Brushes.White;
            }
        }

        private void BtnShowLibrary_Click(object sender, RoutedEventArgs e) => ShowPanel("library");
        private void BtnShowReader_Click(object sender, RoutedEventArgs e) => ShowPanel("reader");
        private void BtnShowSettings_Click(object sender, RoutedEventArgs e) => ShowPanel("settings");
        private void BtnShowAbout_Click(object sender, RoutedEventArgs e) => ShowPanel("about");

        private void BtnThemeDay_Click(object sender, RoutedEventArgs e) => ApplyTheme("day");
        private void BtnThemeDark_Click(object sender, RoutedEventArgs e) => ApplyTheme("dark");
        private void BtnThemeColor_Click(object sender, RoutedEventArgs e) => ApplyTheme("color");
        private void BtnThemeNeon_Click(object sender, RoutedEventArgs e) => ApplyTheme("neon");

        private void BtnAddBooks_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Multiselect = true,
                Filter = "Supported Books|*.pdf;*.epub;*.txt;*.md;*.rtf;*.html;*.htm;*.fb2|All Files|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            ImportFiles(dlg.FileNames);
        }

        private void BtnScanFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "Select any book inside the folder to scan",
                Filter = "All Files|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            string folder = Path.GetDirectoryName(dlg.FileName);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            string[] allowed = { ".pdf", ".epub", ".txt", ".md", ".rtf", ".html", ".htm", ".fb2" };
            string[] files = Directory.GetFiles(folder)
                .Where(f => allowed.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToArray();
            ImportFiles(files);
        }

        private void ImportFiles(IEnumerable<string> paths)
        {
            int added = 0;
            foreach (string path in paths)
            {
                BookRecord rec = BookParser.LoadFromFile(path, out string err);
                if (rec != null)
                {
                    _books.Insert(0, rec);
                    added++;
                }
                else if (!string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            if (added > 0)
            {
                RefreshLibrary();
                OpenBook(_books[0]);
            }
        }

        private void BtnOpenBookFromItem_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            string id = btn != null ? btn.Tag as string : null;
            BookRecord match = _books.FirstOrDefault(b => b.Id == id);
            if (match != null) OpenBook(match);
        }

        private void BooksList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            BookRecord match = BooksList.SelectedItem as BookRecord;
            if (match != null) OpenBook(match);
        }

        private void BtnPrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null || _activeBook.CurrentPage <= 1) return;
            _activeBook.CurrentPage--;
            RenderCurrentPage();
        }

        private void BtnNextPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null || _activeBook.CurrentPage >= _activeBook.Pages.Count) return;
            _activeBook.CurrentPage++;
            RenderCurrentPage();
        }

        private void BtnGoToPage_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null) return;
            _activeBook.CurrentPage = _activeBook.CurrentPage < _activeBook.Pages.Count ? _activeBook.CurrentPage + 1 : 1;
            RenderCurrentPage();
        }

        private void CmbReadingMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbReadingMode != null) ApplyReadingMode(CmbReadingMode.SelectedIndex);
        }

        private void BtnBookmark_Click(object sender, RoutedEventArgs e)
        {
            if (_activeBook == null) return;
            string entry = _activeBook.Title + " — Page " + _activeBook.CurrentPage;
            if (!_bookmarks.Contains(entry))
            {
                _bookmarks.Insert(0, entry);
                BookmarksList.ItemsSource = null;
                BookmarksList.ItemsSource = _bookmarks;
                MessageBox.Show("Bookmarked: " + entry, "Study Zone", MessageBoxButton.OK, MessageBoxImage.Information);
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

        private void BtnToggleToolbar_Click(object sender, RoutedEventArgs e)
        {
            _toolbarVisible = !_toolbarVisible;
            ReaderToolbar.Visibility = _toolbarVisible ? Visibility.Visible : Visibility.Collapsed;
            BtnRestoreToolbar.Visibility = _toolbarVisible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void BtnAutoScroll_Click(object sender, RoutedEventArgs e)
        {
            _autoScrolling = !_autoScrolling;
            _scrollDirection = 1;
            BtnAutoScroll.Content = _autoScrolling ? "Pause Scroll" : "Start Auto-Scroll";
        }

        private void BtnReverseScroll_Click(object sender, RoutedEventArgs e)
        {
            _scrollDirection = -1;
            _autoScrolling = true;
            BtnAutoScroll.Content = "Pause Scroll";
        }

        private void SldScrollSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtSpeedVal != null) TxtSpeedVal.Text = ((int)Math.Round(e.NewValue)).ToString();
        }

        private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
        {
            _fontSize = Math.Min(30.0, _fontSize + 2.0);
            TxtPageBody.FontSize = _fontSize;
        }

        private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
        {
            _fontSize = Math.Max(12.0, _fontSize - 2.0);
            TxtPageBody.FontSize = _fontSize;
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F11)
            {
                BtnFullscreen_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.T && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                BtnToggleToolbar_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.B && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                BtnBookmark_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.Right && ReaderPanel.Visibility == Visibility.Visible)
            {
                BtnNextPage_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.Left && ReaderPanel.Visibility == Visibility.Visible)
            {
                BtnPrevPage_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.Space && ReaderPanel.Visibility == Visibility.Visible && !(Keyboard.FocusedElement is TextBox))
            {
                BtnAutoScroll_Click(sender, e);
                e.Handled = true;
            }
        }
    }
}
