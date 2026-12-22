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
    /// Ultra-fast, high-resolution native Windows 10/11 WinRT PDF rendering engine.
    /// Features two-tier frozen BitmapSource LRU caching (raw + color-processed),
    /// zero-copy fast path for Original Color mode, thread-safe WinRT access, and
    /// automatic smart background preloading of ±5 pages around the active page.
    /// </summary>
    public sealed class PdfRenderService : IDisposable
    {
        private readonly object _gate = new object();
        private readonly SemaphoreSlim _pdfRenderLock = new SemaphoreSlim(1, 1);

        private string _currentPath;
        private PdfDocument _document;
        private readonly Dictionary<int, double> _pageAspects = new Dictionary<int, double>();

        // Tier 1: Raw decoded/rotated bitmaps (instant reuse across color mode changes)
        private readonly Dictionary<string, BitmapSource> _rawCache = new Dictionary<string, BitmapSource>();
        private readonly LinkedList<string> _rawLru = new LinkedList<string>();

        // Tier 2: Final color-processed bitmaps (0ms display when navigating back/forth or preloaded)
        private readonly Dictionary<string, BitmapSource> _processedCache = new Dictionary<string, BitmapSource>();
        private readonly LinkedList<string> _processedLru = new LinkedList<string>();

        private CancellationTokenSource _preloadCts;
        private int _preloadGeneration;

        private const int MaxRawCacheItemsStandard = 36;
        private const int MaxRawCacheItemsHighRes = 18;
        private const int MaxProcessedCacheItemsStandard = 28;
        private const int MaxProcessedCacheItemsHighRes = 14;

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
                CancelPreload();

                StorageFile storageFile = await StorageFile.GetFileFromPathAsync(filePath);
                PdfDocument doc = string.IsNullOrEmpty(password)
                    ? await PdfDocument.LoadFromFileAsync(storageFile)
                    : await PdfDocument.LoadFromFileAsync(storageFile, password);

                // Extract PDF /Outlines (table of contents / bookmarks) on a background thread
                List<PdfOutlineItem> outlines = await Task.Run(() => PdfOutlineParser.ExtractOutlines(filePath));

                lock (_gate)
                {
                    _rawCache.Clear();
                    _rawLru.Clear();
                    _processedCache.Clear();
                    _processedLru.Clear();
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

            int norm = NormalizeRotation(rotationDegrees);
            if ((norm == 90 || norm == 270) && aspect > 0.1)
            {
                return 1.0 / aspect;
            }
            return aspect;
        }

        public BitmapSource TryGetCachedPage(
            int pageNumberOneBased,
            uint targetWidthPx,
            ColorEffectSettings colorSettings,
            int rotationDegrees = 0)
        {
            string path;
            lock (_gate)
            {
                if (_document == null || pageNumberOneBased < 1 || (uint)pageNumberOneBased > _document.PageCount)
                {
                    return null;
                }
                path = _currentPath;
            }

            uint bucketWidth = BucketWidth(targetWidthPx);
            int normRot = NormalizeRotation(rotationDegrees);
            string rawKey = BuildRawKey(path, pageNumberOneBased, bucketWidth, normRot);
            bool neutral = IsNeutralColor(colorSettings);

            if (neutral)
            {
                return GetFromLru(_rawCache, _rawLru, rawKey);
            }

            string procKey = rawKey + "|" + BuildColorSignature(colorSettings);
            return GetFromLru(_processedCache, _processedLru, procKey);
        }

        public async Task<BitmapSource> RenderPageAsync(
            int pageNumberOneBased,
            uint targetWidthPx,
            ColorEffectSettings colorSettings,
            int rotationDegrees = 0,
            CancellationToken token = default)
        {
            return await RenderPageInternalAsync(
                pageNumberOneBased,
                targetWidthPx,
                colorSettings,
                rotationDegrees,
                isPreload: false,
                token: token);
        }

        /// <summary>
        /// Automatically preloads pages around <paramref name="centerPage"/> (default ±5 pages)
        /// in nearest-first order (+1, -1, +2, -2, ..., +5, -5) on a background thread so page
        /// turns and scrolling are instantaneous with minimal delay.
        /// </summary>
        public void SchedulePreloadWindow(
            int centerPage,
            uint targetWidthPx,
            ColorEffectSettings colorSettings,
            int rotationDegrees = 0,
            int radius = 5)
        {
            PdfDocument doc;
            string path;
            lock (_gate)
            {
                doc = _document;
                path = _currentPath;
            }

            if (doc == null || doc.PageCount == 0 || radius <= 0) return;

            CancellationTokenSource cts;
            int myGen;
            lock (_gate)
            {
                _preloadCts?.Cancel();
                _preloadCts?.Dispose();
                _preloadCts = new CancellationTokenSource();
                cts = _preloadCts;
                myGen = ++_preloadGeneration;
            }

            CancellationToken token = cts.Token;
            uint bucketWidth = BucketWidth(targetWidthPx);
            int normRot = NormalizeRotation(rotationDegrees);
            ColorEffectSettings settingsCopy = CloneSettings(colorSettings);
            int totalPages = (int)doc.PageCount;

            // Build nearest-first preload queue: +1, -1, +2, -2, ... +radius, -radius
            List<int> targets = new List<int>(radius * 2);
            for (int d = 1; d <= radius; d++)
            {
                int nextP = centerPage + d;
                if (nextP >= 1 && nextP <= totalPages) targets.Add(nextP);

                int prevP = centerPage - d;
                if (prevP >= 1 && prevP <= totalPages) targets.Add(prevP);
            }

            if (targets.Count == 0) return;

            _ = Task.Run(async () =>
            {
                // Tiny yield so the foreground active page always claims the WinRT lock first
                try
                {
                    await Task.Delay(24, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                foreach (int pageNum in targets)
                {
                    if (token.IsCancellationRequested) return;
                    lock (_gate)
                    {
                        if (myGen != _preloadGeneration || !ReferenceEquals(_document, doc) || _currentPath != path)
                        {
                            return;
                        }
                    }

                    // Skip immediately if already fully warm in the target cache
                    if (TryGetCachedPage(pageNum, bucketWidth, settingsCopy, normRot) != null)
                    {
                        continue;
                    }

                    try
                    {
                        await RenderPageInternalAsync(
                            pageNum,
                            bucketWidth,
                            settingsCopy,
                            normRot,
                            isPreload: true,
                            token: token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch
                    {
                        // Non-fatal: individual preload miss will retry cleanly on demand
                    }
                }
            }, token);
        }

        public void CancelPreload()
        {
            lock (_gate)
            {
                _preloadGeneration++;
                try
                {
                    _preloadCts?.Cancel();
                    _preloadCts?.Dispose();
                }
                catch
                {
                    // Safe cleanup
                }
                _preloadCts = null;
            }
        }

        private async Task<BitmapSource> RenderPageInternalAsync(
            int pageNumberOneBased,
            uint targetWidthPx,
            ColorEffectSettings colorSettings,
            int rotationDegrees,
            bool isPreload,
            CancellationToken token)
        {
            PdfDocument doc;
            string path;
            lock (_gate)
            {
                doc = _document;
                path = _currentPath;
            }
            if (doc == null || pageNumberOneBased < 1 || (uint)pageNumberOneBased > doc.PageCount)
            {
                return null;
            }

            uint bucketWidth = BucketWidth(targetWidthPx);
            int normRot = NormalizeRotation(rotationDegrees);
            string rawKey = BuildRawKey(path, pageNumberOneBased, bucketWidth, normRot);
            bool neutral = IsNeutralColor(colorSettings);
            string procKey = neutral ? rawKey : (rawKey + "|" + BuildColorSignature(colorSettings));

            // Fast Path 1: Instant hit in processed cache (0ms!)
            if (!neutral)
            {
                BitmapSource cachedProcessed = GetFromLru(_processedCache, _processedLru, procKey);
                if (cachedProcessed != null)
                {
                    return cachedProcessed;
                }
            }

            // Fast Path 2: Hit in raw cache
            BitmapSource rawBitmap = GetFromLru(_rawCache, _rawLru, rawKey);

            if (rawBitmap == null)
            {
                token.ThrowIfCancellationRequested();

                await _pdfRenderLock.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    // Double-check cache after acquiring WinRT lock
                    rawBitmap = GetFromLru(_rawCache, _rawLru, rawKey);
                    if (rawBitmap == null)
                    {
                        lock (_gate)
                        {
                            if (!ReferenceEquals(_document, doc) || _currentPath != path)
                            {
                                return null;
                            }
                        }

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

                        int rawCap = bucketWidth > 2600u ? MaxRawCacheItemsHighRes : MaxRawCacheItemsStandard;
                        PutInLru(_rawCache, _rawLru, rawKey, rawBitmap, rawCap);
                    }
                }
                finally
                {
                    _pdfRenderLock.Release();
                }
            }

            if (rawBitmap == null) return null;
            token.ThrowIfCancellationRequested();

            // Zero-copy instant path when Original Color + neutral adjustments
            if (neutral)
            {
                return rawBitmap;
            }

            // Apply pixel shader in parallel outside the WinRT lock so CPU cores fly smoothly
            BitmapSource processed = await Task.Run(() => ColorEffectsProcessor.Apply(rawBitmap, colorSettings), token).ConfigureAwait(false);
            if (processed != null)
            {
                int procCap = bucketWidth > 2600u ? MaxProcessedCacheItemsHighRes : MaxProcessedCacheItemsStandard;
                PutInLru(_processedCache, _processedLru, procKey, processed, procCap);
            }

            // Avoid compiler warning for unused parameter while documenting intent clearly
            _ = isPreload;
            return processed;
        }

        private static uint BucketWidth(uint targetWidthPx)
        {
            // Bucket width to nearest 64px for smart cache reuse while staying ultra-sharp (up to 4096px)
            return Math.Max(480u, Math.Min(4096u, ((targetWidthPx + 63u) / 64u) * 64u));
        }

        private static int NormalizeRotation(int rotationDegrees)
        {
            return ((rotationDegrees % 360) + 360) % 360;
        }

        private static string BuildRawKey(string path, int pageNumber, uint bucketWidth, int normRot)
        {
            return path + "#" + pageNumber + "@" + bucketWidth + "r" + normRot;
        }

        private static bool IsNeutralColor(ColorEffectSettings settings)
        {
            if (settings == null) return true;
            return settings.Mode == ReadingMode.Original &&
                   Math.Abs(settings.Brightness - 1.0) < 0.01 &&
                   Math.Abs(settings.Contrast - 1.0) < 0.01 &&
                   Math.Abs(settings.ColorIntensity - 1.0) < 0.01;
        }

        private static string BuildColorSignature(ColorEffectSettings s)
        {
            return ((int)s.Mode) + ":" +
                   s.Brightness.ToString("0.00") + ":" +
                   s.Contrast.ToString("0.00") + ":" +
                   s.InversionIntensity.ToString("0.00") + ":" +
                   s.ColorIntensity.ToString("0.00") + ":" +
                   s.CustomBackground.ToString() + ":" +
                   s.CustomText.ToString();
        }

        private static ColorEffectSettings CloneSettings(ColorEffectSettings s)
        {
            if (s == null) return null;
            return new ColorEffectSettings
            {
                Mode = s.Mode,
                Brightness = s.Brightness,
                Contrast = s.Contrast,
                InversionIntensity = s.InversionIntensity,
                ColorIntensity = s.ColorIntensity,
                CustomBackground = s.CustomBackground,
                CustomText = s.CustomText
            };
        }

        private BitmapSource GetFromLru(Dictionary<string, BitmapSource> dict, LinkedList<string> lru, string key)
        {
            lock (_gate)
            {
                if (dict.TryGetValue(key, out BitmapSource bmp))
                {
                    lru.Remove(key);
                    lru.AddFirst(key);
                    return bmp;
                }
                return null;
            }
        }

        private void PutInLru(Dictionary<string, BitmapSource> dict, LinkedList<string> lru, string key, BitmapSource bmp, int maxItems)
        {
            lock (_gate)
            {
                if (dict.ContainsKey(key))
                {
                    lru.Remove(key);
                }
                dict[key] = bmp;
                lru.AddFirst(key);

                while (lru.Count > maxItems)
                {
                    string oldest = lru.Last.Value;
                    lru.RemoveLast();
                    dict.Remove(oldest);
                }
            }
        }

        public void Dispose()
        {
            CancelPreload();
            lock (_gate)
            {
                _rawCache.Clear();
                _rawLru.Clear();
                _processedCache.Clear();
                _processedLru.Clear();
                _pageAspects.Clear();
                Outlines = new List<PdfOutlineItem>();
                _document = null;
                _currentPath = null;
            }
        }
    }
}
