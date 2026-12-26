using System;
using System.IO;
using System.Security.Cryptography;
using System.Linq;

namespace UndertaleCorruptor;

public static class BackupManager
{
    public static string EnsureOriginalBackup(string inputPath)
    {
        string backupDir = AppPaths.BackupDir;
        Directory.CreateDirectory(backupDir);

        string inputFull = Path.GetFullPath(inputPath);
        long inputSize = new FileInfo(inputFull).Length;
        string inputHash = ComputeSha256(inputFull);
        string shortHash = inputHash[..8];

        // 既存バックアップはファイルサイズ一致したものだけハッシュ比較する
        foreach (string existing in Directory.EnumerateFiles(backupDir).Where(p => p.EndsWith(".win", StringComparison.OrdinalIgnoreCase)))
        {
            if (AtomicFile.AreSamePath(existing, inputFull))
                return existing;

            if (new FileInfo(existing).Length != inputSize)
                continue;

            if (string.Equals(ComputeSha256(existing), inputHash, StringComparison.OrdinalIgnoreCase))
                return existing;
        }

        string baseName = Path.GetFileNameWithoutExtension(inputFull);
        string backupPath = Path.Combine(backupDir, $"{baseName}_{shortHash}_original.win");
        if (!File.Exists(backupPath))
        {
            AtomicFile.Copy(inputFull, backupPath, overwrite: false);
        }

        string metaPath = backupPath + ".txt";
        if (!File.Exists(metaPath))
        {
            AtomicFile.WriteAllText(
                metaPath,
                $"source={inputFull}\nsha256={inputHash}\nsize={inputSize}\nbacked_up_at={DateTime.Now:yyyy-MM-ddTHH:mm:sszzz}\n",
                overwrite: false);
        }

        return backupPath;
    }

    private static string ComputeSha256(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(fs));
    }
}
