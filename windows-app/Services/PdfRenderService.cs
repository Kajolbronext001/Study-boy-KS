using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace StudyZone.Services
{
    /// <summary>
    /// High-resolution native Windows 10/11 WinRT PDF rendering engine.
    /// Renders sharp, DPI-aware pages up to 4096px wide with rotation,
    /// full-page ColorEffectsProcessor shaders, aspect-ratio metadata for
    /// true Continuous Scroll, and embedded PDF Outline extraction.
    /// </summary>
    public sealed class PdfRenderService : IDisposable
    {
        private readonly object _gate = new object();
        private string _currentPath;
        private PdfDocument _document;
        private readonly Dictionary<int, double> _pageAspects = new Dictionary<int, double>();
        private readonly Dictionary<string, BitmapSource> _cache = new Dictionary<string, BitmapSource>();
        private readonly LinkedList<string> _lru = new LinkedList<string>();
        private const int MaxCacheItems = 32;

        public uint PageCount => _document != null ? _document.PageCount : 0;
        public bool IsLoaded => _document != null;
        public string CurrentPath => _currentPath;
        public List<PdfOutlineItem> Outlines { get; private set; } = new List<PdfOutlineItem>();

        public async Task<(bool Success, uint PageCount, bool IsPasswordProtected, string Error)> OpenAsync(
            string filePath,
            string password = null)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return (false, 0, false, "PDF file was not found on disk.");
            }

            try
            {
                StorageFile storageFile = await StorageFile.GetFileFromPathAsync(filePath);
                PdfDocument doc = string.IsNullOrEmpty(password)
                    ? await PdfDocument.LoadFromFileAsync(storageFile)
                    : await PdfDocument.LoadFromFileAsync(storageFile, password);

                // Extract PDF /Outlines (table of contents / bookmarks) on a background thread
                List<PdfOutlineItem> outlines = await Task.Run(() => PdfOutlineParser.ExtractOutlines(filePath));

                lock (_gate)
                {
                    _cache.Clear();
                    _lru.Clear();
                    _pageAspects.Clear();
                    _document = doc;
                    _currentPath = filePath;
                    Outlines = outlines;
                }

                // Pre-sample first page aspect ratio for accurate continuous scrollbar sizing
                double defaultAspect = 1.414;
                if (doc.PageCount > 0)
                {
                    using (PdfPage p0 = doc.GetPage(0))
                    {
                        if (p0.Size.Width > 0)
                        {
                            defaultAspect = p0.Size.Height / p0.Size.Width;
                        }
                    }
                    lock (_gate)
                    {
                        _pageAspects[1] = defaultAspect;
                    }
                }

                return (true, doc.PageCount, false, null);
            }
            catch (Exception ex)
            {
                string msg = ex.Message ?? string.Empty;
                uint hr = unchecked((uint)ex.HResult);
                bool needsPassword =
                    hr == 0x8007052E ||
                    hr == 0x80070005 ||
                    msg.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("incorrect", StringComparison.OrdinalIgnoreCase) >= 0;

                return (false, 0, needsPassword, needsPassword
                    ? "This PDF is password-protected or DRM-encrypted."
                    : "Unable to open PDF: " + msg);
            }
        }

        public double GetPageAspectRatio(int pageNumberOneBased, int rotationDegrees = 0)
        {
            double aspect = 1.414;
            lock (_gate)
            {
                if (_pageAspects.TryGetValue(pageNumberOneBased, out double cached))
                {
                    aspect = cached;
                }
                else if (_document != null && pageNumberOneBased >= 1 && (uint)pageNumberOneBased <= _document.PageCount)
                {
                    try
                    {
                        using (PdfPage page = _document.GetPage((uint)(pageNumberOneBased - 1)))
                        {
                            if (page.Size.Width > 0)
                            {
                                aspect = page.Size.Height / page.Size.Width;
                                _pageAspects[pageNumberOneBased] = aspect;
                            }
                        }
                    }
                    catch
                    {
                        // Keep fallback aspect
                    }
                }
                else if (_pageAspects.TryGetValue(1, out double firstAspect))
                {
                    aspect = firstAspect;
                }
            }

            int norm = ((rotationDegrees % 360) + 360) % 360;
            if ((norm == 90 || norm == 270) && aspect > 0.1)
            {
                return 1.0 / aspect;
            }
            return aspect;
        }

        public async Task<BitmapSource> RenderPageAsync(
            int pageNumberOneBased,
            uint targetWidthPx,
            ColorEffectSettings colorSettings,
            int rotationDegrees = 0,
            CancellationToken token = default)
        {
            PdfDocument doc;
            lock (_gate)
            {
                doc = _document;
            }
            if (doc == null || pageNumberOneBased < 1 || (uint)pageNumberOneBased > doc.PageCount)
            {
                return null;
            }

            // Bucket width to nearest 64px for smart cache reuse while staying ultra-sharp (up to 4096px)
            uint bucketWidth = Math.Max(480u, Math.Min(4096u, ((targetWidthPx + 63u) / 64u) * 64u));
            int normRot = ((rotationDegrees % 360) + 360) % 360;
            string rawKey = _currentPath + "#" + pageNumberOneBased + "@" + bucketWidth + "r" + normRot;

            BitmapSource rawBitmap = GetCached(rawKey);

            if (rawBitmap == null)
            {
                token.ThrowIfCancellationRequested();
                uint pageIndex = (uint)(pageNumberOneBased - 1);

                using (PdfPage page = doc.GetPage(pageIndex))
                {
                    double rawAspect = page.Size.Width > 0 ? (page.Size.Height / page.Size.Width) : 1.414;
                    lock (_gate)
                    {
                        _pageAspects[pageNumberOneBased] = rawAspect;
                    }

                    uint renderW = bucketWidth;
                    uint renderH = Math.Max(200u, Math.Min(5600u, (uint)Math.Round(renderW * rawAspect)));

                    // If rotated 90/270, swap destination aspect dimensions so text stays razor sharp
                    if (normRot == 90 || normRot == 270)
                    {
                        renderH = bucketWidth;
                        renderW = Math.Max(200u, Math.Min(5600u, (uint)Math.Round(renderH / Math.Max(0.1, rawAspect))));
                    }

                    PdfPageRenderOptions options = new PdfPageRenderOptions
                    {
                        DestinationWidth = renderW,
                        DestinationHeight = renderH,
                        BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
                        IsIgnoringHighContrast = true
                    };

                    using (InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream())
                    {
                        await page.RenderToStreamAsync(stream, options);
                        token.ThrowIfCancellationRequested();

                        ulong size = stream.Size;
                        byte[] bytes = new byte[size];
                        using (DataReader reader = new DataReader(stream.GetInputStreamAt(0)))
                        {
                            await reader.LoadAsync((uint)size);
                            reader.ReadBytes(bytes);
                        }

                        BitmapImage img = new BitmapImage();
                        using (MemoryStream ms = new MemoryStream(bytes))
                        {
                            img.BeginInit();
                            img.CacheOption = BitmapCacheOption.OnLoad;
                            img.StreamSource = ms;
                            img.EndInit();
                        }
                        img.Freeze();

                        if (normRot != 0)
                        {
                            TransformedBitmap tb = new TransformedBitmap(img, new RotateTransform(normRot));
                            tb.Freeze();
                            rawBitmap = tb;
                        }
                        else
                        {
                            rawBitmap = img;
                        }
                    }
                }

                PutCached(rawKey, rawBitmap);
            }

            token.ThrowIfCancellationRequested();
            if (colorSettings == null) return rawBitmap;

            BitmapSource processed = await Task.Run(() => ColorEffectsProcessor.Apply(rawBitmap, colorSettings), token);
            return processed;
        }

        private BitmapSource GetCached(string key)
        {
            lock (_gate)
            {
                if (_cache.TryGetValue(key, out BitmapSource bmp))
                {
                    _lru.Remove(key);
                    _lru.AddFirst(key);
                    return bmp;
                }
                return null;
            }
        }

        private void PutCached(string key, BitmapSource bmp)
        {
            lock (_gate)
            {
                if (_cache.ContainsKey(key))
                {
                    _lru.Remove(key);
                }
                _cache[key] = bmp;
                _lru.AddFirst(key);

                while (_lru.Count > MaxCacheItems)
                {
                    string oldest = _lru.Last.Value;
                    _lru.RemoveLast();
                    _cache.Remove(oldest);
                }
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _cache.Clear();
                _lru.Clear();
                _pageAspects.Clear();
                Outlines = new List<PdfOutlineItem>();
                _document = null;
                _currentPath = null;
            }
        }
    }
}
