using System;
using System.IO;

namespace UndertaleCorruptor;

public static class AppPaths
{
    private const string AppName = "UndertaleCorruptor";

    /// <summary>設定ファイル用（Linux: XDG_CONFIG_HOME / ~/.config）</summary>
    public static string ConfigDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        AppName);

    /// <summary>永続データ用（原本バックアップ・履歴ログ。Linux: XDG_DATA_HOME / ~/.local/share）</summary>
    public static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        AppName);

    public static string BackupDir => Path.Combine(DataDir, "original");
    public static string HistoryLogPath => Path.Combine(DataDir, "history.log");

    /// <summary>消えてよい一時生成物用（Linux: XDG_CACHE_HOME / ~/.cache）</summary>
    public static string CacheDir
    {
        get
        {
            if (OperatingSystem.IsLinux())
            {
                string? xdgCache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
                if (!string.IsNullOrEmpty(xdgCache) && Path.IsPathRooted(xdgCache))
                    return Path.Combine(xdgCache, AppName);

                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return Path.Combine(home, ".cache", AppName);
            }

            return Path.Combine(DataDir, "cache");
        }
    }
}
