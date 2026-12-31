namespace StashUtility.Utils
{
    using System;
    using System.IO;
    using System.IO.Compression;
    using System.Text;
    using ImGuiNET;
    using Newtonsoft.Json;

    public static class FilterShareHelper
    {
        public static void ExportToClipboard<T>(string tag, T data)
        {
            string json = JsonConvert.SerializeObject(data);
            byte[] rawBytes = Encoding.UTF8.GetBytes(json);

            using var ms = new MemoryStream();
            using (var gzip = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                gzip.Write(rawBytes, 0, rawBytes.Length);
            }

            string b64 = Convert.ToBase64String(ms.ToArray());
            ImGui.SetClipboardText($"SU1:{tag}:{b64}");
        }

        public static bool TryImportFromClipboard<T>(string expectedTag, out T result, out string error)
        {
            result = default;
            error = string.Empty;

            string text;
            try
            {
                text = ImGui.GetClipboardText();
            }
            catch (Exception ex)
            {
                error = $"Clipboard read failed: {ex.Message}";
                return false;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                error = "Clipboard is empty.";
                return false;
            }

            text = text.Trim();
            string prefix = $"SU1:{expectedTag}:";
            if (!text.StartsWith(prefix, StringComparison.Ordinal))
            {
                error = $"Invalid format (expected {expectedTag} filter code).";
                return false;
            }

            string b64 = text.Substring(prefix.Length);
            try
            {
                byte[] compressed = Convert.FromBase64String(b64);
                using var inMs = new MemoryStream(compressed);
                using var gzip = new GZipStream(inMs, CompressionMode.Decompress);
                using var outMs = new MemoryStream();
                gzip.CopyTo(outMs);
                string json = Encoding.UTF8.GetString(outMs.ToArray());

                result = JsonConvert.DeserializeObject<T>(json);
                if (result == null)
                {
                    error = "Imported data was empty.";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = $"Decode failed: {ex.Message}";
                return false;
            }
        }
    }
}
