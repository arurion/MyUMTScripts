using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace UndertaleCorruptor;

public static class AtomicFile
{
    private static string MakeTempPath(string targetPath)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(targetPath))
                     ?? throw new InvalidOperationException($"保存先ディレクトリを取得できません: {targetPath}");
        string name = Path.GetFileName(targetPath);
        return Path.Combine(dir, $".{name}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp");
    }

    public static void WriteWithStream(string targetPath, Action<FileStream> writer, bool overwrite = true)
    {
        string full = Path.GetFullPath(targetPath);
        string dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);

        if (!overwrite && File.Exists(full))
            throw new IOException($"ファイルが既に存在します: {full}");

        string tmp = MakeTempPath(full);
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                writer(fs);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, full, overwrite: overwrite);
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }
    }

    public static void WriteAllText(string targetPath, string content, bool overwrite = true)
    {
        byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content);
        WriteWithStream(targetPath, fs => fs.Write(bytes, 0, bytes.Length), overwrite);
    }

    public static void Copy(string sourcePath, string destPath, bool overwrite = true)
    {
        WriteWithStream(destPath, dst =>
        {
            using var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            src.CopyTo(dst);
        }, overwrite);
    }

    public static bool AreSamePath(string pathA, string pathB)
    {
        string fullA = ResolvePath(pathA);
        string fullB = ResolvePath(pathB);
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return string.Equals(fullA, fullB, comparison);
    }

    private static string ResolvePath(string path)
    {
        string full = Path.GetFullPath(path);
        try
        {
            var fi = new FileInfo(full);
            if (fi.LinkTarget != null)
            {
                var target = fi.ResolveLinkTarget(returnFinalTarget: true);
                if (target != null) return Path.GetFullPath(target.FullName);
            }

            string? cur = Path.GetDirectoryName(full);
            string fileName = Path.GetFileName(full);
            if (!string.IsNullOrEmpty(cur))
            {
                var suffix = new Stack<string>();
                suffix.Push(fileName);
                while (!string.IsNullOrEmpty(cur))
                {
                    if (Directory.Exists(cur))
                    {
                        var di = new DirectoryInfo(cur);
                        var targetDir = di.ResolveLinkTarget(returnFinalTarget: true);
                        string baseDir = targetDir != null ? Path.GetFullPath(targetDir.FullName) : di.FullName;
                        while (suffix.Count > 0) baseDir = Path.Combine(baseDir, suffix.Pop());
                        return Path.GetFullPath(baseDir);
                    }
                    string? parent = Path.GetDirectoryName(cur);
                    if (parent == cur) break;
                    suffix.Push(Path.GetFileName(cur));
                    cur = parent;
                }
            }
        }
        catch
        {
            // シンボリックリンク解決不可時はフルパス比較へフォールバック
        }
        return full;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AtomicFile] 一時ファイルの削除に失敗: {path} ({ex.Message})");
        }
    }
}
