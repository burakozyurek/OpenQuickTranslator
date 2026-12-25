using System;
using System.IO;
using System.Web.Script.Serialization;

namespace QuickTranslateTR
{
    public sealed class LlmSettings
    {
        public string Provider { get; set; }
        public string ApiKey { get; set; }
        public string Model { get; set; }
        public string CustomEndpoint { get; set; }
        public bool SendOriginalText { get; set; }
        public bool TranslateExplanation { get; set; }
        public bool HideTrayIcon { get; set; }
        public bool ShowStartupNotification { get; set; }

        public LlmSettings()
        {
            Provider = "Gemini";
            ApiKey = string.Empty;
            Model = GetDefaultModel("Gemini");
            CustomEndpoint = string.Empty;
            SendOriginalText = true;
            TranslateExplanation = true;
            HideTrayIcon = false;
            ShowStartupNotification = true;
        }

        public static string GetDefaultModel(string provider)
        {
            if (string.Equals(provider, "OpenAI", StringComparison.OrdinalIgnoreCase))
                return "gpt-4o-mini";
            if (string.Equals(provider, "Anthropic", StringComparison.OrdinalIgnoreCase))
                return "claude-3-5-haiku-latest";
            if (string.Equals(provider, "OpenAI-Compatible", StringComparison.OrdinalIgnoreCase))
                return "gpt-4o-mini";
            return "gemini-2.5-flash";
        }

        public static string SettingsDirectoryPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "QuickTranslateTR");
            }
        }

        public static string SettingsFilePath
        {
            get
            {
                return Path.Combine(SettingsDirectoryPath, "settings.json");
            }
        }

        public bool HasApiKey
        {
            get { return !string.IsNullOrWhiteSpace(ApiKey); }
        }

        public static LlmSettings Load()
        {
            try
            {
                string path = SettingsFilePath;
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var serializer = new JavaScriptSerializer();
                    var loaded = serializer.Deserialize<LlmSettings>(json);
                    if (loaded != null)
                    {
                        if (string.IsNullOrWhiteSpace(loaded.Provider)) loaded.Provider = "Gemini";
                        if (string.IsNullOrWhiteSpace(loaded.Model)) loaded.Model = GetDefaultModel(loaded.Provider);
                        return loaded;
                    }
                }
            }
            catch
            {
                // Fall back to defaults / environment variables
            }

            var settings = new LlmSettings();

            // Convenience fallback: pick up standard environment variables if present
            string geminiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            string openaiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            string anthropicKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");

            if (!string.IsNullOrWhiteSpace(geminiKey))
            {
                settings.Provider = "Gemini";
                settings.ApiKey = geminiKey.Trim();
                settings.Model = GetDefaultModel("Gemini");
            }
            else if (!string.IsNullOrWhiteSpace(openaiKey))
            {
                settings.Provider = "OpenAI";
                settings.ApiKey = openaiKey.Trim();
                settings.Model = GetDefaultModel("OpenAI");
            }
            else if (!string.IsNullOrWhiteSpace(anthropicKey))
            {
                settings.Provider = "Anthropic";
                settings.ApiKey = anthropicKey.Trim();
                settings.Model = GetDefaultModel("Anthropic");
            }

            return settings;
        }

        public void Save()
        {
            string path = SettingsFilePath;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var serializer = new JavaScriptSerializer();
            string json = serializer.Serialize(this);
            File.WriteAllText(path, json);
        }
    }
}
