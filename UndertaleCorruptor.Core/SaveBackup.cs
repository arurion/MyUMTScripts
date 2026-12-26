using System;
using System.IO;

namespace UndertaleCorruptor;

/// <summary>
/// UNDERTALEのセーブデータ（%LOCALAPPDATA%\UNDERTALE 等）を
/// データフォルダの save-backups/日時/ へ丸ごとコピーする。
/// 元のセーブには一切触らない。
/// </summary>
public static class SaveBackup
{
    public static string BackupRootDir => Path.Combine(AppPaths.DataDir, "save-backups");

    /// <summary>OSごとのセーブフォルダ候補。最初に存在したものを返す。無ければ null。</summary>
    public static string? FindSaveDir()
    {
        foreach (string candidate in Candidates())
        {
            if (Directory.Exists(candidate))
                return candidate;
        }
        return null;
    }

    private static string[] Candidates()
    {
        string localAppData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        string appData = Environment.GetFolderPath(
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        return new[]
        {
            // Windows: %LOCALAPPDATA%\UNDERTALE
            Path.Combine(localAppData, "UNDERTALE"),
            // Linux (GameMaker): ~/.config/UNDERTALE
            Path.Combine(appData, "UNDERTALE"),
            Path.Combine(home, ".config", "UNDERTALE"),
        };
    }

    /// <summary>バックアップを実行し、作成したフォルダとコピーしたファイル数を返す。</summary>
    public static (string destDir, int fileCount) Backup()
    {
        string? saveDir = FindSaveDir()
            ?? throw new DirectoryNotFoundException(
                "UNDERTALEのセーブフォルダが見つかりませんでした。");

        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string destDir = Path.Combine(BackupRootDir, stamp);
        // 同じ秒に連打された場合は連番を付ける
        for (int i = 2; Directory.Exists(destDir); i++)
            destDir = Path.Combine(BackupRootDir, $"{stamp}-{i}");
        Directory.CreateDirectory(destDir);

        int count = 0;
        foreach (string src in Directory.EnumerateFiles(saveDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(saveDir, src);
            string dest = Path.Combine(destDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(src, dest, overwrite: false);
            count++;
        }
        return (destDir, count);
    }
}
