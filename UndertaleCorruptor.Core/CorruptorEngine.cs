using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Underanalyzer.Decompiler;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Decompiler;
using UndertaleModLib.Models;

namespace UndertaleCorruptor;

public sealed record GenerateResult(
    string BackupPath,
    DebugPatchResult DebugResult,
    TextShuffle.TextShuffleResult? TextResult,
    int BattleGroupsShuffled,
    int MonsterStatsShuffled,
    int BulletPhysicsModified,
    bool HeartPhysicsModified,
    string? VerifySummary,
    IReadOnlyList<string> Warnings);

public static partial class CorruptorEngine
{
    /// <summary>既定で有効な従来13項目</summary>
    public static readonly string[] DefaultTags =
    {
        "ShuffleSprites", "ProtectFrisk", "ShuffleBackgrounds",
        "ShuffleBGM", "ShuffleSE", "ShuffleAudioMixed",
        "ShuffleDialogs", "ShuffleFonts",
        "ShuffleEvents", "ShufflePaths",
        "CorruptObjSprite", "CorruptObjScale", "CorruptRoomBG"
    };

    /// <summary>明示指定時のみ有効な戦闘・物理系4項目</summary>
    public static readonly string[] BattleTags =
    {
        "ShuffleBattleGroups", "ShuffleMonsterStats",
        "CorruptBulletPhysics", "CorruptHeartPhysics"
    };

    public static readonly string[] AllTags = DefaultTags.Concat(BattleTags).ToArray();

    private static readonly string[] ProtectedPrefixes =
    {
        "obj_base_writer", "obj_writer", "obj_dialoguer", "obj_choicer", "obj_face",
        "obj_mainchara", "obj_solid", "obj_door", "obj_fader", "obj_battle",
        "obj_heart", "obj_save", "obj_system", "obj_time", "obj_intro",
        "obj_title", "obj_menu", "obj_gaster", "obj_trigger", "obj_cutscene",
        "obj_marker", "obj_border", "obj_lborder", "obj_rborder", "obj_uborder", "obj_dborder"
    };

    [GeneratedRegex(@"^.*(?:controller|encounter|parent|fader)$", RegexOptions.IgnoreCase)]
    private static partial Regex ProtectedSuffixRegex();

    [GeneratedRegex(@"\bstringno\s*(?:\+\+|\+=\s*1)\s*;?")]
    private static partial Regex StringNoIncRegex();

    private static bool IsProtected(string? name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        string lower = name.ToLowerInvariant();
        if (ProtectedPrefixes.Any(p => lower.StartsWith(p, StringComparison.Ordinal)))
            return true;
        return ProtectedSuffixRegex().IsMatch(lower);
    }

    /// <summary>O(n) で power 割合分のインデックスをランダムに選ぶ</summary>
    public static List<int> PickSubsetIndices(int count, float power, Random rng)
    {
        power = Math.Clamp(power, 0f, 1f);
        int keep = (int)(count * power);
        if (keep <= 0 || count <= 0) return new List<int>();
        if (keep >= count) return Enumerable.Range(0, count).ToList();

        var pool = Enumerable.Range(0, count).ToList();
        for (int i = 0; i < keep; i++)
        {
            int j = rng.Next(i, count);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }
        pool.RemoveRange(keep, count - keep);
        return pool;
    }

    private static void ShuffleSelectedIndices(List<int> selected, Action<int, int> swapFunc, Random rng)
    {
        int n = selected.Count;
        while (n > 1)
        {
            n--;
            int k = rng.Next(n + 1);
            swapFunc(selected[n], selected[k]);
            (selected[k], selected[n]) = (selected[n], selected[k]);
        }
    }

    public static GenerateResult Generate(
        string inputPath,
        string outputPath,
        int seedValue,
        IReadOnlyDictionary<string, float> requestedPowers,
        IReadOnlyCollection<string>? debugIds = null,
        bool verifyAfterWrite = true,
        bool includeChoicesInTextPool = true)
    {
        if (AtomicFile.AreSamePath(inputPath, outputPath))
            throw new InvalidOperationException("入力ファイルと出力先が同じです。原本を上書きしないため中止します。");

        var warnings = new List<string>();
        string backupPath = BackupManager.EnsureOriginalBackup(inputPath);

        bool HasOpt(string tag, out float power)
        {
            if (requestedPowers.TryGetValue(tag, out float raw))
            {
                power = Math.Clamp(raw, 0f, 1f);
                return power > 0f || tag == "ProtectFrisk";
            }
            power = 0f;
            return false;
        }

        UndertaleData data;
        using (var fs = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            data = UndertaleIO.Read(fs, (msg, important) =>
            {
                if (important) warnings.Add($"読込警告: {msg}");
            });
        }

        string? gameName = data.GeneralInfo?.Name?.Content;
        if (gameName != "NXTALE" && (gameName == null || !gameName.StartsWith("UNDERTALE", StringComparison.Ordinal)))
            warnings.Add($"警告: このツールは UNDERTALE 専用に調整されています（対象: {gameName ?? "不明"}）。");

        var rng = new Random(seedValue);

        // 1. スプライト（リスト順スワップ + Resource参照書き換え）
        if (HasOpt("ShuffleSprites", out float powSpr))
        {
            bool protectFrisk = requestedPowers.ContainsKey("ProtectFrisk");
            var originals = data.Sprites.ToList();
            var candidates = new List<int>();
            for (int i = 0; i < data.Sprites.Count; i++)
            {
                string? sName = data.Sprites[i]?.Name?.Content;
                if (protectFrisk && sName != null && sName.StartsWith("spr_mainchara", StringComparison.Ordinal))
                    continue;
                candidates.Add(i);
            }

            var picked = PickSubsetIndices(candidates.Count, powSpr, rng).Select(idx => candidates[idx]).ToList();
            ShuffleSelectedIndices(picked, (a, b) => (data.Sprites[b], data.Sprites[a]) = (data.Sprites[a], data.Sprites[b]), rng);

            var sprMap = new Dictionary<UndertaleSprite, UndertaleSprite>(originals.Count);
            for (int i = 0; i < originals.Count; i++)
            {
                if (originals[i] != null && data.Sprites[i] != null)
                    sprMap[originals[i]] = data.Sprites[i];
            }

            foreach (var obj in data.GameObjects)
            {
                if (obj is null) continue;
                if (obj.Sprite != null && sprMap.TryGetValue(obj.Sprite, out var newSpr))
                    obj.Sprite = newSpr;
                if (obj.TextureMaskId != null && sprMap.TryGetValue(obj.TextureMaskId, out var newMask))
                    obj.TextureMaskId = newMask;
            }
        }

        // 2. 背景・マップチップ
        if (HasOpt("ShuffleBackgrounds", out float powBg))
        {
            var originals = data.Backgrounds.ToList();
            var picked = PickSubsetIndices(data.Backgrounds.Count, powBg, rng);
            ShuffleSelectedIndices(picked, (a, b) => (data.Backgrounds[b], data.Backgrounds[a]) = (data.Backgrounds[a], data.Backgrounds[b]), rng);

            var bgMap = new Dictionary<UndertaleBackground, UndertaleBackground>(originals.Count);
            for (int i = 0; i < originals.Count; i++)
            {
                if (originals[i] != null && data.Backgrounds[i] != null)
                    bgMap[originals[i]] = data.Backgrounds[i];
            }

            foreach (var room in data.Rooms)
            {
                if (room is null) continue;
                if (room.Backgrounds != null)
                {
                    foreach (var bg in room.Backgrounds)
                        if (bg?.BackgroundDefinition != null && bgMap.TryGetValue(bg.BackgroundDefinition, out var newBg))
                            bg.BackgroundDefinition = newBg;
                }
                if (room.Tiles != null)
                {
                    foreach (var tile in room.Tiles)
                        if (tile?.BackgroundDefinition != null && bgMap.TryGetValue(tile.BackgroundDefinition, out var newBg))
                            tile.BackgroundDefinition = newBg;
                }
            }
        }

        // 3. オーディオ（排他優先を明示）
        bool optMixed = HasOpt("ShuffleAudioMixed", out float powAudioMix);
        bool optBgm = HasOpt("ShuffleBGM", out float powBgm);
        bool optSe = HasOpt("ShuffleSE", out float powSe);

        if (optMixed)
        {
            if (optBgm || optSe)
                warnings.Add("ShuffleAudioMixed が有効なため、個別の ShuffleBGM / ShuffleSE はスキップされました。");

            var picked = PickSubsetIndices(data.Sounds.Count, powAudioMix, rng);
            ShuffleSelectedIndices(picked, (a, b) => (data.Sounds[b], data.Sounds[a]) = (data.Sounds[a], data.Sounds[b]), rng);
        }
        else if (optBgm || optSe)
        {
            var bgmList = new List<int>();
            var seList = new List<int>();
            for (int i = 0; i < data.Sounds.Count; i++)
            {
                string name = data.Sounds[i]?.Name?.Content?.ToLowerInvariant() ?? "";
                if (name.StartsWith("mus", StringComparison.Ordinal)
                    || name.Contains("music", StringComparison.Ordinal)
                    || name.StartsWith("abc_", StringComparison.Ordinal)
                    || name.StartsWith("bgm", StringComparison.Ordinal))
                    bgmList.Add(i);
                else
                    seList.Add(i);
            }

            if (optBgm)
            {
                var picked = PickSubsetIndices(bgmList.Count, powBgm, rng).Select(idx => bgmList[idx]).ToList();
                ShuffleSelectedIndices(picked, (a, b) => (data.Sounds[b], data.Sounds[a]) = (data.Sounds[a], data.Sounds[b]), rng);
            }
            if (optSe)
            {
                var picked = PickSubsetIndices(seList.Count, powSe, rng).Select(idx => seList[idx]).ToList();
                ShuffleSelectedIndices(picked, (a, b) => (data.Sounds[b], data.Sounds[a]) = (data.Sounds[a], data.Sounds[b]), rng);
            }
        }

        // 4. フォント
        if (HasOpt("ShuffleFonts", out float powFonts))
        {
            var picked = PickSubsetIndices(data.Fonts.Count, powFonts, rng);
            ShuffleSelectedIndices(picked, (a, b) => (data.Fonts[b], data.Fonts[a]) = (data.Fonts[a], data.Fonts[b]), rng);
        }

        // 5. 全テキスト安全シャッフル（textdata_ja / textdata_en の制御骨格保持）
        TextShuffle.TextShuffleResult? textResult = null;
        if (HasOpt("ShuffleDialogs", out float powDialogs))
        {
            textResult = TextShuffle.ShuffleTextData(data, powDialogs, rng, includeChoicesInTextPool);
            warnings.AddRange(textResult.Warnings);
        }

        // 6. 会話・調査イベント（Other_10 を全単射スワップ）
        if (HasOpt("ShuffleEvents", out float powEvents))
        {
            var actions = new List<UndertaleGameObject.EventAction>();
            const int otherEventType = (int)EventType.Other; // 7

            foreach (var obj in data.GameObjects)
            {
                if (obj is null || IsProtected(obj.Name?.Content)) continue;
                if (obj.Events == null || obj.Events.Count <= otherEventType) continue;

                var evList = obj.Events[otherEventType];
                if (evList == null) continue;

                foreach (var ev in evList)
                {
                    if (ev?.EventSubtype == 10 && ev.Actions is { Count: 1 } && ev.Actions[0].CodeId != null)
                        actions.Add(ev.Actions[0]);
                }
            }

            var picked = PickSubsetIndices(actions.Count, powEvents, rng);
            ShuffleSelectedIndices(picked, (a, b) => (actions[b].CodeId, actions[a].CodeId) = (actions[a].CodeId, actions[b].CodeId), rng);
        }

        // 7. パス
        if (HasOpt("ShufflePaths", out float powPaths))
        {
            var picked = PickSubsetIndices(data.Paths.Count, powPaths, rng);
            ShuffleSelectedIndices(picked, (a, b) => (data.Paths[b], data.Paths[a]) = (data.Paths[a], data.Paths[b]), rng);
        }

        // 8. マップ配置物スプライト無作為化
        if (HasOpt("CorruptObjSprite", out float powObjSpr) && data.Sprites.Count > 0)
        {
            foreach (var obj in data.GameObjects)
            {
                string? name = obj?.Name?.Content;
                if (obj is null || name is null) continue;
                if (name.StartsWith("obj_", StringComparison.OrdinalIgnoreCase)
                    && !IsProtected(name)
                    && rng.NextDouble() < powObjSpr)
                {
                    obj.Sprite = data.Sprites[rng.Next(data.Sprites.Count)];
                }
            }
        }

        // 9. ルーム背景・配置物スケール
        bool optRoomBg = HasOpt("CorruptRoomBG", out float powRoomBg);
        bool optScale = HasOpt("CorruptObjScale", out float powScale);
        if (optRoomBg || optScale)
        {
            foreach (var room in data.Rooms)
            {
                string? rName = room?.Name?.Content;
                if (room is null || rName is null) continue;
                if (!rName.StartsWith("room_", StringComparison.Ordinal) && !rName.StartsWith("rm_", StringComparison.Ordinal))
                    continue;

                if (optRoomBg && room.Backgrounds != null && data.Backgrounds.Count > 0)
                {
                    foreach (var bg in room.Backgrounds)
                    {
                        if (bg?.BackgroundDefinition != null && rng.NextDouble() < powRoomBg)
                            bg.BackgroundDefinition = data.Backgrounds[rng.Next(data.Backgrounds.Count)];
                    }
                }

                if (optScale && room.GameObjects != null)
                {
                    foreach (var inst in room.GameObjects)
                    {
                        if (inst is null) continue;
                        string? instName = inst.ObjectDefinition?.Name?.Content;
                        if (IsProtected(instName)) continue;

                        if (rng.NextDouble() < powScale)
                        {
                            inst.ScaleX = RandomNonZeroScale(rng);
                            inst.ScaleY = RandomNonZeroScale(rng);
                        }
                    }
                }
            }
        }

        // 10. 戦闘・物理系オプション
        int battleGroupsShuffled = 0;
        int monsterStatsShuffled = 0;
        int bulletPhysicsModified = 0;
        bool heartPhysicsModified = false;

        var gCtx = new GlobalDecompileContext(data);
        var decSettings = data.ToolInfo.DecompilerSettings;
        var gmlImport = new CodeImportGroup(data, gCtx, decSettings) { ThrowOnNoOpFindReplace = false };
        bool needGmlImport = false;

        if (HasOpt("ShuffleMonsterStats", out float powMonStats))
        {
            monsterStatsShuffled = BattleCorruptor.ShuffleMonsterStats(data, gmlImport, powMonStats, rng, warnings);
            needGmlImport |= monsterStatsShuffled > 0;
        }
        if (HasOpt("ShuffleBattleGroups", out float powBatGrp))
        {
            battleGroupsShuffled = BattleCorruptor.ShuffleBattleGroups(data, gmlImport, powBatGrp, rng, warnings);
            needGmlImport |= battleGroupsShuffled > 0;
        }
        if (HasOpt("CorruptHeartPhysics", out float powHeart))
        {
            heartPhysicsModified = BattleCorruptor.CorruptHeartPhysics(data, gmlImport, powHeart, rng, warnings);
            needGmlImport |= heartPhysicsModified;
        }
        if (HasOpt("CorruptBulletPhysics", out float powBullet))
        {
            bulletPhysicsModified = BattleCorruptor.CorruptBulletPhysics(data, powBullet, rng);
        }

        // 11. テキスト範囲外クラッシュ防止パッチ（冪等・テキストシャッフル時のみ）
        if (textResult is { ValuesModified: > 0 })
        {
            needGmlImport |= ApplyWriterBoundsSafetyPatch(data, gCtx, decSettings, gmlImport, warnings);
        }

        if (needGmlImport)
            gmlImport.Import();

        // 12. デバッグ機能
        DebugPatchResult debugResult = debugIds is { Count: > 0 }
            ? DebugPatcher.Apply(data, debugIds)
            : new DebugPatchResult(0, 0, Array.Empty<string>());
        warnings.AddRange(debugResult.Warnings);

        // 13. アトミック書き出し
        AtomicFile.WriteWithStream(outputPath, outFs => UndertaleIO.Write(outFs, data), overwrite: true);

        // 14. 再読み込み検証（GUI/CLI 共通）
        string? verifySummary = null;
        if (verifyAfterWrite)
        {
            using var vfs = new FileStream(outputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var verified = UndertaleIO.Read(vfs);
            verifySummary = $"Sprites {verified.Sprites.Count}, Sounds {verified.Sounds.Count}, Rooms {verified.Rooms.Count}, Code {verified.Code.Count}";
        }

        return new GenerateResult(
            backupPath,
            debugResult,
            textResult,
            battleGroupsShuffled,
            monsterStatsShuffled,
            bulletPhysicsModified,
            heartPhysicsModified,
            verifySummary,
            warnings);
    }

    private static float RandomNonZeroScale(Random rng)
    {
        float mag = 0.25f + (float)rng.NextDouble() * 1.75f; // 0.25 ~ 2.0
        return rng.Next(2) == 0 ? -mag : mag;
    }

    private static bool ApplyWriterBoundsSafetyPatch(
        UndertaleData data,
        GlobalDecompileContext gCtx,
        IDecompileSettings settings,
        CodeImportGroup importGroup,
        List<string> warnings)
    {
        bool queued = false;
        foreach (var code in data.Code)
        {
            string? cName = code.Name?.Content;
            if (cName is null) continue;
            if (!cName.StartsWith("gml_Object_obj_base_writer_", StringComparison.Ordinal)
                && !cName.StartsWith("gml_Object_obj_writer_", StringComparison.Ordinal))
                continue;

            try
            {
                string src = new DecompileContext(gCtx, code, settings).DecompileToString().Replace("\r\n", "\n");
                if (!StringNoIncRegex().IsMatch(src)) continue;
                if (src.Contains("array_length_1d(mystring)", StringComparison.Ordinal)) continue;

                string patched = StringNoIncRegex().Replace(
                    src,
                    m => $"{m.Value.TrimEnd(';')}; if (stringno >= array_length_1d(mystring)) {{ instance_destroy(); exit; }}");

                if (!string.Equals(patched, src, StringComparison.Ordinal))
                {
                    importGroup.QueueReplace(code, patched);
                    queued = true;
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"テキスト安全パッチ警告 ({cName}): {ex.Message}");
            }
        }
        return queued;
    }
}
