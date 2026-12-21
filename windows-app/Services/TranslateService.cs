using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace StudyZone.Services
{
    /// <summary>
    /// Strictly opt-in online translation helper. Never sends network traffic unless
    /// the user explicitly grants consent and clicks Translate.
    /// </summary>
    public static class TranslateService
    {
        private static readonly HttpClient Client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        public static async Task<(bool Ok, string Result, string DetectedLang)> TranslateAsync(
            string text,
            string targetLang = "bn",
            string sourceLang = "auto")
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return (false, "No text selected or available on this page.", "");
            }

            string trimmed = text.Trim();
            if (trimmed.Length > 4500) trimmed = trimmed.Substring(0, 4500);

            try
            {
                string url =
                    "https://translate.googleapis.com/translate_a/single?client=gtx&sl=" +
                    Uri.EscapeDataString(string.IsNullOrWhiteSpace(sourceLang) ? "auto" : sourceLang) +
                    "&tl=" +
                    Uri.EscapeDataString(string.IsNullOrWhiteSpace(targetLang) ? "bn" : targetLang) +
                    "&dt=t&q=" +
                    Uri.EscapeDataString(trimmed);

                string json = await Client.GetStringAsync(url);
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
                    {
                        return (false, "Unexpected response from translation service.", "");
                    }

                    JsonElement segments = doc.RootElement[0];
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    foreach (JsonElement seg in segments.EnumerateArray())
                    {
                        if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                        {
                            sb.Append(seg[0].GetString());
                        }
                    }

                    string detected = doc.RootElement.GetArrayLength() > 2 && doc.RootElement[2].ValueKind == JsonValueKind.String
                        ? doc.RootElement[2].GetString()
                        : sourceLang;

                    return (true, sb.ToString(), detected);
                }
            }
            catch (Exception ex)
            {
                return (false, "Translation unavailable offline (" + ex.Message + ").", "");
            }
        }
    }
}
