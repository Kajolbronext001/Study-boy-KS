using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace StudyZone.Services
{
    /// <summary>
    /// Native Windows 10/11 WinRT PDF rendering service powered by Windows.Data.Pdf.
    /// Zero external native DLL dependencies. Renders text PDFs, scanned PDFs, charts,
    /// and photos to crisp bitmaps ready for full-page ColorEffectsProcessor shaders.
    /// </summary>
    public sealed class PdfRenderService : IDisposable
    {
        private readonly object _gate = new object();
        private string _currentPath;
        private PdfDocument _document;
        private readonly Dictionary<string, BitmapSource> _cache = new Dictionary<string, BitmapSource>();
        private readonly LinkedList<string> _lru = new LinkedList<string>();
        private const int MaxCacheItems = 14;

        public uint PageCount => _document != null ? _document.PageCount : 0;
        public bool IsLoaded => _document != null;
        public string CurrentPath => _currentPath;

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

                lock (_gate)
                {
                    _cache.Clear();
                    _lru.Clear();
                    _document = doc;
                    _currentPath = filePath;
                }

                return (true, doc.PageCount, false, null);
            }
            catch (Exception ex)
            {
                string msg = ex.Message ?? string.Empty;
                uint hr = unchecked((uint)ex.HResult);
                // E_ACCESSDENIED / password-protected PDF HRESULTs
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

        public async Task<BitmapSource> RenderPageAsync(
            int pageNumberOneBased,
            uint targetWidthPx,
            ColorEffectSettings colorSettings,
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

            uint clampedWidth = Math.Max(400u, Math.Min(2800u, targetWidthPx));
            string rawKey = _currentPath + "#" + pageNumberOneBased + "@" + clampedWidth;
            BitmapSource rawBitmap = GetCached(rawKey);

            if (rawBitmap == null)
            {
                token.ThrowIfCancellationRequested();
                uint pageIndex = (uint)(pageNumberOneBased - 1);

                using (PdfPage page = doc.GetPage(pageIndex))
                {
                    double aspect = page.Size.Width > 0 ? (page.Size.Height / page.Size.Width) : 1.414;
                    uint destHeight = Math.Max(200u, Math.Min(4200u, (uint)Math.Round(clampedWidth * aspect)));

                    PdfPageRenderOptions options = new PdfPageRenderOptions
                    {
                        DestinationWidth = clampedWidth,
                        DestinationHeight = destHeight,
                        BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255)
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
                        rawBitmap = img;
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
                _document = null;
                _currentPath = null;
            }
        }
    }
}
