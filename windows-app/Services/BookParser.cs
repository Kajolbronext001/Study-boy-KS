using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace StudyZone.Services
{
    public sealed class BookPage
    {
        public int PageNumber { get; set; }
        public string Header { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
    }

    public sealed class BookRecord
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        public string Format { get; set; }
        public string FilePath { get; set; }
        public int CurrentPage { get; set; } = 1;
        public List<BookPage> Pages { get; set; } = new List<BookPage>();
        public bool IsSample { get; set; }
        public string DisplayMeta => Format + " · " + Pages.Count + " pages · Page " + CurrentPage;
    }

    public static class BookParser
    {
        public static BookRecord CreateAboutExample()
        {
            return new BookRecord
            {
                Id = "about-study-zone",
                Title = "Study Zone — About",
                Author = "Kajol Sardar",
                Format = "PDF",
                FilePath = string.Empty,
                IsSample = true,
                Pages = new List<BookPage>
                {
                    new BookPage
                    {
                        PageNumber = 1,
                        Header = "Study Zone · About Example",
                        Title = "About Study Zone",
                        Body =
                            "Study Zone is a lightweight, distraction-free Windows Ebook & PDF Reader engineered with C# WPF to run smoothly on Windows 7 SP1, Windows 8, 8.1, 10, 11, and future Windows versions.\n\n" +
                            "Created by: Kajol Sardar\n" +
                            "App Developer: Kajol Sir\n" +
                            "Facebook: https://www.facebook.com/kajol.bro100\n" +
                            "TikTok: Kajol_Sardar\n" +
                            "Telegram: ksbd100\n\n" +
                            "Click 'Add Books' or 'Scan Folder' to open your DRM-free EPUB, TXT, RTF, HTML, FB2, or PDF files locally."
                    },
                    new BookPage
                    {
                        PageNumber = 2,
                        Header = "Study Zone · Reading Modes & Privacy",
                        Title = "Key Features & Privacy Promise",
                        Body =
                            "Full-Page Pixel Color Effects: Switch between Original Color, Pure Dark Mode, Eye Protection, Full Color Inversion, Sepia, Grayscale, and Custom Colors with Brightness, Contrast, and Inversion Intensity sliders.\n\n" +
                            "Smooth Reading Controls: Play/Pause/Reverse auto-scroll with 10 speed levels, Page-Lock or Continuous Scroll, Zoom In/Out, Direct Page Jump (Ctrl+G), Search (Ctrl+F), Bookmarks (Ctrl+B), Fullscreen (F11), and Hide/Show Toolbar (Ctrl+Shift+T).\n\n" +
                            "Strictly Reading-Only: No PDF editing, annotations, signatures, ads, analytics, or background services. All settings and bookmarks stay strictly offline on your PC."
                    }
                }
            };
        }

        public static BookRecord LoadFromFile(string path, out string error)
        {
            error = null;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string title = Path.GetFileNameWithoutExtension(path).Replace('_', ' ').Replace('-', ' ').Trim();

            try
            {
                if (ext == ".txt" || ext == ".md")
                {
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    return new BookRecord
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Title = title,
                        Author = "Local Text File",
                        Format = "TXT",
                        FilePath = path,
                        Pages = Paginate(raw, title, 1650)
                    };
                }

                if (ext == ".html" || ext == ".htm")
                {
                    string html = File.ReadAllText(path, Encoding.UTF8);
                    string text = StripHtml(html);
                    return new BookRecord
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Title = title,
                        Author = "HTML Document",
                        Format = "HTML",
                        FilePath = path,
                        Pages = Paginate(text, title, 1650)
                    };
                }

                if (ext == ".rtf")
                {
                    string rtf = File.ReadAllText(path, Encoding.UTF8);
                    string text = StripRtf(rtf);
                    return new BookRecord
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Title = title,
                        Author = "RTF Document",
                        Format = "RTF",
                        FilePath = path,
                        Pages = Paginate(text, title, 1650)
                    };
                }

                if (ext == ".fb2")
                {
                    string xmlText = File.ReadAllText(path, Encoding.UTF8);
                    XDocument doc = XDocument.Parse(xmlText);
                    IEnumerable<string> paragraphs = doc.Descendants()
                        .Where(e => e.Name.LocalName == "p")
                        .Select(e => e.Value.Trim())
                        .Where(s => s.Length > 0);
                    string combined = string.Join("\n\n", paragraphs);
                    return new BookRecord
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Title = title,
                        Author = "FB2 Ebook",
                        Format = "FB2",
                        FilePath = path,
                        Pages = Paginate(combined, title, 1650)
                    };
                }

                if (ext == ".epub")
                {
                    List<string> chapters = new List<string>();
                    using (ZipArchive archive = ZipFile.OpenRead(path))
                    {
                        foreach (ZipArchiveEntry entry in archive.Entries.OrderBy(e => e.FullName))
                        {
                            string entryLower = entry.FullName.ToLowerInvariant();
                            if (entryLower.EndsWith(".xhtml") || entryLower.EndsWith(".html") || entryLower.EndsWith(".htm"))
                            {
                                using (StreamReader reader = new StreamReader(entry.Open(), Encoding.UTF8))
                                {
                                    string stripped = StripHtml(reader.ReadToEnd()).Trim();
                                    if (stripped.Length > 20) chapters.Add(stripped);
                                }
                            }
                        }
                    }

                    string combined = chapters.Count > 0 ? string.Join("\n\n", chapters) : "No readable DRM-free text found inside EPUB.";
                    return new BookRecord
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Title = title,
                        Author = "EPUB Ebook",
                        Format = "EPUB",
                        FilePath = path,
                        Pages = Paginate(combined, title, 1600)
                    };
                }

                if (ext == ".pdf")
                {
                    return new BookRecord
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Title = title,
                        Author = "PDF Document",
                        Format = "PDF",
                        FilePath = path,
                        Pages = new List<BookPage>
                        {
                            new BookPage
                            {
                                PageNumber = 1,
                                Header = title + " · PDF",
                                Title = title,
                                Body =
                                    "PDF file registered in your Study Zone library:\n" + path + "\n\n" +
                                    "Use 'Open PDF in System Viewer' if you need full raster PDF rendering on Windows 7/8, or load a full web/PDFium engine on Windows 10/11. " +
                                    "Your reading modes, pixel inversion shader (ColorEffectsProcessor), bookmarks, and local history are ready to use."
                            }
                        }
                    };
                }

                if (ext == ".mobi" || ext == ".azw" || ext == ".azw3" || ext == ".kfx")
                {
                    error = "Proprietary format (" + ext + ") is not decoded in this lightweight build. Study Zone supports DRM-free open formats: PDF, EPUB, TXT, RTF, HTML, and FB2.";
                    return null;
                }

                error = "Unsupported file format: " + ext;
                return null;
            }
            catch (Exception ex)
            {
                error = "Could not open file: " + ex.Message;
                return null;
            }
        }

        private static string StripHtml(string html)
        {
            string cleaned = Regex.Replace(html, "<script[^>]*>[\\s\\S]*?</script>", " ", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "<style[^>]*>[\\s\\S]*?</style>", " ", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "<(br|/p|/div|/h[1-6]|/li)[^>]*>", "\n\n", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "<[^>]+>", " ");
            cleaned = System.Net.WebUtility.HtmlDecode(cleaned);
            cleaned = Regex.Replace(cleaned, "[ \t]+", " ");
            cleaned = Regex.Replace(cleaned, "\n{3,}", "\n\n");
            return cleaned.Trim();
        }

        private static string StripRtf(string rtf)
        {
            string s = Regex.Replace(rtf, @"\\par[d]?", "\n\n");
            s = Regex.Replace(s, @"\\[a-zA-Z]+-?\d* ?", "");
            s = s.Replace("{", "").Replace("}", "");
            s = Regex.Replace(s, "[ \t]+", " ");
            return s.Trim();
        }

        private static List<BookPage> Paginate(string raw, string header, int charsPerPage)
        {
            List<BookPage> pages = new List<BookPage>();
            string[] blocks = Regex.Split(raw.Replace("\r\n", "\n"), "\n{2,}")
                .Select(b => b.Trim())
                .Where(b => b.Length > 0)
                .ToArray();

            if (blocks.Length == 0)
            {
                pages.Add(new BookPage { PageNumber = 1, Header = header, Title = header, Body = "Empty document." });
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
                sb.AppendLine(block);
                sb.AppendLine();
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
    }
}
