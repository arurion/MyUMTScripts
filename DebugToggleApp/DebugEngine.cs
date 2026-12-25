using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UndertaleModLib;
using UndertaleModLib.Compiler;

namespace UndertaleCorruptor
{
    internal static class DebugEngine
    {
        // 原本コピーを ~/.cache/UndertaleCorruptor/original/ に保持する（CorruptorAppと共通）
        public static string EnsureOriginalBackup(string inputPath)
        {
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "UndertaleCorruptor");
            string backupDir = Path.Combine(cacheDir, "original");
            Directory.CreateDirectory(backupDir);

            string inputFull = Path.GetFullPath(inputPath);
            string inputHash;
            using (var fs = File.OpenRead(inputFull))
                inputHash = Convert.ToHexString(SHA256.HashData(fs));

            foreach (string existing in Directory.GetFiles(backupDir, "*.win"))
            {
                if (string.Equals(Path.GetFullPath(existing), inputFull, StringComparison.OrdinalIgnoreCase))
                    return existing;
                using var fs = File.OpenRead(existing);
                if (Convert.ToHexString(SHA256.HashData(fs)) == inputHash)
                    return existing;
            }

            string baseName = Path.GetFileNameWithoutExtension(inputFull);
            string backupPath = Path.Combine(backupDir, baseName + "_original.win");
            if (File.Exists(backupPath))
                backupPath = Path.Combine(backupDir, $"{baseName}_original_{DateTime.Now:yyyyMMdd_HHmmss}.win");

            File.Copy(inputFull, backupPath, overwrite: false);
            File.WriteAllText(backupPath + ".txt",
                $"source={inputFull}\nsha256={inputHash}\nbacked_up_at={DateTime.Now:yyyy-MM-ddTHH:mm:sszzz}\n");
            return backupPath;
        }

        // 戻り値は (原本バックアップのパス, 書き換え対象コード数)
        public static (string backupPath, int queued) Apply(string inputPath, string outputPath, IReadOnlyCollection<string> targets)
        {
            if (string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("入力ファイルと出力先が同じです。原本を上書きしないため中止します。");
            if (targets.Count == 0)
                throw new InvalidOperationException("有効化するデバッグ機能が選択されていません。");

            string backupPath = EnsureOriginalBackup(inputPath);

            using var fs = File.OpenRead(inputPath);
            var data = UndertaleIO.Read(fs);

            var importGroup = new CodeImportGroup(data) { ThrowOnNoOpFindReplace = false };
            int queued = 0;
            foreach (string target in targets.Distinct())
            {
                if (target.StartsWith("PREFIX:"))
                {
                    string prefix = target.Substring("PREFIX:".Length);
                    foreach (var code in data.Code.Where(c => c.Name != null && c.Name.Content.StartsWith(prefix)))
                    {
                        importGroup.QueueFindReplace(code, "if (global.debug == 1)", "if (true)");
                        queued++;
                    }
                }
                else
                {
                    var code = data.Code.ByName(target);
                    if (code != null)
                    {
                        importGroup.QueueFindReplace(code, "if (global.debug == 1)", "if (true)");
                        queued++;
                    }
                }
            }
            if (queued == 0)
                throw new InvalidOperationException("対象のコードが見つかりませんでした。");
            importGroup.Import();

            string? outDir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            using var outFs = File.Create(outputPath);
            UndertaleIO.Write(outFs, data);
            return (backupPath, queued);
        }
    }


    internal static class Cli
    {
        public static bool IsCliInvocation(string[] args) =>
            args.Any(a => a == "-h" || a.StartsWith("--", StringComparison.Ordinal));

        private static void PrintUsage()
        {
            Console.WriteLine("DebugToggleApp CLI (GUIなし生成)");
            Console.WriteLine();
            Console.WriteLine("使い方:");
            Console.WriteLine("  DebugToggleApp --input data_original.win --output data.win --debug 0,5,12 [--force]");
            Console.WriteLine("  DebugToggleApp --input data_original.win --output data.win --debug-all [--force]");
            Console.WriteLine("  DebugToggleApp --list-debug");
            Console.WriteLine();
            Console.WriteLine("入力と出力が同じパスなら中止します。既存の出力は --force なしでは上書きしません。");
            Console.WriteLine("生成前に原本バックアップを ~/.cache/UndertaleCorruptor/original/ に保持します。");
        }

        public static int Run(string[] args)
        {
            string? input = null, output = null;
            bool force = false;
            var targets = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                string? NextValue()
                {
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine($"エラー: {arg} に値がありません。");
                        return null;
                    }
                    return args[++i];
                }

                switch (arg)
                {
                    case "-h":
                    case "--help":
                        PrintUsage();
                        return 0;
                    case "--list-debug":
                        for (int d = 0; d < DebugCatalog.Entries.Length; d++)
                            Console.WriteLine($"{d}: [{string.Join(" / ", DebugCatalog.Entries[d].CategoryPath)}] {DebugCatalog.Entries[d].Label}");
                        return 0;
                    case "--debug-all":
                        foreach (var entry in DebugCatalog.Entries) targets.AddRange(entry.Targets);
                        break;
                    case "--debug":
                    {
                        string? value = NextValue(); if (value == null) return 2;
                        foreach (string raw in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        {
                            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                                || index < 0 || index >= DebugCatalog.Entries.Length)
                            { Console.Error.WriteLine($"エラー: デバッグ項目番号が不正です: {raw}（--list-debug参照）"); return 2; }
                            targets.AddRange(DebugCatalog.Entries[index].Targets);
                        }
                        break;
                    }
                    case "--input":
                        input = NextValue(); if (input == null) return 2;
                        break;
                    case "--output":
                        output = NextValue(); if (output == null) return 2;
                        break;
                    case "--force":
                        force = true;
                        break;
                    default:
                        Console.Error.WriteLine($"エラー: 不明な引数: {arg}");
                        PrintUsage();
                        return 2;
                }
            }

            if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
            {
                Console.Error.WriteLine("エラー: --input と --output が必要です。");
                PrintUsage();
                return 2;
            }
            if (!File.Exists(input))
            {
                Console.Error.WriteLine($"エラー: 入力ファイルが見つかりません: {input}");
                return 1;
            }
            if (File.Exists(output) && !force)
            {
                Console.Error.WriteLine($"エラー: 出力が既にあります（上書きは --force）: {output}");
                return 1;
            }
            if (targets.Count == 0)
            {
                Console.Error.WriteLine("エラー: --debug か --debug-all で有効化する機能を指定してください。");
                return 2;
            }

            try
            {
                var (backupPath, queued) = DebugEngine.Apply(input, output, targets);
                Console.WriteLine($"原本バックアップ: {backupPath}");
                Console.WriteLine($"書き換え対象コード: {queued}件");
                Console.WriteLine($"出力: {output} ({new FileInfo(output).Length:N0} bytes)");

                using var fs = File.OpenRead(output);
                var data = UndertaleIO.Read(fs);
                Console.WriteLine($"検証OK: 再読み込み成功 (Sprites {data.Sprites.Count}, Sounds {data.Sounds.Count}, Rooms {data.Rooms.Count}, Code {data.Code.Count})");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("エラー: " + ex.Message);
                return 1;
            }
        }
    }

}
