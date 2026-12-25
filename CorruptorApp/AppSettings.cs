using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UndertaleCorruptor
{
    public sealed class AppSettings
    {
        public string LastInputWin { get; set; } = "";
        public string ProductionOutputBaseDir { get; set; } = "";
        public string RunnerPath { get; set; } = "";
        public bool UseBox64 { get; set; } = false;
        public string Box64Path { get; set; } = "box64";

        private static string SettingsDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "UndertaleCorruptor");

        private static string SettingsPath => Path.Combine(SettingsDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    var loaded = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings);
                    if (loaded != null) return loaded;
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                string json = JsonSerializer.Serialize(this, AppSettingsJsonContext.Default.AppSettings);
                File.WriteAllText(SettingsPath, json);
            }
            catch { }
        }
    }

    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(AppSettings))]
    internal sealed partial class AppSettingsJsonContext : JsonSerializerContext
    {
    }
}
