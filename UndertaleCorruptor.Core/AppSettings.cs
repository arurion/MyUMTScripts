using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UndertaleCorruptor;

public sealed class AppSettings
{
    public string LastInputWin { get; set; } = "";
    public string ProductionOutputBaseDir { get; set; } = "";
    public string RunnerPath { get; set; } = "";
    public bool UseBox64 { get; set; } = false;
    public string Box64Path { get; set; } = "box64";

    public static string SettingsPath => Path.Combine(AppPaths.ConfigDir, "settings.json");

    public static AppSettings Load()
    {
        if (!File.Exists(SettingsPath))
            return new AppSettings();

        try
        {
            using var fs = File.OpenRead(SettingsPath);
            return JsonSerializer.Deserialize(fs, AppSettingsJsonContext.Default.AppSettings)
                   ?? new AppSettings();
        }
        catch (JsonException ex)
        {
            TryBackupBrokenFile();
            Console.Error.WriteLine($"[AppSettings] 設定JSONが壊れていたため退避し初期化しました: {ex.Message}");
            return new AppSettings();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AppSettings] 設定の読み込みに失敗しました: {ex.Message}");
            return new AppSettings();
        }
    }

    public bool Save(out string? error)
    {
        error = null;
        try
        {
            AtomicFile.WriteWithStream(
                SettingsPath,
                fs => JsonSerializer.Serialize(fs, this, AppSettingsJsonContext.Default.AppSettings),
                overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Console.Error.WriteLine($"[AppSettings] 設定の保存に失敗しました: {ex.Message}");
            return false;
        }
    }

    private static void TryBackupBrokenFile()
    {
        try
        {
            string broken = $"{SettingsPath}.broken-{DateTime.Now:yyyyMMdd_HHmmss}-{Guid.NewGuid().ToString("N")[..6]}";
            File.Move(SettingsPath, broken, overwrite: false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AppSettings] 破損設定ファイルの退避に失敗: {ex.Message}");
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext
{
}
