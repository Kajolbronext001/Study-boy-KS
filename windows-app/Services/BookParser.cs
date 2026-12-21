using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace StudyZone.Services
{
    public sealed class BookPage
    {
        public int PageNumber { get; set; }
        public string Header { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        /// <summary>For CBZ image archives, the entry name inside the zip archive.</summary>
        public string ImageEntryName { get; set; }
    }

    public sealed class BookRecord
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        public string Format { get; set; }
        public string FilePath { get; set; }
        public string FolderPath { get; set; }
        public int PageCount { get; set; } = 1;
        public int CurrentPage { get; set; } = 1;
        public long FileSizeBytes { get; set; }
        public bool IsFavorite { get; set; }
        public bool IsSample { get; set; }
        public bool IsPasswordProtected { get; set; }
        public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? LastOpenedAtUtc { get; set; }
        public List<BookPage> Pages { get; set; } = new List<BookPage>();

        public string AccentHex => Format switch
        {
            "PDF" => "#0067C0",
            "EPUB" => "#0D9488",
            "CBZ" => "#9333EA",
            "FB2" => "#B45309",
            "HTML" => "#0284C7",
            "RTF" => "#475569",
            _ => "#2563EB"
        };

        public string ProgressText
        {
            get
            {
                if (PageCount <= 0) return "0%";
                int pct = PageCount == 1 ? 100 : (int)Math.Round(Math.Max(1, Math.Min(PageCount, CurrentPage)) * 100.0 / PageCount);
                return pct + "%";
            }
        }

        public string DisplayMeta => Format + "  ·  " + PageCount + (PageCount == 1 ? " page" : " pages") + "  ·  " + ProgressText + (IsFavorite ? "  ·  ★" : "");
        public string FavoriteLabel => IsFavorite ? "★" : "☆";
    }

    public static class BookParser
    {
        public static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".epub", ".cbz", ".txt", ".md", ".log", ".csv", ".json", ".xml",
            ".rtf", ".html", ".htm", ".xhtml", ".fb2"
        };

        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff"
        };

        public static BookRecord CreateAboutExample()
        {
            List<BookPage> pages = new List<BookPage>
            {
                new BookPage
                {
                    PageNumber = 1,
                    Header = "Study Zone · Example PDF",
                    Title = "About Study Zone",
                    Body =
                        "Study Zone is a fast, distraction-free Windows 10/11+ Ebook & PDF Reader designed for comfortable long-form study and zero bloat.\n\n" +
                        "Created by: Kajol Sardar\n" +
                        "App Developer: Kajol Sir\n" +
                        "Facebook: https://www.facebook.com/kajol.bro100\n" +
                        "TikTok: Kajol_Sardar\n" +
                        "Telegram: ksbd100\n\n" +
                        "Click 'Add Books', 'Scan Folder', or drag and drop any DRM-free PDF, EPUB, CBZ, FB2, HTML, RTF, TXT, MD, CSV, JSON, or XML file straight onto this window."
                },
                new BookPage
                {
                    PageNumber = 2,
                    Header = "Study Zone · Reading Modes & Privacy",
                    Title = "Features & Keyboard Shortcuts",
                    Body =
                        "Full-Page Pixel Color Modes: Original Color, Pure Dark Mode, Eye Protection, Full Color Inversion, Sepia, Grayscale, and Custom Colors with Brightness, Contrast, Inversion Intensity, and Color Intensity sliders. Works on text PDFs AND scanned image PDFs/CBZ pages without modifying your original files.\n\n" +
                        "Shortcuts:\n" +
                        "• F11 — Fullscreen Mode\n" +
                        "• Ctrl+Shift+T — Hide / Show Toolbar\n" +
                        "• Ctrl+Shift+F — Focus Reading Mode\n" +
                        "• Ctrl+G — Direct Page Jump\n" +
                        "• Ctrl+F — Search inside book\n" +
                        "• Ctrl+B — Bookmark current page\n" +
                        "• Space — Play / Pause Auto-Scroll\n" +
                        "• Left / Right Arrows — Previous / Next page\n" +
                        "• Ctrl + Mouse Wheel — Smooth Zoom\n\n" +
                        "Offline-First Promise: No ads, no PDF editing, no tracking, and no background services. Translation runs only when you explicitly consent and click Translate."
                }
            };

            return new BookRecord
            {
                Id = "about-study-zone",
                Title = "Study Zone — About",
                Author = "Kajol Sardar",
                Format = "PDF",
                FilePath = string.Empty,
                FolderPath = string.Empty,
                PageCount = pages.Count,
                CurrentPage = 1,
                FileSizeBytes = 186000,
                IsFavorite = true,
                IsSample = true,
                Pages = pages
            };
        }

        public static async Task<(BookRecord Record, string Error)> LoadFromFileAsync(string path, PdfRenderService pdfProbe = null)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return (null, "File not found: " + path);
            }

            string ext = Path.GetExtension(path).ToLowerInvariant();
            string title = CleanTitle(Path.GetFileNameWithoutExtension(path));
            string folder = Path.GetDirectoryName(path) ?? string.Empty;
            long sizeBytes = new FileInfo(path).Length;

            try
            {
                if (ext == ".pdf")
                {
                    PdfRenderService service = pdfProbe ?? new PdfRenderService();
                    bool disposeLocal = pdfProbe == null;
                    try
                    {
                        var openResult = await service.OpenAsync(path);
                        if (!openResult.Success)
                        {
                            if (openResult.IsPasswordProtected)
                            {
                                return (new BookRecord
                                {
                                    Id = MakeStableId(path),
                                    Title = title,
                                    Author = "Protected PDF",
                                    Format = "PDF",
                                    FilePath = path,
                                    FolderPath = folder,
                                    PageCount = 1,
                                    CurrentPage = 1,
                                    FileSizeBytes = sizeBytes,
                                    IsPasswordProtected = true
                                }, null);
                            }
                            return (null, openResult.Error);
                        }

                        return (new BookRecord
                        {
                            Id = MakeStableId(path),
                            Title = title,
                            Author = "PDF Document",
                            Format = "PDF",
                            FilePath = path,
                            FolderPath = folder,
                            PageCount = (int)Math.Max(1u, openResult.PageCount),
                            CurrentPage = 1,
                            FileSizeBytes = sizeBytes
                        }, null);
                    }
                    finally
                    {
                        if (disposeLocal) service.Dispose();
                    }
                }

                if (ext == ".epub")
                {
                    return (ParseEpub(path, title, folder, sizeBytes), null);
                }

                if (ext == ".cbz")
                {
                    return (ParseCbz(path, title, folder, sizeBytes), null);
                }

                if (ext == ".fb2")
                {
                    string rawXml = ReadTextSmart(path);
                    return (ParseFb2(path, rawXml, title, folder, sizeBytes), null);
                }

                if (ext == ".html" || ext == ".htm" || ext == ".xhtml")
                {
                    string html = ReadTextSmart(path);
                    string text = StripHtml(html);
                    List<BookPage> pages = Paginate(text, title, 1650);
                    return (new BookRecord
                    {
                        Id = MakeStableId(path),
                        Title = title,
                        Author = "HTML Document",
                        Format = "HTML",
                        FilePath = path,
                        FolderPath = folder,
                        PageCount = pages.Count,
                        FileSizeBytes = sizeBytes,
                        Pages = pages
                    }, null);
                }

                if (ext == ".rtf")
                {
                    string rtf = ReadTextSmart(path);
                    string text = StripRtf(rtf);
                    List<BookPage> pages = Paginate(text, title, 1650);
                    return (new BookRecord
                    {
                        Id = MakeStableId(path),
                        Title = title,
                        Author = "RTF Document",
                        Format = "RTF",
                        FilePath = path,
                        FolderPath = folder,
                        PageCount = pages.Count,
                        FileSizeBytes = sizeBytes,
                        Pages = pages
                    }, null);
                }

                if (ext == ".txt" || ext == ".md" || ext == ".log" || ext == ".csv" || ext == ".json" || ext == ".xml")
                {
                    string raw = ReadTextSmart(path);
                    List<BookPage> pages = Paginate(raw, title, 1750);
                    return (new BookRecord
                    {
                        Id = MakeStableId(path),
                        Title = title,
                        Author = ext == ".md" ? "Markdown Document" : "Text Document",
                        Format = "TXT",
                        FilePath = path,
                        FolderPath = folder,
                        PageCount = pages.Count,
                        FileSizeBytes = sizeBytes,
                        Pages = pages
                    }, null);
                }

                if (ext == ".mobi" || ext == ".azw" || ext == ".azw3" || ext == ".kfx" || ext == ".prc" || ext == ".lit")
                {
                    return (null, "Proprietary / Kindle format (" + ext + ") is often DRM-protected. Study Zone strictly supports open DRM-free formats: PDF, EPUB, CBZ, FB2, HTML, RTF, TXT, and MD.");
                }

                if (ext == ".cbr" || ext == ".djvu")
                {
                    return (null, "Format (" + ext + ") requires an external proprietary codec. Convert to PDF, EPUB, or CBZ to open in Study Zone.");
                }

                return (null, "Unsupported file format: " + ext);
            }
            catch (Exception ex)
            {
                return (null, "Could not open '" + Path.GetFileName(path) + "': " + ex.Message);
            }
        }

        public static BitmapSource LoadCbzPageBitmap(string zipPath, string entryName, ColorEffectSettings settings)
        {
            if (string.IsNullOrEmpty(zipPath) || string.IsNullOrEmpty(entryName) || !File.Exists(zipPath))
            {
                return null;
            }

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                ZipArchiveEntry entry = archive.GetEntry(entryName);
                if (entry == null) return null;

                using (Stream s = entry.Open())
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    ms.Position = 0;

                    BitmapImage img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = ms;
                    img.EndInit();
                    img.Freeze();

                    return settings != null ? ColorEffectsProcessor.Apply(img, settings) : img;
                }
            }
        }

        private static BookRecord ParseCbz(string path, string fallbackTitle, string folder, long sizeBytes)
        {
            List<BookPage> pages = new List<BookPage>();
            using (ZipArchive archive = ZipFile.OpenRead(path))
            {
                var imageEntries = archive.Entries
                    .Where(e => !string.IsNullOrEmpty(e.Name) && ImageExtensions.Contains(Path.GetExtension(e.Name)))
                    .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                int idx = 1;
                foreach (var entry in imageEntries)
                {
                    pages.Add(new BookPage
                    {
                        PageNumber = idx++,
                        Header = fallbackTitle + " · CBZ",
                        Title = string.Empty,
                        Body = string.Empty,
                        ImageEntryName = entry.FullName
                    });
                }
            }

            if (pages.Count == 0)
            {
                pages.Add(new BookPage
                {
                    PageNumber = 1,
                    Header = fallbackTitle,
                    Title = "No Images Found",
                    Body = "This CBZ archive does not contain readable image pages (JPG, PNG, BMP, GIF, WEBP)."
                });
            }

            return new BookRecord
            {
                Id = MakeStableId(path),
                Title = fallbackTitle,
                Author = "Comic Archive (CBZ)",
                Format = "CBZ",
                FilePath = path,
                FolderPath = folder,
                PageCount = pages.Count,
                CurrentPage = 1,
                FileSizeBytes = sizeBytes,
                Pages = pages
            };
        }

        private static BookRecord ParseEpub(string path, string fallbackTitle, string folder, long sizeBytes)
        {
            string title = fallbackTitle;
            string author = "EPUB Author";
            List<string> chapterTexts = new List<string>();

            using (ZipArchive archive = ZipFile.OpenRead(path))
            {
                ZipArchiveEntry container = FindEntryCaseInsensitive(archive, "META-INF/container.xml");
                string opfPath = null;

                if (container != null)
                {
                    using (Stream s = container.Open())
                    {
                        XDocument cxml = XDocument.Load(s);
                        XElement rootFile = cxml.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile");
                        opfPath = rootFile?.Attribute("full-path")?.Value;
                    }
                }

                if (string.IsNullOrEmpty(opfPath))
                {
                    opfPath = archive.Entries
                        .FirstOrDefault(e => e.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase))
                        ?.FullName;
                }

                ZipArchiveEntry opfEntry = !string.IsNullOrEmpty(opfPath)
                    ? FindEntryCaseInsensitive(archive, opfPath)
                    : null;

                if (opfEntry != null)
                {
                    string normalizedOpf = opfEntry.FullName.Replace('\\', '/');
                    int slashIdx = normalizedOpf.LastIndexOf('/');
                    string opfDir = slashIdx >= 0 ? normalizedOpf.Substring(0, slashIdx + 1) : string.Empty;

                    XDocument opfXml;
                    using (Stream s = opfEntry.Open())
                    {
                        opfXml = XDocument.Load(s);
                    }

                    string dcTitle = opfXml.Descendants().FirstOrDefault(e => e.Name.LocalName == "title")?.Value?.Trim();
                    if (!string.IsNullOrEmpty(dcTitle)) title = dcTitle;

                    string dcCreator = opfXml.Descendants().FirstOrDefault(e => e.Name.LocalName == "creator")?.Value?.Trim();
                    if (!string.IsNullOrEmpty(dcCreator)) author = dcCreator;

                    Dictionary<string, string> manifest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (XElement item in opfXml.Descendants().Where(e => e.Name.LocalName == "item"))
                    {
                        string id = item.Attribute("id")?.Value;
                        string href = item.Attribute("href")?.Value;
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(href))
                        {
                            manifest[id] = href;
                        }
                    }

                    List<string> spineIds = opfXml.Descendants()
                        .Where(e => e.Name.LocalName == "itemref")
                        .Select(e => e.Attribute("idref")?.Value)
                        .Where(v => !string.IsNullOrEmpty(v))
                        .ToList();

                    foreach (string idref in spineIds)
                    {
                        if (!manifest.TryGetValue(idref, out string href)) continue;
                        string decoded = Uri.UnescapeDataString(href.Split('#')[0]);
                        ZipArchiveEntry chapter =
                            FindEntryCaseInsensitive(archive, opfDir + decoded) ??
                            FindEntryCaseInsensitive(archive, decoded);
                        if (chapter == null) continue;

                        using (StreamReader reader = new StreamReader(chapter.Open(), Encoding.UTF8, true))
                        {
                            string text = StripHtml(reader.ReadToEnd());
                            if (text.Length > 10) chapterTexts.Add(text);
                        }
                    }
                }

                if (chapterTexts.Count == 0)
                {
                    foreach (ZipArchiveEntry entry in archive.Entries.OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase))
                    {
                        string lower = entry.FullName.ToLowerInvariant();
                        if (lower.EndsWith(".xhtml") || lower.EndsWith(".html") || lower.EndsWith(".htm"))
                        {
                            using (StreamReader reader = new StreamReader(entry.Open(), Encoding.UTF8, true))
                            {
                                string text = StripHtml(reader.ReadToEnd());
                                if (text.Length > 15) chapterTexts.Add(text);
                            }
                        }
                    }
                }
            }

            string combined = chapterTexts.Count > 0
                ? string.Join("\n\n", chapterTexts)
                : "No readable text found inside this EPUB. Verify the file is DRM-free.";

            List<BookPage> pages = Paginate(combined, title, 1650);
            return new BookRecord
            {
                Id = MakeStableId(path),
                Title = title,
                Author = author,
                Format = "EPUB",
                FilePath = path,
                FolderPath = folder,
                PageCount = pages.Count,
                CurrentPage = 1,
                FileSizeBytes = sizeBytes,
                Pages = pages
            };
        }

        private static BookRecord ParseFb2(string path, string xmlText, string fallbackTitle, string folder, long sizeBytes)
        {
            XDocument doc = XDocument.Parse(xmlText);
            string bookTitle = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "book-title")?.Value?.Trim();
            if (string.IsNullOrEmpty(bookTitle)) bookTitle = fallbackTitle;

            XElement authorNode = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "author");
            string first = authorNode?.Descendants().FirstOrDefault(e => e.Name.LocalName == "first-name")?.Value?.Trim() ?? "";
            string last = authorNode?.Descendants().FirstOrDefault(e => e.Name.LocalName == "last-name")?.Value?.Trim() ?? "";
            string author = (first + " " + last).Trim();
            if (string.IsNullOrEmpty(author)) author = "FB2 Author";

            XElement body = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "body");
            IEnumerable<string> paragraphs = (body ?? doc.Root).Descendants()
                .Where(e => e.Name.LocalName == "p" || e.Name.LocalName == "subtitle")
                .Select(e => e.Value.Trim())
                .Where(s => s.Length > 0);

            List<BookPage> pages = Paginate(string.Join("\n\n", paragraphs), bookTitle, 1650);
            return new BookRecord
            {
                Id = MakeStableId(path),
                Title = bookTitle,
                Author = author,
                Format = "FB2",
                FilePath = path,
                FolderPath = folder,
                PageCount = pages.Count,
                CurrentPage = 1,
                FileSizeBytes = sizeBytes,
                Pages = pages
            };
        }

        private static ZipArchiveEntry FindEntryCaseInsensitive(ZipArchive archive, string targetPath)
        {
            string normalized = targetPath.Replace('\\', '/').TrimStart('/');
            return archive.Entries.FirstOrDefault(e =>
                string.Equals(e.FullName.Replace('\\', '/').TrimStart('/'), normalized, StringComparison.OrdinalIgnoreCase));
        }

        private static string ReadTextSmart(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }
            return Encoding.UTF8.GetString(bytes);
        }

        private static string StripHtml(string html)
        {
            string cleaned = Regex.Replace(html, "<script[^>]*>[\\s\\S]*?</script>", " ", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "<style[^>]*>[\\s\\S]*?</style>", " ", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "<head[^>]*>[\\s\\S]*?</head>", " ", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "<(br|/p|/div|/h[1-6]|/li|/blockquote|/tr)[^>]*>", "\n\n", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "<[^>]+>", " ");
            cleaned = WebUtility.HtmlDecode(cleaned);
            cleaned = Regex.Replace(cleaned, "[ \t]+", " ");
            cleaned = Regex.Replace(cleaned, "\n{3,}", "\n\n");
            return cleaned.Trim();
        }

        private static string StripRtf(string rtf)
        {
            string s = Regex.Replace(rtf, @"\\u(-?\d+)\??", m =>
            {
                if (int.TryParse(m.Groups[1].Value, out int code))
                {
                    if (code < 0) code += 65536;
                    return ((char)code).ToString();
                }
                return string.Empty;
            });
            s = Regex.Replace(s, @"\\'([0-9a-fA-F]{2})", m =>
            {
                int val = Convert.ToInt32(m.Groups[1].Value, 16);
                return ((char)val).ToString();
            });
            s = Regex.Replace(s, @"\\par[d]?", "\n\n");
            s = Regex.Replace(s, @"\\line", "\n");
            s = Regex.Replace(s, @"\\tab", "  ");
            s = Regex.Replace(s, @"\{\\[^{}]*\}", " ");
            s = Regex.Replace(s, @"\\[a-zA-Z]+-?\d* ?", "");
            s = s.Replace("{", "").Replace("}", "");
            s = Regex.Replace(s, "[ \t]+", " ");
            s = Regex.Replace(s, "\n{3,}", "\n\n");
            return s.Trim();
        }

        private static List<BookPage> Paginate(string raw, string header, int charsPerPage)
        {
            List<BookPage> pages = new List<BookPage>();
            string[] blocks = Regex.Split((raw ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n"), "\n{2,}")
                .Select(b => b.Trim())
                .Where(b => b.Length > 0)
                .ToArray();

            if (blocks.Length == 0)
            {
                pages.Add(new BookPage
                {
                    PageNumber = 1,
                    Header = header,
                    Title = header,
                    Body = "No readable text found in this document."
                });
                return pages;
            }

            StringBuilder sb = new StringBuilder();
            foreach (string block in blocks)
            {
                if (sb.Length > 0 && sb.Length + block.Length > charsPerPage)
                {
                    pages.Add(new BookPage
                    {
                        PageNumber = pages.Count + 1,
                        Header = header,
                        Title = pages.Count == 0 ? header : string.Empty,
                        Body = sb.ToString().Trim()
                    });
                    sb.Clear();
                }

                // Split very long single paragraphs so they stay comfortably readable
                if (block.Length > charsPerPage * 2)
                {
                    int offset = 0;
                    while (offset < block.Length)
                    {
                        int len = Math.Min(charsPerPage, block.Length - offset);
                        pages.Add(new BookPage
                        {
                            PageNumber = pages.Count + 1,
                            Header = header,
                            Title = pages.Count == 0 ? header : string.Empty,
                            Body = block.Substring(offset, len).Trim()
                        });
                        offset += len;
                    }
                }
                else
                {
                    sb.AppendLine(block);
                    sb.AppendLine();
                }
            }

            if (sb.Length > 0)
            {
                pages.Add(new BookPage
                {
                    PageNumber = pages.Count + 1,
                    Header = header,
                    Title = pages.Count == 0 ? header : string.Empty,
                    Body = sb.ToString().Trim()
                });
            }

            return pages;
        }

        private static string CleanTitle(string name)
        {
            return Regex.Replace((name ?? "Untitled").Replace('_', ' ').Replace('-', ' '), @"\s+", " ").Trim();
        }

        public static string MakeStableId(string path)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes((path ?? string.Empty).ToLowerInvariant()));
                return BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
