using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Models;

namespace UndertaleCorruptor
{
    internal static class CorruptorEngine
    {
        public static readonly string[] AllTags =
        {
            "ShuffleSprites", "ProtectFrisk", "ShuffleBackgrounds",
            "ShuffleBGM", "ShuffleSE", "ShuffleAudioMixed",
            "ShuffleDialogs", "ShuffleFonts",
            "ShuffleEvents", "ShufflePaths",
            "CorruptObjSprite", "CorruptObjScale", "CorruptRoomBG"
        };

    private static bool IsProtected(string name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        name = name.ToLower();

        if (name.StartsWith("obj_base_writer") || name.StartsWith("obj_writer") || name.Contains("writer") ||
            name.StartsWith("obj_dialoguer") || name.StartsWith("obj_choicer") || name.StartsWith("obj_face") ||
            name.Contains("controller") || name.Contains("encounter") || name.Contains("fader") ||
            name.Contains("mainchara") || name.Contains("solid") || name.Contains("door") ||
            name.Contains("save") || name.Contains("system") || name.Contains("time") ||
            name.Contains("intro") || name.Contains("title") || name.Contains("menu") ||
            name.Contains("border") || name.Contains("battle") || name.Contains("shadow") ||
            name.Contains("gaster") || name.Contains("error") || name.Contains("music") ||
            name.Contains("heart") || name.Contains("parent") || name.Contains("attack") ||
            name.Contains("trigger") || name.Contains("cutscene") || name.Contains("marker") || name.Contains("event"))
        {
            return true;
        }
        return false;
    }

    private static void ShuffleOnlySelected<T>(IList<T> list, IList<int> selected, Action<int, int> swapFunc, Random rnd)
    {
        int n = selected.Count;
        while (n > 1)
        {
            n--;
            int k = rnd.Next(n + 1);
            swapFunc(selected[n], selected[k]);
            int idx = selected[k];
            selected[k] = selected[n];
            selected[n] = idx;
        }
    }

    private static void SelectSome(IList<int> list, float amountToKeep, Random rnd)
    {
        int toRemove = (int)(list.Count * (1 - amountToKeep));
        for (int i = 0; i < toRemove; i++) list.RemoveAt(rnd.Next(list.Count));
    }

        // 入力 .win の原本コピーを cacheDir/original/ に保持する。
        // 既存バックアップと内容（SHA-256）が同じならそれを再利用し、
        // 異なる場合は上書きせず日時付きの別名で保存する。
        public static string EnsureOriginalBackup(string inputPath)
        {
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "UndertaleCorruptor");
            string backupDir = Path.Combine(cacheDir, "original");
            Directory.CreateDirectory(backupDir);

            string inputFull = Path.GetFullPath(inputPath);
            string inputHash;
            using (var fs = File.OpenRead(inputFull))
                inputHash = Convert.ToHexString(SHA256.HashData(fs));

            // 既存バックアップの中に同じ内容のものがあれば再利用する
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

        // 戻り値は保持した原本バックアップのパス
        public static string Generate(string inputPath, string outputPath, int seedValue,
            IReadOnlyDictionary<string, float> finalTargetPowers,
            IReadOnlyCollection<string>? debugTargets = null)
        {
        // 原本を上書きしない。GUI・CLIのどちらから呼ばれてもここで止める。
        if (string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("入力ファイルと出力先が同じです。原本を上書きしないため中止します。");

        // 生成前に原本のバックアップを保持する（同じ内容なら再コピーしない）
        string backupPath = EnsureOriginalBackup(inputPath);

        void ApplyOpt(string tag, out bool optFlag, out float powVal)
        {
            if (finalTargetPowers.ContainsKey(tag)) { optFlag = true; powVal = finalTargetPowers[tag]; }
            else { optFlag = false; powVal = 0f; }
        }

        ApplyOpt("ShuffleSprites", out bool optShuffleSprites, out float powShuffleSprites);
        bool optProtectFrisk = finalTargetPowers.ContainsKey("ProtectFrisk");
        ApplyOpt("ShuffleBackgrounds", out bool optShuffleBackgrounds, out float powShuffleBackgrounds);
        ApplyOpt("ShuffleBGM", out bool optShuffleBGM, out float powShuffleBGM);
        ApplyOpt("ShuffleSE", out bool optShuffleSE, out float powShuffleSE);
        ApplyOpt("ShuffleAudioMixed", out bool optShuffleAudioMixed, out float powShuffleAudioMixed);
        ApplyOpt("ShuffleDialogs", out bool optShuffleDialogs, out float powShuffleDialogs);
        ApplyOpt("ShuffleFonts", out bool optShuffleFonts, out float powShuffleFonts);
        ApplyOpt("ShuffleEvents", out bool optShuffleEvents, out float powShuffleEvents);
        ApplyOpt("ShufflePaths", out bool optShufflePaths, out float powShufflePaths);
        ApplyOpt("CorruptObjSprite", out bool optCorruptObjSprite, out float powCorruptObjSprite);
        ApplyOpt("CorruptObjScale", out bool optCorruptObjScale, out float powCorruptObjScale);
        ApplyOpt("CorruptRoomBG", out bool optCorruptRoomBG, out float powCorruptRoomBG);
            using var fs = File.OpenRead(inputPath);
            var Data = UndertaleIO.Read(fs);

            Random rng = new Random(seedValue);

            if (optShuffleSprites)
            {
                Dictionary<UndertaleSprite, UndertaleSprite> sprMap = new Dictionary<UndertaleSprite, UndertaleSprite>();
                var originalSprites = Data.Sprites.ToList();
                List<int> allSprites = new List<int>();

                for (int i = 0; i < Data.Sprites.Count; i++)
                {
                    if (optProtectFrisk && Data.Sprites[i].Name.Content.StartsWith("spr_mainchara")) continue;
                    allSprites.Add(i);
                }
                SelectSome(allSprites, powShuffleSprites, rng);
                ShuffleOnlySelected(allSprites, allSprites, (n, k) => { var v = Data.Sprites[k]; Data.Sprites[k] = Data.Sprites[n]; Data.Sprites[n] = v; }, rng);

                for (int i = 0; i < originalSprites.Count; i++) sprMap[originalSprites[i]] = Data.Sprites[i];

                foreach (var obj in Data.GameObjects)
                {
                    if (obj == null) continue;
                    if (obj.Sprite != null && sprMap.TryGetValue(obj.Sprite, out var newSpr))
                        obj.Sprite = newSpr;
                    if (obj.TextureMaskId != null && sprMap.TryGetValue(obj.TextureMaskId, out var newMask))
                        obj.TextureMaskId = newMask;
                }
            }

            if (optShuffleBackgrounds)
            {
                Dictionary<UndertaleBackground, UndertaleBackground> bgMap = new Dictionary<UndertaleBackground, UndertaleBackground>();
                var originalBackgrounds = Data.Backgrounds.ToList();
                List<int> allBackgrounds = new List<int>();

                for (int i = 0; i < Data.Backgrounds.Count; i++) allBackgrounds.Add(i);
                SelectSome(allBackgrounds, powShuffleBackgrounds, rng);
                ShuffleOnlySelected(allBackgrounds, allBackgrounds, (n, k) => { var v = Data.Backgrounds[k]; Data.Backgrounds[k] = Data.Backgrounds[n]; Data.Backgrounds[n] = v; }, rng);

                for (int i = 0; i < originalBackgrounds.Count; i++) bgMap[originalBackgrounds[i]] = Data.Backgrounds[i];

                foreach (var room in Data.Rooms)
                {
                    if (room == null) continue;
                    if (room.Backgrounds != null)
                    {
                        foreach (var bg in room.Backgrounds)
                        {
                            if (bg != null && bg.BackgroundDefinition != null && bgMap.TryGetValue(bg.BackgroundDefinition, out var newBg))
                                bg.BackgroundDefinition = newBg;
                        }
                    }
                    if (room.Tiles != null)
                    {
                        foreach (var tile in room.Tiles)
                        {
                            if (tile != null && tile.BackgroundDefinition != null && bgMap.TryGetValue(tile.BackgroundDefinition, out var newBg))
                                tile.BackgroundDefinition = newBg;
                        }
                    }
                }
            }

            if (optShuffleAudioMixed)
            {
                List<int> allAudio = new List<int>();
                for (int i = 0; i < Data.Sounds.Count; i++) allAudio.Add(i);
                SelectSome(allAudio, powShuffleAudioMixed, rng);
                ShuffleOnlySelected(allAudio, allAudio, (n, k) => { var v = Data.Sounds[k]; Data.Sounds[k] = Data.Sounds[n]; Data.Sounds[n] = v; }, rng);
            }
            else if (optShuffleBGM || optShuffleSE)
            {
                List<int> bgmList = new List<int>();
                List<int> seList = new List<int>();

                for (int i = 0; i < Data.Sounds.Count; i++)
                {
                    string name = Data.Sounds[i].Name.Content.ToLower();
                    if (name.StartsWith("mus") || name.Contains("music") || name.StartsWith("abc_") || name.StartsWith("bgm"))
                        bgmList.Add(i);
                    else
                        seList.Add(i);
                }

                if (optShuffleBGM)
                {
                    SelectSome(bgmList, powShuffleBGM, rng);
                    ShuffleOnlySelected(bgmList, bgmList, (n, k) => { var v = Data.Sounds[k]; Data.Sounds[k] = Data.Sounds[n]; Data.Sounds[n] = v; }, rng);
                }
                if (optShuffleSE)
                {
                    SelectSome(seList, powShuffleSE, rng);
                    ShuffleOnlySelected(seList, seList, (n, k) => { var v = Data.Sounds[k]; Data.Sounds[k] = Data.Sounds[n]; Data.Sounds[n] = v; }, rng);
                }
            }

            if (optShuffleFonts)
            {
                List<int> allFonts = new List<int>();
                for (int i = 0; i < Data.Fonts.Count; i++) allFonts.Add(i);
                SelectSome(allFonts, powShuffleFonts, rng);
                ShuffleOnlySelected(allFonts, allFonts, (n, k) => { var v = Data.Fonts[k]; Data.Fonts[k] = Data.Fonts[n]; Data.Fonts[n] = v; }, rng);
            }

            if (optShuffleDialogs)
            {
                List<int> normalLines = new List<int>();
                List<string> normalTerminators = new List<string>();
                List<string> normalContents = new List<string>();

                List<int> choiceLines = new List<int>();
                List<string> choiceTerminators = new List<string>();
                List<string> choiceContents = new List<string>();

                for (int i = 0; i < Data.Strings.Count; i++)
                {
                    var str = Data.Strings[i].Content;
                    if (str.Length > 3 && !str.StartsWith("gml_") && !str.StartsWith("obj_") && !str.StartsWith("spr_") && !str.StartsWith("snd_"))
                    {
                        if (str.Contains(" ") || str.Contains("＊") || str.Contains("*") || str.Contains("　"))
                        {
                            string term = "";
                            string content = str;
                            Match m = Regex.Match(str, @"((?:\\[a-zA-Z0-9]*|\^[0-9]*|/|%|\*|\s)+)$");
                            if (m.Success)
                            {
                                term = m.Groups[1].Value;
                                content = str.Substring(0, str.Length - term.Length);
                            }

                            if (Regex.IsMatch(str, @"\\>[0-9]"))
                            {
                                choiceLines.Add(i);
                                choiceTerminators.Add(term);
                                choiceContents.Add(content);
                            }
                            else
                            {
                                normalLines.Add(i);
                                normalTerminators.Add(term);
                                normalContents.Add(content);
                            }
                        }
                    }
                }

                List<int> activeNormalIndices = Enumerable.Range(0, normalLines.Count).ToList();
                SelectSome(activeNormalIndices, powShuffleDialogs, rng);
                List<string> shuffledNormalContents = new List<string>(normalContents);
                ShuffleOnlySelected(shuffledNormalContents, activeNormalIndices, (n, k) => {
                    string temp = shuffledNormalContents[k];
                    shuffledNormalContents[k] = shuffledNormalContents[n];
                    shuffledNormalContents[n] = temp;
                }, rng);

                for (int j = 0; j < normalLines.Count; j++)
                    Data.Strings[normalLines[j]].Content = shuffledNormalContents[j] + normalTerminators[j];

                List<int> activeChoiceIndices = Enumerable.Range(0, choiceLines.Count).ToList();
                SelectSome(activeChoiceIndices, powShuffleDialogs, rng);
                List<string> shuffledChoiceContents = new List<string>(choiceContents);
                ShuffleOnlySelected(shuffledChoiceContents, activeChoiceIndices, (n, k) => {
                    string temp = shuffledChoiceContents[k];
                    shuffledChoiceContents[k] = shuffledChoiceContents[n];
                    shuffledChoiceContents[n] = temp;
                }, rng);

                for (int j = 0; j < choiceLines.Count; j++)
                    Data.Strings[choiceLines[j]].Content = shuffledChoiceContents[j] + choiceTerminators[j];
            }

            if (optShuffleEvents)
            {
                List<UndertaleGameObject.EventAction> actionsToSwap = new List<UndertaleGameObject.EventAction>();
                List<UndertaleCode> codesToSwap = new List<UndertaleCode>();

                foreach (var obj in Data.GameObjects)
                {
                    if (obj == null || obj.Name == null) continue;
                    string objName = obj.Name.Content.ToLower();
                    if (IsProtected(objName)) continue;

                    if (obj.Events != null && obj.Events.Count > 7)
                    {
                        var evList = obj.Events[7];
                        if (evList != null)
                        {
                            foreach (UndertaleGameObject.Event ev in evList)
                            {
                                if (ev.EventSubtype == 10 && ev.Actions.Count == 1 && ev.Actions[0].CodeId != null)
                                {
                                    actionsToSwap.Add(ev.Actions[0]);
                                    codesToSwap.Add(ev.Actions[0].CodeId);
                                }
                            }
                        }
                    }
                }

                int codeCount = codesToSwap.Count;
                while (codeCount > 1)
                {
                    codeCount--;
                    int k = rng.Next(codeCount + 1);
                    var temp = codesToSwap[k];
                    codesToSwap[k] = codesToSwap[codeCount];
                    codesToSwap[codeCount] = temp;
                }
                for (int i = 0; i < actionsToSwap.Count; i++)
                {
                    if (rng.NextDouble() < powShuffleEvents) actionsToSwap[i].CodeId = codesToSwap[i];
                }
            }

            if (optShufflePaths)
            {
                List<int> allPaths = new List<int>();
                for (int i = 0; i < Data.Paths.Count; i++) allPaths.Add(i);
                SelectSome(allPaths, powShufflePaths, rng);
                ShuffleOnlySelected(allPaths, allPaths, (n, k) => { var v = Data.Paths[k]; Data.Paths[k] = Data.Paths[n]; Data.Paths[n] = v; }, rng);
            }

            if (optCorruptObjSprite)
            {
                foreach (var obj in Data.GameObjects)
                {
                    if (obj is null || obj.Name is null) continue;
                    string objName2 = obj.Name.Content.ToLower();
                    if (objName2.StartsWith("obj_") && !IsProtected(objName2) && rng.NextDouble() < powCorruptObjSprite && Data.Sprites.Count > 0)
                    {
                        obj.Sprite = Data.Sprites[rng.Next(Data.Sprites.Count)];
                    }
                }
            }

            if (optCorruptRoomBG || optCorruptObjScale)
            {
                foreach (var room in Data.Rooms)
                {
                    if (room is null || room.Name is null) continue;
                    if (room.Name.Content.StartsWith("room_") || room.Name.Content.StartsWith("rm_"))
                    {
                        if (optCorruptRoomBG)
                        {
                            foreach (var bg in room.Backgrounds)
                            {
                                if (bg != null && bg.BackgroundDefinition != null && rng.NextDouble() < powCorruptRoomBG && Data.Backgrounds.Count > 0)
                                    bg.BackgroundDefinition = Data.Backgrounds[rng.Next(Data.Backgrounds.Count)];
                            }
                        }
                        if (optCorruptObjScale)
                        {
                            foreach (var inst in room.GameObjects)
                            {
                                if (inst is null) continue;
                                string instName = inst.ObjectDefinition?.Name?.Content?.ToLower() ?? "";
                                if (IsProtected(instName)) continue;

                                if (rng.NextDouble() < powCorruptObjScale)
                                {
                                    inst.ScaleX = (float)(rng.NextDouble() * 4.0 - 2.0);
                                    inst.ScaleY = (float)(rng.NextDouble() * 4.0 - 2.0);
                                }
                            }
                        }
                    }
                }
            }

            try
            {
                var importGroup = new CodeImportGroup(Data) { ThrowOnNoOpFindReplace = false };
                string safePatch1 = "stringno++; if (stringno >= array_length_1d(mystring)) { instance_destroy(); exit; }";
                string safePatch2 = "stringno += 1; if (stringno >= array_length_1d(mystring)) { instance_destroy(); exit; }";

                foreach (var code in Data.Code)
                {
                    if (code.Name == null) continue;
                    string cName = code.Name.Content;
                    if (cName.StartsWith("gml_Object_obj_base_writer_") || cName.StartsWith("gml_Object_obj_writer_"))
                    {
                        importGroup.QueueFindReplace(code, "stringno++", safePatch1);
                        importGroup.QueueFindReplace(code, "stringno += 1", safePatch2);
                        importGroup.QueueFindReplace(code, "stringno ++", safePatch1);
                    }
                }
                importGroup.Import();
            }
            catch { }

            // デバッグ機能の強制有効化: global.debugは立てず、選択コード内の
            // if (global.debug == 1) だけを if (true) に書き換える
            if (debugTargets != null && debugTargets.Count > 0)
            {
                var debugImport = new CodeImportGroup(Data) { ThrowOnNoOpFindReplace = false };
                int queued = 0;
                foreach (string target in debugTargets.Distinct())
                {
                    if (target.StartsWith("PREFIX:"))
                    {
                        string prefix = target.Substring("PREFIX:".Length);
                        foreach (var code in Data.Code.Where(c => c.Name != null && c.Name.Content.StartsWith(prefix)))
                        {
                            debugImport.QueueFindReplace(code, "if (global.debug == 1)", "if (true)");
                            queued++;
                        }
                    }
                    else
                    {
                        var code = Data.Code.ByName(target);
                        if (code != null)
                        {
                            debugImport.QueueFindReplace(code, "if (global.debug == 1)", "if (true)");
                            queued++;
                        }
                    }
                }
                if (queued > 0) debugImport.Import();
            }

            using var outFs = File.Create(outputPath);
            UndertaleIO.Write(outFs, Data);
            return backupPath;
        }
    }

    internal static class Cli
    {
        public static bool IsCliInvocation(string[] args) =>
            args.Any(a => a == "-h" || a.StartsWith("--", StringComparison.Ordinal));

        private static string? CanonicalTag(string tag) =>
            CorruptorEngine.AllTags.FirstOrDefault(
                t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));

        private static IEnumerable<string> SplitTags(string value) =>
            value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private static void PrintUsage()
        {
            Console.WriteLine("CorruptorApp CLI (GUIなし生成)");
            Console.WriteLine();
            Console.WriteLine("使い方:");
            Console.WriteLine("  CorruptorApp --input data_original.win --output data.win [--seed 0] [--power 0.6]");
            Console.WriteLine("               [--only ShuffleSprites,ShuffleBGM] [--disable ShuffleDialogs]");
            Console.WriteLine("               [--power-for ShuffleSprites=0.8] [--force] [--no-verify] [--no-settings]");
            Console.WriteLine("               [--debug 0,5,12] [--debug-all]  デバッグ機能の強制有効化（番号は--list-debug）");
            Console.WriteLine("  CorruptorApp --list-options");
            Console.WriteLine("  CorruptorApp --list-debug");
            Console.WriteLine();
            Console.WriteLine("既定では全項目有効、Seed 0、Power 0.6（GUIの初期値と同じ）。");
            Console.WriteLine("入力と出力が同じパスなら中止します。既存の出力は --force なしでは上書きしません。");
            Console.WriteLine("生成後は出力を再読み込みして検証し、<出力>.settings.txt に条件を残します。");
        }

        public static int Run(string[] args)
        {
            string? input = null, output = null;
            int seed = 0;
            float basePower = 0.6f;
            bool force = false, verify = true, writeSettings = true;
            HashSet<string>? only = null;
            var disabled = new HashSet<string>();
            var powerFor = new Dictionary<string, float>();
            var debugTargets = new List<string>();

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
                string? value;
                switch (arg)
                {
                    case "-h":
                    case "--help":
                        PrintUsage();
                        return 0;
                    case "--list-options":
                        foreach (string tag in CorruptorEngine.AllTags) Console.WriteLine(tag);
                        return 0;
                    case "--list-debug":
                        for (int d = 0; d < DebugCatalog.Entries.Length; d++)
                            Console.WriteLine($"{d}: [{string.Join(" / ", DebugCatalog.Entries[d].CategoryPath)}] {DebugCatalog.Entries[d].Label}");
                        return 0;
                    case "--debug-all":
                        foreach (var entry in DebugCatalog.Entries) debugTargets.AddRange(entry.Targets);
                        break;
                    case "--debug":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        foreach (string raw in SplitTags(value))
                        {
                            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                                || index < 0 || index >= DebugCatalog.Entries.Length)
                            { Console.Error.WriteLine($"エラー: デバッグ項目番号が不正です: {raw}（--list-debug参照）"); return 2; }
                            debugTargets.AddRange(DebugCatalog.Entries[index].Targets);
                        }
                        break;
                    case "--input":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        input = value; break;
                    case "--output":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        output = value; break;
                    case "--seed":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                        { Console.Error.WriteLine($"エラー: Seedが整数ではありません: {value}"); return 2; }
                        break;
                    case "--power":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out basePower)
                            || basePower < 0f || basePower > 1f)
                        { Console.Error.WriteLine($"エラー: Powerは0〜1で指定してください: {value}"); return 2; }
                        break;
                    case "--only":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        only ??= new HashSet<string>();
                        foreach (string raw in SplitTags(value))
                        {
                            string? tag = CanonicalTag(raw);
                            if (tag == null) { Console.Error.WriteLine($"エラー: 不明な項目: {raw}（--list-options参照）"); return 2; }
                            only.Add(tag);
                        }
                        break;
                    case "--disable":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        foreach (string raw in SplitTags(value))
                        {
                            string? tag = CanonicalTag(raw);
                            if (tag == null) { Console.Error.WriteLine($"エラー: 不明な項目: {raw}（--list-options参照）"); return 2; }
                            disabled.Add(tag);
                        }
                        break;
                    case "--power-for":
                        value = NextValue(ref i, arg); if (value == null) return 2;
                        string[] parts = value.Split('=', 2);
                        string? pTag = parts.Length == 2 ? CanonicalTag(parts[0].Trim()) : null;
                        if (pTag == null || pTag == "ProtectFrisk"
                            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float p)
                            || p < 0f || p > 1f)
                        { Console.Error.WriteLine($"エラー: --power-for は 項目=0〜1 の形で指定してください: {value}"); return 2; }
                        powerFor[pTag] = p;
                        break;
                    case "--force": force = true; break;
                    case "--no-verify": verify = false; break;
                    case "--no-settings": writeSettings = false; break;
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
            string inputFull = Path.GetFullPath(input);
            string outputFull = Path.GetFullPath(output);
            if (string.Equals(inputFull, outputFull, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("エラー: 入力と出力が同じです。原本を上書きしないため中止します。");
                return 2;
            }
            if (File.Exists(outputFull) && !force)
            {
                Console.Error.WriteLine($"エラー: 出力が既にあります（上書きは --force）: {output}");
                return 1;
            }

            var powers = new Dictionary<string, float>();
            foreach (string tag in CorruptorEngine.AllTags)
            {
                if (only != null && !only.Contains(tag) && !powerFor.ContainsKey(tag)) continue;
                if (disabled.Contains(tag)) continue;
                powers[tag] = tag == "ProtectFrisk" ? 1.0f
                    : powerFor.TryGetValue(tag, out float p) ? p : basePower;
            }
            if (powers.Count == 0)
            {
                Console.Error.WriteLine("エラー: 有効な項目がありません。");
                return 2;
            }

            try
            {
                string? outDir = Path.GetDirectoryName(outputFull);
                if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

                Console.WriteLine($"生成中: Seed {seed}, Power {basePower.ToString("F2", CultureInfo.InvariantCulture)}, 項目 {powers.Count}件");
                string backupPath = CorruptorEngine.Generate(inputFull, outputFull, seed, powers, debugTargets);
                Console.WriteLine($"原本バックアップ: {backupPath}");
                Console.WriteLine($"出力: {output} ({new FileInfo(outputFull).Length:N0} bytes)");

                if (verify)
                {
                    using var fs = File.OpenRead(outputFull);
                    var data = UndertaleIO.Read(fs);
                    Console.WriteLine($"検証OK: 再読み込み成功 (Sprites {data.Sprites.Count}, Sounds {data.Sounds.Count}, Rooms {data.Rooms.Count}, Code {data.Code.Count})");
                }

                if (writeSettings)
                {
                    string settingsPath = outputFull + ".settings.txt";
                    var lines = new List<string>
                    {
                        $"generated_at={DateTime.Now:yyyy-MM-ddTHH:mm:sszzz}",
                        $"input={Path.GetFileName(inputFull)}",
                        $"output={Path.GetFileName(outputFull)}",
                        $"seed={seed}",
                        $"base_power={basePower.ToString("F2", CultureInfo.InvariantCulture)}",
                        "enabled=" + string.Join(",", powers.Keys),
                        "debug_targets=" + string.Join(",", debugTargets.Distinct()),
                    };
                    foreach (var kvp in powers)
                        if (kvp.Key != "ProtectFrisk")
                            lines.Add($"power.{kvp.Key}={kvp.Value.ToString("F2", CultureInfo.InvariantCulture)}");
                    File.WriteAllLines(settingsPath, lines);
                    Console.WriteLine($"条件記録: {settingsPath}");
                }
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
