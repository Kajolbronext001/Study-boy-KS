using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace StudyZone.Services
{
    public sealed class BookmarkEntry
    {
        public string Id { get; set; }
        public string BookId { get; set; }
        public string BookTitle { get; set; }
        public int Page { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public string DisplayText => BookTitle + " — Page " + Page;
    }

    public sealed class HistoryEntry
    {
        public string BookId { get; set; }
        public string BookTitle { get; set; }
        public string Format { get; set; }
        public int Page { get; set; }
        public DateTime OpenedAtUtc { get; set; } = DateTime.UtcNow;
        public string DisplayText => BookTitle + " (" + Format + ") — Page " + Page + " · " + OpenedAtUtc.ToLocalTime().ToString("MMM d, HH:mm");
    }

    public sealed class SavedBookMeta
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        public string Format { get; set; }
        public string FilePath { get; set; }
        public string FolderPath { get; set; }
        public int PageCount { get; set; }
        public int CurrentPage { get; set; }
        public long FileSizeBytes { get; set; }
        public bool IsFavorite { get; set; }
        public bool IsSample { get; set; }
        public DateTime AddedAtUtc { get; set; }
        public DateTime? LastOpenedAtUtc { get; set; }
    }

    public sealed class AppSettings
    {
        public string Theme { get; set; } = "dark"; // day | dark | color | neon
        public string Accent { get; set; } = "sapphire"; // sapphire | cyan | violet | emerald | amber | rose
        public int ReadingModeIndex { get; set; } = 0;
        public string CustomBgHex { get; set; } = "#101826";
        public string CustomTextHex { get; set; } = "#E6EDF7";
        public double Brightness { get; set; } = 1.0;
        public double Contrast { get; set; } = 1.0;
        public double InversionIntensity { get; set; } = 1.0;
        public double ColorIntensity { get; set; } = 1.0;
        public double Zoom { get; set; } = 1.0;
        public string FitMode { get; set; } = "fitWidth"; // fitWidth | fitPage | manual
        public string PageLayout { get; set; } = "single"; // single | double
        public string ScrollMode { get; set; } = "pageLock"; // pageLock | continuous
        public int ScrollSpeed { get; set; } = 3;
        public double PageMargin { get; set; } = 28;
        public double ColumnWidth { get; set; } = 820;
        public double TextFontSize { get; set; } = 17;
        public bool AutoSavePosition { get; set; } = true;
        public bool TranslateConsentGranted { get; set; } = false;
    }

    public sealed class PersistedAppState
    {
        public AppSettings Settings { get; set; } = new AppSettings();
        public List<SavedBookMeta> Books { get; set; } = new List<SavedBookMeta>();
        public List<string> WatchedFolders { get; set; } = new List<string>();
        public List<BookmarkEntry> Bookmarks { get; set; } = new List<BookmarkEntry>();
        public List<HistoryEntry> History { get; set; } = new List<HistoryEntry>();
    }

    public static class StorageService
    {
        private static readonly string AppDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StudyZone");

        private static readonly string StatePath = Path.Combine(AppDir, "state.json");

        public static PersistedAppState Load()
        {
            try
            {
                if (!File.Exists(StatePath)) return new PersistedAppState();
                string json = File.ReadAllText(StatePath);
                PersistedAppState state = JsonSerializer.Deserialize<PersistedAppState>(json);
                return state ?? new PersistedAppState();
            }
            catch
            {
                return new PersistedAppState();
            }
        }

        public static void Save(PersistedAppState state)
        {
            try
            {
                Directory.CreateDirectory(AppDir);
                JsonSerializerOptions opts = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(state, opts);
                File.WriteAllText(StatePath, json);
            }
            catch
            {
                // Ignore disk write issues gracefully
            }
        }
    }
}
