using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Underanalyzer.Decompiler;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Decompiler;
using UndertaleModLib.Models;

namespace UndertaleCorruptor;

public static partial class BattleCorruptor
{
    // scr_battlegroup で確認済みの特殊進行ボス・後処理付き case を保護
    private static readonly HashSet<int> ProtectedBattleGroups = new()
    {
        1, 2, 3,          // テスト/チュートリアル
        19,               // 特殊進行 (extraintro = 2)
        46, 47, 48, 55,   // 個別後処理 / ボス
        58, 70, 71, 72, 73, 74, 75, // bombtype 等
        95, 100, 255, 256 // Sans / Asgore intro / Asriel
    };

    private static readonly HashSet<string> BulletPhysicsVars = new(StringComparer.Ordinal)
    {
        "speed", "hspeed", "vspeed", "gravity", "friction", "rspeed", "angspeed"
    };

    [GeneratedRegex(@"if \(global\.monstertype\[myself\] == (\d+)\)\s*\{([^{}]*)\}", RegexOptions.Singleline)]
    private static partial Regex MonsterBlockRegex();

    [GeneratedRegex(@"(^\s*case\s+(\d+):\s*\n)(.*?)(^\s*break;\s*$)", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex BattleCaseRegex();

    [GeneratedRegex(@"^(\s*global\.(?:monstermaxhp|monsterhp|monsteratk|monsterdef|xpreward|goldreward)\[myself\]\s*=.*;)$", RegexOptions.Multiline)]
    private static partial Regex MonsterStatLineRegex();

    [GeneratedRegex(@"\b(hspeed|vspeed)\s*=\s*(-?)6\b")]
    private static partial Regex HeartJumpRegex();

    [GeneratedRegex(@"\b(hspeed|vspeed)\s*\+=\s*(0\.\d+)\b")]
    private static partial Regex HeartGravityPlusRegex();

    [GeneratedRegex(@"\b(hspeed|vspeed)\s*-=\s*(0\.\d+)\b")]
    private static partial Regex HeartGravityMinusRegex();

    [GeneratedRegex(@"\bcharge\s*=\s*14\b")]
    private static partial Regex HeartChargeRegex();

    /// <summary>scr_monstersetup の HP/ATK/DEF/報酬を全単射スワップ（名前はそのまま）</summary>
    public static int ShuffleMonsterStats(UndertaleData data, CodeImportGroup importGroup, float power, Random rng, List<string> warnings)
    {
        var code = data.Code.ByName("gml_Script_scr_monstersetup");
        if (code is null)
        {
            warnings.Add("gml_Script_scr_monstersetup が見つかりません。");
            return 0;
        }

        var gCtx = new GlobalDecompileContext(data);
        string src = new DecompileContext(gCtx, code, data.ToolInfo.DecompilerSettings)
            .DecompileToString()
            .Replace("\r\n", "\n");

        var blocks = MonsterBlockRegex().Matches(src)
            .Cast<Match>()
            .Where(m => m.Groups[1].Value is not ("10" or "666")) // 10=トリエル(条件付きATK/DEF), 666=デバッグダミー除外
            .Where(m => !m.Groups[2].Value.Contains("if (", StringComparison.Ordinal)) // 条件分岐を含むブロックは行の抜き差しで壊れるため除外
            .Select(m => (
                id: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                bodyStart: m.Groups[2].Index,
                bodyLen: m.Groups[2].Length,
                body: m.Groups[2].Value,
                stats: MonsterStatLineRegex().Matches(m.Groups[2].Value).Select(s => s.Groups[1].Value).ToList()))
            .Where(b => b.stats.Count >= 4)
            .ToList();

        var selected = CorruptorEngine.PickSubsetIndices(blocks.Count, power, rng);
        if (selected.Count < 2) return 0;

        var shuffled = selected.ToList();
        for (int i = shuffled.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
        }

        var origOrder = selected.OrderBy(x => x).ToList();
        var replacements = new List<(int start, int len, string text)>();

        for (int i = 0; i < origOrder.Count; i++)
        {
            var dst = blocks[origOrder[i]];
            var srcBlock = blocks[shuffled[i]];
            if (origOrder[i] == shuffled[i]) continue;

            // 名前行等は残したまま stat 行だけ差し替える
            string newBody = MonsterStatLineRegex().Replace(dst.body, "");
            newBody = newBody.TrimEnd() + "\n" + string.Join("\n", srcBlock.stats) + "\n";
            replacements.Add((dst.bodyStart, dst.bodyLen, newBody));
        }

        if (replacements.Count == 0) return 0;

        var sb = new StringBuilder(src);
        foreach (var r in replacements.OrderByDescending(x => x.start))
        {
            sb.Remove(r.start, r.len);
            sb.Insert(r.start, r.text);
        }

        importGroup.QueueReplace(code, sb.ToString());
        return replacements.Count;
    }

    /// <summary>scr_battlegroup の通常エンカウント同士を全単射スワップ（特殊進行ボス除外）</summary>
    public static int ShuffleBattleGroups(UndertaleData data, CodeImportGroup importGroup, float power, Random rng, List<string> warnings)
    {
        var code = data.Code.ByName("gml_Script_scr_battlegroup");
        if (code is null)
        {
            warnings.Add("gml_Script_scr_battlegroup が見つかりません。");
            return 0;
        }

        var gCtx = new GlobalDecompileContext(data);
        string src = new DecompileContext(gCtx, code, data.ToolInfo.DecompilerSettings)
            .DecompileToString()
            .Replace("\r\n", "\n");

        var cases = BattleCaseRegex().Matches(src)
            .Cast<Match>()
            .Select(m => (
                id: int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                bodyStart: m.Groups[3].Index,
                bodyLen: m.Groups[3].Length,
                body: m.Groups[3].Value))
            .Where(c => !ProtectedBattleGroups.Contains(c.id))
            .ToList();

        var selected = CorruptorEngine.PickSubsetIndices(cases.Count, power, rng);
        if (selected.Count < 2) return 0;

        var shuffled = selected.ToList();
        for (int i = shuffled.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
        }

        var origOrder = selected.OrderBy(x => x).ToList();
        var replacements = new List<(int start, int len, string text)>();

        for (int i = 0; i < origOrder.Count; i++)
        {
            if (origOrder[i] == shuffled[i]) continue;
            var dst = cases[origOrder[i]];
            var srcCase = cases[shuffled[i]];
            replacements.Add((dst.bodyStart, dst.bodyLen, srcCase.body));
        }

        if (replacements.Count == 0) return 0;

        var sb = new StringBuilder(src);
        foreach (var r in replacements.OrderByDescending(x => x.start))
        {
            sb.Remove(r.start, r.len);
            sb.Insert(r.start, r.text);
        }

        importGroup.QueueReplace(code, sb.ToString());
        return replacements.Count;
    }

    /// <summary>弾幕オブジェクトの speed/hspeed/vspeed/gravity/friction/rspeed/angspeed 定数をバイトコード上で揺らす</summary>
    public static int CorruptBulletPhysics(UndertaleData data, float power, Random rng)
    {
        power = Math.Clamp(power, 0f, 1f);
        if (power <= 0f) return 0;

        var bulletObjs = CollectBulletObjectNames(data);
        int modified = 0;

        foreach (var code in data.Code)
        {
            string? cName = code.Name?.Content;
            if (string.IsNullOrEmpty(cName)) continue;
            if (!cName.StartsWith("gml_Object_", StringComparison.Ordinal)) continue;
            if (!bulletObjs.Any(obj => cName.StartsWith($"gml_Object_{obj}_", StringComparison.Ordinal))) continue;

            var ins = code.Instructions;
            for (int i = 1; i < ins.Count; i++)
            {
                var pop = ins[i];
                if (pop.Kind != UndertaleInstruction.Opcode.Pop) continue;
                string? varName = pop.ValueVariable?.Name?.Content;
                if (varName is null || !BulletPhysicsVars.Contains(varName)) continue;

                if (rng.NextDouble() >= power) continue;

                int pIdx = i - 1;
                while (pIdx >= 0 && ins[pIdx].Kind == UndertaleInstruction.Opcode.Conv)
                    pIdx--;
                if (pIdx < 0) continue;

                var push = ins[pIdx];
                double factor = 0.4 + rng.NextDouble() * 1.8; // 0.4x ~ 2.2x
                if (rng.NextDouble() < 0.25 && varName is "angspeed" or "hspeed" or "vspeed")
                    factor = -factor;

                if (push.Kind == UndertaleInstruction.Opcode.Push && push.Type1 == UndertaleInstruction.DataType.Double)
                {
                    if (Math.Abs(push.ValueDouble) > 0.001)
                    {
                        push.ValueDouble *= factor;
                        modified++;
                    }
                }
                else if (push.Kind == UndertaleInstruction.Opcode.Push && push.Type1 == UndertaleInstruction.DataType.Int32)
                {
                    if (push.ValueInt != 0)
                    {
                        int v = (int)Math.Round(push.ValueInt * factor);
                        if (v == 0 && varName is not ("friction" or "gravity"))
                            v = push.ValueInt > 0 ? 1 : -1; // 弾速0化で永久停止させない
                        push.ValueInt = v;
                        modified++;
                    }
                }
                else if (push.Kind == UndertaleInstruction.Opcode.PushI && push.ValueShort != 0)
                {
                    int v = (int)Math.Round(push.ValueShort * factor);
                    if (v == 0 && varName is not ("friction" or "gravity"))
                        v = push.ValueShort > 0 ? 1 : -1;
                    push.ValueShort = (short)Math.Clamp(v, short.MinValue, short.MaxValue);
                    modified++;
                }
            }
        }

        return modified;
    }

    /// <summary>obj_heart_Step_0 のジャンプ初速・重力・黄ソウル連射間隔を揺らす</summary>
    public static bool CorruptHeartPhysics(UndertaleData data, CodeImportGroup importGroup, float power, Random rng, List<string> warnings)
    {
        var code = data.Code.ByName("gml_Object_obj_heart_Step_0");
        if (code is null)
        {
            warnings.Add("gml_Object_obj_heart_Step_0 が見つかりません。");
            return false;
        }

        var gCtx = new GlobalDecompileContext(data);
        string src = new DecompileContext(gCtx, code, data.ToolInfo.DecompilerSettings)
            .DecompileToString()
            .Replace("\r\n", "\n");

        double jumpScale = 1.0 + (rng.NextDouble() * 1.4 - 0.5) * power;
        double gravScale = 1.0 + (rng.NextDouble() * 1.4 - 0.5) * power;
        int newCharge = Math.Clamp((int)Math.Round(14 * (1.0 - 0.7 * power + rng.NextDouble() * 1.4 * power)), 2, 40);

        string updated = HeartJumpRegex().Replace(src, m =>
        {
            double val = (m.Groups[2].Value == "-" ? -6.0 : 6.0) * jumpScale;
            return $"{m.Groups[1].Value} = {val.ToString("0.###", CultureInfo.InvariantCulture)}";
        });
        updated = HeartGravityPlusRegex().Replace(updated, m =>
        {
            double val = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * gravScale;
            return $"{m.Groups[1].Value} += {val.ToString("0.###", CultureInfo.InvariantCulture)}";
        });
        updated = HeartGravityMinusRegex().Replace(updated, m =>
        {
            double val = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * gravScale;
            return $"{m.Groups[1].Value} -= {val.ToString("0.###", CultureInfo.InvariantCulture)}";
        });
        updated = HeartChargeRegex().Replace(updated, $"charge = {newCharge}");

        if (string.Equals(updated, src, StringComparison.Ordinal))
            return false;

        importGroup.QueueReplace(code, updated);
        return true;
    }

    private static HashSet<string> CollectBulletObjectNames(UndertaleData data)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var bulletParents = new HashSet<string>(StringComparer.Ordinal)
        {
            "blt_parent", "blt_parent_noborder", "obj_bulletparent", "obj_bulletgenparent",
            "obj_asgorebulparent", "obj_sansbullet_parent", "obj_floweybullet_parent",
            "obj_spiderbulletparent", "obj_amalgambul_parent"
        };

        foreach (var obj in data.GameObjects)
        {
            string? name = obj?.Name?.Content;
            if (string.IsNullOrEmpty(name)) continue;

            if (name.StartsWith("blt_", StringComparison.Ordinal) || name == "obj_cfire" || name == "obj_cfiregen")
            {
                result.Add(name);
                continue;
            }

            var parent = obj!.ParentId;
            int guard = 0;
            while (parent != null && guard++ < 8)
            {
                string? pName = parent.Name?.Content;
                if (pName != null && bulletParents.Contains(pName))
                {
                    result.Add(name);
                    break;
                }
                parent = parent.ParentId;
            }
        }

        result.Remove("obj_heart");
        result.Remove("obj_battlecontroller");
        return result;
    }
}
