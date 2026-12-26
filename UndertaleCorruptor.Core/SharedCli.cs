using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace UndertaleCorruptor;

/// <summary>2 アプリ共通 CLI。安定 ID 指定、--debug 単独可。</summary>
public static class SharedCli
{
    public static bool IsCliInvocation(string[] args) =>
        args.Length > 0 && (args[0] == "-h" || args[0].StartsWith("--", StringComparison.Ordinal));

    public static int RunCorruptor(string[] args) => RunCore(args, debugOnly: false, appName: "CorruptorApp");
    public static int RunDebugToggle(string[] args) => RunCore(args, debugOnly: true, appName: "DebugToggleApp");

    private static string? CanonicalTag(string tag) =>
        CorruptorEngine.AllTags.FirstOrDefault(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> SplitCsv(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static void PrintUsage(bool debugOnly)
    {
        if (debugOnly)
        {
            Console.WriteLine("DebugToggleApp CLI");
            Console.WriteLine("  DebugToggleApp --input in.win --output out.win --debug <id1,id2> [--force] [--no-verify] [--no-settings]");
            Console.WriteLine("  DebugToggleApp --input in.win --output out.win --debug-all [--force]");
            Console.WriteLine("  DebugToggleApp --list-debug");
        }
        else
        {
            Console.WriteLine("CorruptorApp CLI");
            Console.WriteLine("  CorruptorApp --input in.win --output out.win [--seed 0] [--power 0.6]");
            Console.WriteLine("               [--only Tag1,Tag2] [--disable Tag3] [--power-for Tag1=0.8]");
            Console.WriteLine("               [--debug id1,id2 | --debug-all] [--force] [--no-verify] [--no-settings]");
            Console.WriteLine("  CorruptorApp --list-options");
            Console.WriteLine("  CorruptorApp --list-debug");
            Console.WriteLine("※ --only なし時は既定13項目のみ有効（戦闘・物理系4項目は --only / --power-for で明示指定時のみ）。");
            Console.WriteLine("※ --only 指定時は --power-for で別項目を指定するとエラーになります。");
            Console.WriteLine("※ --debug だけではコラプトも実行されます。デバッグのみ適用するには --debug-only を付けてください。");
            Console.WriteLine("※ --only 指定時は、指定しなかった項目（ProtectFrisk 含む）は無効になります。");
        }
    }

    private static int RunCore(string[] args, bool debugOnly, string appName)
    {
        string? input = null, output = null;
        int seed = 0;
        float basePower = 0.6f;
        bool force = false, verify = true, writeSettings = true;
        HashSet<string>? only = null;
        var disabled = new HashSet<string>(StringComparer.Ordinal);
        var powerFor = new Dictionary<string, float>(StringComparer.Ordinal);
        var debugIds = new List<string>();
        bool debugOnlyFlag = false;

        string? NextValue(ref int i, string option)
        {
            if (i + 1 >= args.Length)
            {
                Console.Error.WriteLine($"エラー: {option} に値がありません。");
                return null;
            }
            return args[++i];
        }

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "-h":
                case "--help":
                    PrintUsage(debugOnly);
                    return 0;

                case "--list-options" when !debugOnly:
                    foreach (string tag in CorruptorEngine.AllTags) Console.WriteLine(tag);
                    return 0;

                case "--list-debug":
                    foreach (var entry in DebugCatalog.Entries)
                        Console.WriteLine($"{entry.Id}\t[{string.Join(" / ", entry.CategoryPath)}] {entry.Label}");
                    return 0;

                case "--input":
                    input = NextValue(ref i, arg); if (input == null) return 2;
                    break;

                case "--output":
                    output = NextValue(ref i, arg); if (output == null) return 2;
                    break;

                case "--debug-only" when !debugOnly:
                    debugOnlyFlag = true;
                    break;
                case "--debug-all":
                    debugIds.AddRange(DebugCatalog.Entries.Select(e => e.Id));
                    break;

                case "--debug":
                {
                    string? value = NextValue(ref i, arg); if (value == null) return 2;
                    foreach (string id in SplitCsv(value))
                    {
                        if (!DebugCatalog.TryGetById(id, out _))
                        {
                            Console.Error.WriteLine($"エラー: 不明なデバッグIDです: {id}（--list-debug 参照）");
                            return 2;
                        }
                        debugIds.Add(id);
                    }
                    break;
                }

                case "--seed" when !debugOnly:
                {
                    string? value = NextValue(ref i, arg); if (value == null) return 2;
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                    {
                        Console.Error.WriteLine($"エラー: Seed が整数ではありません: {value}");
                        return 2;
                    }
                    break;
                }

                case "--power" when !debugOnly:
                {
                    string? value = NextValue(ref i, arg); if (value == null) return 2;
                    if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out basePower)
                        || basePower < 0f || basePower > 1f)
                    {
                        Console.Error.WriteLine($"エラー: Power は 0〜1 で指定してください: {value}");
                        return 2;
                    }
                    break;
                }

                case "--only" when !debugOnly:
                {
                    string? value = NextValue(ref i, arg); if (value == null) return 2;
                    only ??= new HashSet<string>(StringComparer.Ordinal);
                    foreach (string raw in SplitCsv(value))
                    {
                        string? tag = CanonicalTag(raw);
                        if (tag == null) { Console.Error.WriteLine($"エラー: 不明な項目: {raw}"); return 2; }
                        only.Add(tag);
                    }
                    break;
                }

                case "--disable" when !debugOnly:
                {
                    string? value = NextValue(ref i, arg); if (value == null) return 2;
                    foreach (string raw in SplitCsv(value))
                    {
                        string? tag = CanonicalTag(raw);
                        if (tag == null) { Console.Error.WriteLine($"エラー: 不明な項目: {raw}"); return 2; }
                        disabled.Add(tag);
                    }
                    break;
                }

                case "--power-for" when !debugOnly:
                {
                    string? value = NextValue(ref i, arg); if (value == null) return 2;
                    string[] parts = value.Split('=', 2);
                    string? pTag = parts.Length == 2 ? CanonicalTag(parts[0].Trim()) : null;
                    if (pTag == null || pTag == "ProtectFrisk"
                        || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float p)
                        || p < 0f || p > 1f)
                    {
                        Console.Error.WriteLine($"エラー: --power-for は 項目=0〜1 の形式で指定してください: {value}");
                        return 2;
                    }
                    powerFor[pTag] = p;
                    break;
                }

                case "--force": force = true; break;
                case "--no-verify": verify = false; break;
                case "--no-settings": writeSettings = false; break;
                default:
                    Console.Error.WriteLine($"エラー: 不明な引数: {arg}");
                    PrintUsage(debugOnly);
                    return 2;
            }
        }

        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("エラー: --input と --output が必要です。");
            PrintUsage(debugOnly);
            return 2;
        }
        if (!File.Exists(input))
        {
            Console.Error.WriteLine($"エラー: 入力ファイルが見つかりません: {input}");
            return 1;
        }
        if (AtomicFile.AreSamePath(input, output))
        {
            Console.Error.WriteLine("エラー: 入力と出力が同じです。原本を上書きしないため中止します。");
            return 2;
        }
        if (File.Exists(output) && !force)
        {
            Console.Error.WriteLine($"エラー: 出力が既にあります（上書きは --force）: {output}");
            return 1;
        }

        var powers = new Dictionary<string, float>(StringComparer.Ordinal);
        if (!debugOnly && !debugOnlyFlag)
        {
            if (only != null)
            {
                var conflicts = powerFor.Keys.Where(k => !only.Contains(k)).ToList();
                if (conflicts.Count > 0)
                {
                    Console.Error.WriteLine($"エラー: --power-for に --only 外の項目が含まれています: {string.Join(", ", conflicts)}");
                    return 2;
                }
            }

            // --only なし時は既定13項目のみ。戦闘・物理系は --only / --power-for 明示時のみ追加
            IEnumerable<string> baseTags = only != null
                ? CorruptorEngine.AllTags.Where(only.Contains)
                : CorruptorEngine.DefaultTags.Concat(powerFor.Keys.Where(k => !CorruptorEngine.DefaultTags.Contains(k)));

            foreach (string tag in baseTags.Distinct(StringComparer.Ordinal))
            {
                if (disabled.Contains(tag)) continue;
                powers[tag] = tag == "ProtectFrisk"
                    ? 1.0f
                    : (powerFor.TryGetValue(tag, out float p) ? p : basePower);
            }
        }

        var distinctDebug = debugIds.Distinct(StringComparer.Ordinal).ToList();
        if (powers.Count == 0 && distinctDebug.Count == 0)
        {
            Console.Error.WriteLine("エラー: 有効な項目がありません。");
            return 2;
        }

        try
        {
            Console.WriteLine($"実行中: {appName} / Seed {seed}, コラプト {powers.Count}件, デバッグ {distinctDebug.Count}件");
            var res = CorruptorEngine.Generate(input, output, seed, powers, distinctDebug, verifyAfterWrite: verify);

            var allWarnings = new List<string>(res.Warnings);
            var record = new RunRecord(appName, input, output, seed, basePower, powers, distinctDebug, allWarnings);
            record.SaveHistoryAndSidecar(writeSettings, allWarnings);

            Console.WriteLine($"原本バックアップ: {res.BackupPath}");
            if (res.TextResult != null)
                Console.WriteLine($"テキスト置換: {res.TextResult.ValuesModified}件 ({res.TextResult.PoolsShuffled}プール)");
            if (res.BattleGroupsShuffled > 0 || res.MonsterStatsShuffled > 0 || res.BulletPhysicsModified > 0 || res.HeartPhysicsModified)
                Console.WriteLine($"戦闘・物理: 編成{res.BattleGroupsShuffled}件 / ステータス{res.MonsterStatsShuffled}件 / 弾幕定数{res.BulletPhysicsModified}箇所 / ソウル物理{(res.HeartPhysicsModified ? "変更" : "変更なし")}");
            if (distinctDebug.Count > 0)
                Console.WriteLine($"デバッグ有効化: {res.DebugResult.PatchedEntries}項目 / {res.DebugResult.PatchedBlocks}ブロック");
            if (res.VerifySummary != null)
                Console.WriteLine($"検証OK: {res.VerifySummary}");
            foreach (string w in allWarnings)
                Console.Error.WriteLine($"警告: {w}");
            Console.WriteLine($"出力: {output} ({new FileInfo(output).Length:N0} bytes)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("エラー: " + ex.Message);
            return 1;
        }
    }
}
