using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UndertaleModLib;
using UndertaleModLib.Models;

namespace UndertaleCorruptor;

/// <summary>
/// textdata_ja / textdata_en の ds_map_add 値側 push.s だけを抽出し、
/// 制御トークン骨格を固定して本文断片だけを全単射シャッフルする。
/// キー・共有リテラルを壊さない。
/// </summary>
public static partial class TextShuffle
{
    public sealed record TextShuffleResult(int PoolsShuffled, int ValuesModified, IReadOnlyList<string> Warnings);

    // obj_base_writer_Draw_0 / Alarm_0 / Other_11 / scr_gettext で裏付けを取った全制御トークン
    // 順序重要: 長いトークン (\[.\], /\^., /%%, /%, /*, %%) を短いトークン (/, %, &) より先に並べる
    [GeneratedRegex(@"\\\[[CGI1-9]\]|\\[MEFSTz*>].|\\[RGWYXBOLPpC]|\\$|\^.|/\^.|/%%|/%|/\*|%%|/|%|&", RegexOptions.Singleline)]
    private static partial Regex ControlTokenRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_]+$")]
    private static partial Regex KeySanityRegex();

    private sealed record SlotEntry(
        UndertaleInstruction Instr,
        string[] Parts,
        bool[] IsTextSlot,
        int[] TextSlotIndices,
        string[] LeadingWs,
        string[] TrailingWs,
        string[] CoreTexts);

    public static TextShuffleResult ShuffleTextData(
        UndertaleData data,
        float power,
        Random rng,
        bool includeChoicesInSamePool = true)
    {
        var warnings = new List<string>();
        power = Math.Clamp(power, 0f, 1f);
        if (power <= 0f)
            return new TextShuffleResult(0, 0, warnings);

        int pools = 0;
        int modified = 0;

        foreach (string scriptName in new[] { "gml_Script_textdata_ja", "gml_Script_textdata_en" })
        {
            var code = data.Code.ByName(scriptName);
            if (code is null)
                continue;

            var valueInstrs = ExtractDsMapAddValuePushes(code, warnings);
            if (valueInstrs.Count == 0)
                continue;

            pools++;
            modified += ShuffleInstructionValues(data, valueInstrs, power, rng, includeChoicesInSamePool);
        }

        if (pools == 0)
            warnings.Add("gml_Script_textdata_ja / textdata_en の ds_map_add 値が見つかりませんでした。");

        return new TextShuffleResult(pools, modified, warnings);
    }

    private static List<UndertaleInstruction> ExtractDsMapAddValuePushes(UndertaleCode code, List<string> warnings)
    {
        var pairs = new List<(UndertaleInstruction keyPush, UndertaleInstruction valPush)>();
        var ins = code.Instructions;

        for (int i = 0; i < ins.Count; i++)
        {
            var inst = ins[i];
            if (inst.Kind != UndertaleInstruction.Opcode.Call) continue;
            if (inst.ArgumentsCount != 3) continue;
            if (!string.Equals(inst.ValueFunction?.Name?.Content, "ds_map_add", StringComparison.Ordinal))
                continue;

            // GMS1.4 (BC16) は右→左 push: [val] [conv?] [key] [conv?] [map] [call ds_map_add(3)]
            int idx = i - 1;
            var mapArg = PopPrevValuePush(ins, ref idx);
            var keyArg = PopPrevValuePush(ins, ref idx);
            var valArg = PopPrevValuePush(ins, ref idx);

            if (mapArg == null || keyArg == null || valArg == null) continue;
            if (keyArg.Type1 != UndertaleInstruction.DataType.String || keyArg.ValueString?.Resource?.Content is null) continue;
            if (valArg.Type1 != UndertaleInstruction.DataType.String || valArg.ValueString?.Resource?.Content is null) continue;

            pairs.Add((keyArg, valArg));
        }

        if (pairs.Count == 0)
            return new List<UndertaleInstruction>();

        // 引数順序の自己検証（キーが英数字+_に90%以上一致しない場合は安全に中止）
        int keyValid = pairs.Count(p => KeySanityRegex().IsMatch(p.keyPush.ValueString!.Resource!.Content));
        double ratio = (double)keyValid / pairs.Count;
        if (ratio < 0.90)
        {
            warnings.Add($"{code.Name?.Content}: ds_map_add のキー判定率が低いため安全にスキップしました ({ratio:P1})。");
            return new List<UndertaleInstruction>();
        }

        return pairs.Select(p => p.valPush).ToList();
    }

    private static UndertaleInstruction? PopPrevValuePush(IList<UndertaleInstruction> ins, ref int idx)
    {
        while (idx >= 0)
        {
            var cur = ins[idx--];
            if (cur.Kind == UndertaleInstruction.Opcode.Conv)
                continue;
            if (cur.Kind is UndertaleInstruction.Opcode.Push
                or UndertaleInstruction.Opcode.PushGlb
                or UndertaleInstruction.Opcode.PushLoc
                or UndertaleInstruction.Opcode.PushBltn
                or UndertaleInstruction.Opcode.PushI)
            {
                return cur;
            }
            return null;
        }
        return null;
    }

    private static int ShuffleInstructionValues(
        UndertaleData data,
        List<UndertaleInstruction> valInstrs,
        float power,
        Random rng,
        bool includeChoicesInSamePool)
    {
        var entries = new List<SlotEntry>();
        var choiceEntries = new List<SlotEntry>();
        var regex = ControlTokenRegex();

        foreach (var instr in valInstrs)
        {
            string raw = instr.ValueString!.Resource!.Content;
            if (string.IsNullOrEmpty(raw) || raw == "%%%")
                continue;

            var parts = new List<string>();
            var isText = new List<bool>();
            var textIndices = new List<int>();
            var leadWs = new List<string>();
            var trailWs = new List<string>();
            var cores = new List<string>();

            int pos = 0;
            foreach (Match m in regex.Matches(raw))
            {
                if (m.Index > pos)
                {
                    AddTextChunk(raw.Substring(pos, m.Index - pos), parts, isText, textIndices, leadWs, trailWs, cores);
                }
                parts.Add(m.Value);
                isText.Add(false);
                pos = m.Index + m.Length;
            }
            if (pos < raw.Length)
            {
                AddTextChunk(raw.Substring(pos), parts, isText, textIndices, leadWs, trailWs, cores);
            }

            if (textIndices.Count == 0)
                continue;

            var entry = new SlotEntry(
                instr,
                parts.ToArray(),
                isText.ToArray(),
                textIndices.ToArray(),
                leadWs.ToArray(),
                trailWs.ToArray(),
                cores.ToArray());

            if (!includeChoicesInSamePool && raw.Contains(@"\>", StringComparison.Ordinal))
                choiceEntries.Add(entry);
            else
                entries.Add(entry);
        }

        int count = ShufflePool(data, entries, power, rng);
        if (!includeChoicesInSamePool)
            count += ShufflePool(data, choiceEntries, power, rng);
        return count;
    }

    private static void AddTextChunk(
        string chunk,
        List<string> parts,
        List<bool> isText,
        List<int> textIndices,
        List<string> leadWs,
        List<string> trailWs,
        List<string> cores)
    {
        if (string.IsNullOrWhiteSpace(chunk))
        {
            parts.Add(chunk);
            isText.Add(false);
            return;
        }

        int start = 0;
        while (start < chunk.Length && char.IsWhiteSpace(chunk[start])) start++;
        int end = chunk.Length;
        while (end > start && char.IsWhiteSpace(chunk[end - 1])) end--;

        textIndices.Add(parts.Count);
        leadWs.Add(chunk[..start]);
        cores.Add(chunk[start..end]);
        trailWs.Add(chunk[end..]);
        parts.Add(chunk);
        isText.Add(true);
    }

    private static int ShufflePool(UndertaleData data, List<SlotEntry> entries, float power, Random rng)
    {
        // 全スロットを 1 つの巨大プールへ展開して全単射シャッフル
        var refs = new List<(int entryIdx, int localIdx)>();
        var originals = new List<string>();

        for (int e = 0; e < entries.Count; e++)
        {
            for (int k = 0; k < entries[e].CoreTexts.Length; k++)
            {
                refs.Add((e, k));
                originals.Add(entries[e].CoreTexts[k]);
            }
        }

        if (refs.Count < 2)
            return 0;

        var selected = CorruptorEngine.PickSubsetIndices(refs.Count, power, rng);
        if (selected.Count < 2)
            return 0;

        var newCores = entries.Select(e => (string[])e.CoreTexts.Clone()).ToArray();
        var touchedEntries = new HashSet<int>();

        // 選ばれたスロット同士で全単射シャッフル（Fisher-Yates）
        for (int i = selected.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (selected[i], selected[j]) = (selected[j], selected[i]);
        }

        // 元位置 -> シャッフル後位置へ 1 対 1 割り当て
        var origOrder = selected.OrderBy(x => x).ToList();
        for (int i = 0; i < origOrder.Count; i++)
        {
            var dst = refs[origOrder[i]];
            newCores[dst.entryIdx][dst.localIdx] = originals[selected[i]];
            var src = refs[selected[i]];
            if (dst.entryIdx != src.entryIdx || dst.localIdx != src.localIdx)
                touchedEntries.Add(dst.entryIdx);
        }

        int changed = 0;
        // MakeString は線形探索なので、既存文字列を辞書化して再利用する
        var stringCache = new Dictionary<string, UndertaleString>(StringComparer.Ordinal);
        foreach (var existing in data.Strings)
            if (existing?.Content != null)
                stringCache.TryAdd(existing.Content, existing);
        var sb = new StringBuilder();
        foreach (int eIdx in touchedEntries)
        {
            var entry = entries[eIdx];
            sb.Clear();

            int local = 0;
            for (int p = 0; p < entry.Parts.Length; p++)
            {
                if (entry.IsTextSlot[p])
                {
                    sb.Append(entry.LeadingWs[local]);
                    sb.Append(newCores[eIdx][local]);
                    sb.Append(entry.TrailingWs[local]);
                    local++;
                }
                else
                {
                    sb.Append(entry.Parts[p]);
                }
            }

            string rebuilt = sb.ToString();
            string oldStr = entry.Instr.ValueString!.Resource!.Content;
            if (!string.Equals(rebuilt, oldStr, StringComparison.Ordinal))
            {
                if (!stringCache.TryGetValue(rebuilt, out var resource))
                {
                    resource = data.Strings.MakeString(rebuilt);
                    stringCache[rebuilt] = resource;
                }
                entry.Instr.ValueString.Resource = resource;
                changed++;
            }
        }

        return changed;
    }
}
