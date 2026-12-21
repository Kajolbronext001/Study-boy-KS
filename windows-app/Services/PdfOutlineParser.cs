using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StudyZone.Services
{
    public sealed class PdfOutlineItem
    {
        public string Title { get; set; }
        public int PageNumber { get; set; }
        public int Depth { get; set; }
        public string DisplayLabel => new string(' ', Math.Min(Depth, 4) * 3) + (Depth > 0 ? "└ " : "") + Title;
        public string PageLabel => PageNumber > 0 ? "p. " + PageNumber : "";
    }

    /// <summary>
    /// Lightweight, zero-dependency pure-C# PDF Outline / Bookmarks parser.
    /// Extracts embedded /Outlines titles and resolves target page numbers (1-based)
    /// for classic PDF documents without requiring external native libraries.
    /// </summary>
    public static class PdfOutlineParser
    {
        private static readonly Regex ObjRegex = new Regex(
            @"(\d+)\s+(\d+)\s+obj\b(.*?)\bendobj\b",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex PageTypeRegex = new Regex(
            @"/Type\s*/Page\b(?!s)",
            RegexOptions.Compiled);

        private static readonly Regex KidsRegex = new Regex(
            @"/Kids\s*\[([^\]]*)\]",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex RefRegex = new Regex(
            @"(\d+)\s+\d+\s+R",
            RegexOptions.Compiled);

        private static readonly Regex OutlinesRefRegex = new Regex(
            @"/Outlines\s+(\d+)\s+\d+\s+R",
            RegexOptions.Compiled);

        private static readonly Regex PagesRefRegex = new Regex(
            @"/Pages\s+(\d+)\s+\d+\s+R",
            RegexOptions.Compiled);

        private static readonly Regex FirstRefRegex = new Regex(
            @"/First\s+(\d+)\s+\d+\s+R",
            RegexOptions.Compiled);

        private static readonly Regex NextRefRegex = new Regex(
            @"/Next\s+(\d+)\s+\d+\s+R",
            RegexOptions.Compiled);

        private static readonly Regex ActionRefRegex = new Regex(
            @"/A\s+(\d+)\s+\d+\s+R",
            RegexOptions.Compiled);

        private static readonly Regex DestPageRefRegex = new Regex(
            @"/(?:Dest|D)\s*\[\s*(\d+)\s+\d+\s+R",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex DestNameRegex = new Regex(
            @"/(?:Dest|D)\s*\(([^)]*)\)|/(?:Dest|D)\s*/([^\s/\[\]()<>]+)",
            RegexOptions.Compiled);

        public static List<PdfOutlineItem> ExtractOutlines(string pdfPath)
        {
            List<PdfOutlineItem> results = new List<PdfOutlineItem>();
            if (string.IsNullOrEmpty(pdfPath) || !File.Exists(pdfPath)) return results;

            try
            {
                FileInfo info = new FileInfo(pdfPath);
                // Guard huge multi-hundred-MB scans so opening stays instantaneous
                if (info.Length > 60L * 1024 * 1024) return results;

                byte[] bytes = File.ReadAllBytes(pdfPath);
                string latin1 = Encoding.GetEncoding(28591).GetString(bytes);

                Dictionary<int, string> objects = new Dictionary<int, string>();
                foreach (Match m in ObjRegex.Matches(latin1))
                {
                    if (int.TryParse(m.Groups[1].Value, out int objNum))
                    {
                        objects[objNum] = m.Groups[3].Value;
                    }
                }

                // Locate Catalog -> /Outlines and /Pages
                int outlinesRootId = -1;
                int pagesRootId = -1;

                foreach (var kv in objects)
                {
                    if (kv.Value.IndexOf("/Type /Catalog", StringComparison.Ordinal) >= 0 ||
                        Regex.IsMatch(kv.Value, @"/Type\s*/Catalog\b"))
                    {
                        var om = OutlinesRefRegex.Match(kv.Value);
                        if (om.Success) outlinesRootId = int.Parse(om.Groups[1].Value);

                        var pm = PagesRefRegex.Match(kv.Value);
                        if (pm.Success) pagesRootId = int.Parse(pm.Groups[1].Value);
                        break;
                    }
                }

                if (outlinesRootId < 0 || !objects.ContainsKey(outlinesRootId))
                {
                    return results;
                }

                // Build page-object-number -> 1-based page index map in true tree order
                Dictionary<int, int> pageIndexMap = new Dictionary<int, int>();
                if (pagesRootId >= 0 && objects.ContainsKey(pagesRootId))
                {
                    CollectPageOrder(pagesRootId, objects, pageIndexMap, new HashSet<int>());
                }

                // Fallback: collect /Type /Page objects sorted by object number if tree missing
                if (pageIndexMap.Count == 0)
                {
                    int idx = 1;
                    foreach (var kv in objects.OrderBy(k => k.Key))
                    {
                        if (PageTypeRegex.IsMatch(kv.Value))
                        {
                            pageIndexMap[kv.Key] = idx++;
                        }
                    }
                }

                // Walk the /Outlines linked tree (/First -> /Next)
                var firstMatch = FirstRefRegex.Match(objects[outlinesRootId]);
                if (firstMatch.Success)
                {
                    int firstId = int.Parse(firstMatch.Groups[1].Value);
                    WalkOutlineLevel(firstId, 0, objects, pageIndexMap, results, new HashSet<int>());
                }
            }
            catch
            {
                // Non-fatal: PDFs with compressed object streams or non-standard outlines simply return empty
            }

            return results;
        }

        private static void CollectPageOrder(
            int nodeId,
            Dictionary<int, string> objects,
            Dictionary<int, int> map,
            HashSet<int> visited)
        {
            if (!visited.Add(nodeId) || !objects.TryGetValue(nodeId, out string body)) return;

            var kidsMatch = KidsRegex.Match(body);
            if (kidsMatch.Success)
            {
                foreach (Match rm in RefRegex.Matches(kidsMatch.Groups[1].Value))
                {
                    int kidId = int.Parse(rm.Groups[1].Value);
                    CollectPageOrder(kidId, objects, map, visited);
                }
                return;
            }

            if (PageTypeRegex.IsMatch(body) && !map.ContainsKey(nodeId))
            {
                map[nodeId] = map.Count + 1;
            }
        }

        private static void WalkOutlineLevel(
            int startId,
            int depth,
            Dictionary<int, string> objects,
            Dictionary<int, int> pageMap,
            List<PdfOutlineItem> results,
            HashSet<int> visited)
        {
            int currentId = startId;
            int safety = 0;

            while (currentId >= 0 && safety++ < 2500 && visited.Add(currentId))
            {
                if (!objects.TryGetValue(currentId, out string body)) break;

                string title = DecodePdfTitle(body);
                int targetPage = ResolveTargetPage(body, objects, pageMap);

                if (!string.IsNullOrWhiteSpace(title) && targetPage > 0)
                {
                    results.Add(new PdfOutlineItem
                    {
                        Title = title.Trim(),
                        PageNumber = targetPage,
                        Depth = depth
                    });
                }

                // Recurse into children (/First)
                if (depth < 5)
                {
                    var fm = FirstRefRegex.Match(body);
                    if (fm.Success)
                    {
                        int childId = int.Parse(fm.Groups[1].Value);
                        WalkOutlineLevel(childId, depth + 1, objects, pageMap, results, visited);
                    }
                }

                var nm = NextRefRegex.Match(body);
                currentId = nm.Success ? int.Parse(nm.Groups[1].Value) : -1;
            }
        }

        private static int ResolveTargetPage(
            string body,
            Dictionary<int, string> objects,
            Dictionary<int, int> pageMap)
        {
            // Direct /Dest [pageObj 0 R ...] or inline /A << /D [pageObj 0 R ...] >>
            var direct = DestPageRefRegex.Match(body);
            if (direct.Success && int.TryParse(direct.Groups[1].Value, out int pageObjId))
            {
                if (pageMap.TryGetValue(pageObjId, out int pageNum)) return pageNum;
            }

            // Indirect /A actionObj 0 R -> /D [pageObj 0 R ...]
            var actRef = ActionRefRegex.Match(body);
            if (actRef.Success && int.TryParse(actRef.Groups[1].Value, out int actId) &&
                objects.TryGetValue(actId, out string actBody))
            {
                var actDest = DestPageRefRegex.Match(actBody);
                if (actDest.Success && int.TryParse(actDest.Groups[1].Value, out int actPageObj))
                {
                    if (pageMap.TryGetValue(actPageObj, out int pageNum)) return pageNum;
                }
            }

            // Named destination fallback skipped safely
            _ = DestNameRegex;
            return 0;
        }

        private static string DecodePdfTitle(string body)
        {
            // Case 1: Hex string /Title <FEFF...>
            Match hexMatch = Regex.Match(body, @"/Title\s*<([0-9A-Fa-f\s]+)>");
            if (hexMatch.Success)
            {
                string hex = Regex.Replace(hexMatch.Groups[1].Value, @"\s+", "");
                if (hex.Length % 2 == 1) hex += "0";
                byte[] raw = new byte[hex.Length / 2];
                for (int i = 0; i < raw.Length; i++)
                {
                    raw[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                }

                if (raw.Length >= 2 && raw[0] == 0xFE && raw[1] == 0xFF)
                {
                    return Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2);
                }
                if (raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE)
                {
                    return Encoding.Unicode.GetString(raw, 2, raw.Length - 2);
                }
                return Encoding.GetEncoding(28591).GetString(raw);
            }

            // Case 2: Literal string /Title (...)
            int titleIdx = body.IndexOf("/Title", StringComparison.Ordinal);
            if (titleIdx < 0) return string.Empty;

            int parenStart = body.IndexOf('(', titleIdx + 6);
            if (parenStart < 0 || parenStart > titleIdx + 24) return string.Empty;

            StringBuilder sb = new StringBuilder();
            List<byte> rawBytes = new List<byte>();
            int depth = 1;
            for (int i = parenStart + 1; i < body.Length && depth > 0; i++)
            {
                char ch = body[i];
                if (ch == '\\' && i + 1 < body.Length)
                {
                    char next = body[++i];
                    switch (next)
                    {
                        case 'n': rawBytes.Add((byte)'\n'); break;
                        case 'r': rawBytes.Add((byte)'\r'); break;
                        case 't': rawBytes.Add((byte)'\t'); break;
                        case '(': rawBytes.Add((byte)'('); break;
                        case ')': rawBytes.Add((byte)')'); break;
                        case '\\': rawBytes.Add((byte)'\\'); break;
                        default:
                            if (next >= '0' && next <= '7')
                            {
                                string oct = next.ToString();
                                if (i + 1 < body.Length && body[i + 1] >= '0' && body[i + 1] <= '7') oct += body[++i];
                                if (i + 1 < body.Length && body[i + 1] >= '0' && body[i + 1] <= '7') oct += body[++i];
                                rawBytes.Add((byte)Convert.ToInt32(oct, 8));
                            }
                            else
                            {
                                rawBytes.Add((byte)next);
                            }
                            break;
                    }
                }
                else if (ch == '(')
                {
                    depth++;
                    rawBytes.Add((byte)'(');
                }
                else if (ch == ')')
                {
                    depth--;
                    if (depth > 0) rawBytes.Add((byte)')');
                }
                else
                {
                    rawBytes.Add((byte)(ch & 0xFF));
                }
            }

            byte[] arr = rawBytes.ToArray();
            if (arr.Length >= 2 && arr[0] == 0xFE && arr[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(arr, 2, arr.Length - 2);
            }
            sb.Append(Encoding.GetEncoding(28591).GetString(arr));
            return sb.ToString();
        }
    }
}
