using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Underanalyzer.Decompiler;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Decompiler;

namespace UndertaleCorruptor;

public sealed record DebugPatchResult(int PatchedEntries, int PatchedBlocks, IReadOnlyList<string> Warnings);

/// <summary>
/// global.debug を立てず、選択項目の判定だけを有効化する。
/// アンカー・複合ブロック文単位分離・波括弧なし単文 if 対応・実件数検証付き。
/// </summary>
public static class DebugPatcher
{
    public static DebugPatchResult Apply(UndertaleData data, IReadOnlyCollection<string> selectedIds)
    {
        var warnings = new List<string>();
        var selectedEntries = new List<DebugEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (string id in selectedIds)
        {
            if (!seen.Add(id)) continue;
            if (DebugCatalog.TryGetById(id, out var entry))
                selectedEntries.Add(entry);
            else
                warnings.Add($"不明なデバッグ項目ID: {id}");
        }

        if (selectedEntries.Count == 0)
            return new DebugPatchResult(0, 0, warnings);

        var globalCtx = new GlobalDecompileContext(data);
        var settings = data.ToolInfo.DecompilerSettings;
        var importGroup = new CodeImportGroup(data, globalCtx, settings)
        {
            ThrowOnNoOpFindReplace = false
        };

        int patchedEntries = 0;
        int patchedBlocks = 0;

        foreach (var byCode in selectedEntries.GroupBy(e => e.CodeName, StringComparer.Ordinal))
        {
            var code = data.Code.ByName(byCode.Key);
            if (code is null)
            {
                warnings.Add($"コードが見つかりません: {byCode.Key}");
                continue;
            }

            string source = new DecompileContext(globalCtx, code, settings).DecompileToString();
            var (patched, entries, blocks, codeWarnings) =
                DebugPatcherCore.PatchCode(byCode.Key, source, byCode.ToList(), DebugCatalog.Entries);

            warnings.AddRange(codeWarnings);
            if (patched != null)
            {
                importGroup.QueueReplace(code, patched);
                patchedEntries += entries;
                patchedBlocks += blocks;
            }
        }

        if (patchedBlocks > 0)
            importGroup.Import();

        return new DebugPatchResult(patchedEntries, patchedBlocks, warnings);
    }
}

public static class DebugPatcherCore
{
    private readonly record struct GmlIfBlock(
        int Start, int End, int CondStart, int CondEnd, bool HasBraces, string Condition, string Body);
    private readonly record struct TextEdit(int Start, int End, string Replacement);

    public static (string? PatchedSource, int PatchedEntries, int PatchedBlocks, List<string> Warnings)
        PatchCode(string codeName, string rawSource, IReadOnlyList<DebugEntry> entriesForCode, IReadOnlyList<DebugEntry> allCatalogEntries)
    {
        var warnings = new List<string>();
        string source = rawSource.Replace("\r\n", "\n");
        var allBlocks = FindDebugIfBlocks(source);
        var edits = new List<TextEdit>();
        int patchedEntries = 0;
        int patchedBlocks = 0;

        foreach (var blockGroup in entriesForCode.GroupBy(e => (e.DebugValue, Anchor: e.BlockAnchor ?? "")))
        {
            int debugValue = blockGroup.Key.DebugValue;
            string anchor = blockGroup.Key.Anchor;

            var candidates = allBlocks
                .Where(b => ContainsDebugEquals(b.Condition, debugValue)
                         && (anchor.Length == 0
                             || b.Condition.Contains(anchor, StringComparison.Ordinal)
                             || b.Body.Contains(anchor, StringComparison.Ordinal)))
                .ToList();

            var wholeItems = blockGroup.Where(e => e.SubMatches is not { Length: > 0 }).ToList();
            var splitItems = blockGroup.Where(e => e.SubMatches is { Length: > 0 }).ToList();

            if (splitItems.Count == 0)
            {
                int expected = wholeItems.Max(e => e.ExpectedBlocks);
                if (candidates.Count != expected)
                    warnings.Add($"{codeName}: 期待 {expected} ブロックに対し {candidates.Count} ブロック一致 (anchor=\"{anchor}\")");
                if (candidates.Count == 0) continue;

                foreach (var blk in candidates)
                {
                    string newCond = ReplaceDebugEquals(blk.Condition, debugValue, out bool changed);
                    if (!changed) continue;
                    edits.Add(new TextEdit(blk.CondStart, blk.CondEnd, newCond));
                    patchedBlocks++;
                }
                patchedEntries += wholeItems.Count;
            }
            else
            {
                if (candidates.Count != 1)
                {
                    warnings.Add($"{codeName}: 複合ブロックが {candidates.Count} 件見つかりました (期待 1, anchor=\"{anchor}\")");
                    continue;
                }

                var blk = candidates[0];
                var allSiblingSubs = allCatalogEntries
                    .Where(e => e.CodeName == codeName
                             && e.DebugValue == debugValue
                             && (e.BlockAnchor ?? "") == anchor
                             && e.SubMatches is { Length: > 0 })
                    .ToList();

                var selectedSet = splitItems.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
                bool allSelected = allSiblingSubs.All(e => selectedSet.Contains(e.Id));

                if (allSelected || wholeItems.Count > 0)
                {
                    string newCond = ReplaceDebugEquals(blk.Condition, debugValue, out bool changed);
                    if (changed)
                    {
                        edits.Add(new TextEdit(blk.CondStart, blk.CondEnd, newCond));
                        patchedBlocks++;
                        patchedEntries += splitItems.Count + wholeItems.Count;
                    }
                    continue;
                }

                var statements = SplitTopLevelStatements(blk.Body);
                if (statements.Count == 0)
                {
                    warnings.Add($"{codeName}: 複合ブロック内の文を解析できませんでした");
                    continue;
                }

                var matchedPatterns = allSiblingSubs.ToDictionary(
                    s => s.Id, s => new bool[s.SubMatches!.Length], StringComparer.Ordinal);

                var sb = new StringBuilder();
                sb.Append("if (true)\n{\n");

                foreach (string rawStmt in statements)
                {
                    string stmt = rawStmt.Trim('\r', '\n').TrimEnd();
                    if (string.IsNullOrWhiteSpace(stmt)) continue;

                    DebugEntry? owner = null;
                    foreach (var sub in allSiblingSubs)
                    {
                        bool anyHit = false;
                        for (int m = 0; m < sub.SubMatches!.Length; m++)
                        {
                            if (stmt.Contains(sub.SubMatches[m], StringComparison.Ordinal))
                            {
                                matchedPatterns[sub.Id][m] = true;
                                anyHit = true;
                            }
                        }
                        if (anyHit && owner == null) owner = sub;
                    }

                    if (owner != null && selectedSet.Contains(owner.Id))
                    {
                        sb.Append(Indent(stmt, "    ")).Append('\n');
                    }
                    else
                    {
                        sb.Append($"    if (global.debug == {debugValue})\n    {{\n");
                        sb.Append(Indent(stmt, "        ")).Append('\n');
                        sb.Append("    }\n");
                    }
                }
                sb.Append('}');

                int matchedAnyCount = 0;
                foreach (var item in splitItems)
                {
                    bool[] hits = matchedPatterns[item.Id];
                    int hitCount = hits.Count(h => h);
                    if (hitCount == hits.Length)
                    {
                        patchedEntries++;
                        matchedAnyCount++;
                    }
                    else if (hitCount > 0)
                    {
                        patchedEntries++;
                        matchedAnyCount++;
                        var missing = item.SubMatches!.Where((_, idx) => !hits[idx]);
                        warnings.Add($"{codeName}: サブ項目 {item.Id} の一部パターンが見つかりませんでした: {string.Join(", ", missing)}");
                    }
                    else
                    {
                        warnings.Add($"{codeName}: サブ項目 {item.Id} に対応する文が見つかりませんでした");
                    }
                }

                if (matchedAnyCount > 0)
                {
                    edits.Add(new TextEdit(blk.Start, blk.End, sb.ToString()));
                    patchedBlocks++;
                }
            }
        }

        if (edits.Count == 0)
            return (null, 0, 0, warnings);

        var patched = new StringBuilder(source);
        foreach (var edit in edits.OrderByDescending(e => e.Start))
        {
            patched.Remove(edit.Start, edit.End - edit.Start);
            patched.Insert(edit.Start, edit.Replacement);
        }

        return (patched.ToString(), patchedEntries, patchedBlocks, warnings);
    }

    private static bool ContainsDebugEquals(string condition, int debugValue) =>
        Regex.IsMatch(condition, $@"\bglobal\.debug\s*==\s*{debugValue}\b");

    private static string ReplaceDebugEquals(string condition, int debugValue, out bool changed)
    {
        bool any = false;
        string result = Regex.Replace(
            condition, $@"\bglobal\.debug\s*==\s*{debugValue}\b",
            _ => { any = true; return "true"; });
        changed = any;
        return result;
    }

    private static string Indent(string text, string prefix)
    {
        var lines = text.Split('\n');
        int minIndent = int.MaxValue;
        for (int i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            int sp = 0;
            while (sp < lines[i].Length && lines[i][sp] == ' ') sp++;
            if (sp < minIndent) minIndent = sp;
        }
        if (minIndent == int.MaxValue) minIndent = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = string.IsNullOrWhiteSpace(lines[i])
                ? ""
                : prefix + lines[i][Math.Min(minIndent, lines[i].Length)..];
        }
        return string.Join('\n', lines);
    }

    private static List<GmlIfBlock> FindDebugIfBlocks(string src)
    {
        var blocks = new List<GmlIfBlock>();
        int n = src.Length;
        int i = 0;

        while (i < n)
        {
            if (SkipStringOrComment(src, ref i)) continue;

            if (src[i] == 'i' && i + 1 < n && src[i + 1] == 'f'
                && (i == 0 || !IsIdentChar(src[i - 1]))
                && (i + 2 >= n || !IsIdentChar(src[i + 2])))
            {
                int start = i;
                int p = SkipWhitespaceAndComments(src, i + 2);
                if (p < n && src[p] == '(')
                {
                    int condEnd = FindMatchingDelimiter(src, p, '(', ')');
                    if (condEnd >= 0)
                    {
                        int condStart = p + 1;
                        string condition = src.Substring(condStart, condEnd - condStart);
                        int b = SkipWhitespaceAndComments(src, condEnd + 1);

                        if (b < n && src[b] == '{')
                        {
                            int bodyEnd = FindMatchingDelimiter(src, b, '{', '}');
                            if (bodyEnd >= 0)
                            {
                                string body = src.Substring(b + 1, bodyEnd - b - 1);
                                if (condition.Contains("global.debug", StringComparison.Ordinal))
                                {
                                    blocks.Add(new GmlIfBlock(start, bodyEnd + 1, condStart, condEnd, true, condition, body));
                                    i = bodyEnd + 1;
                                    continue;
                                }
                            }
                        }
                        else if (b < n && condition.Contains("global.debug", StringComparison.Ordinal))
                        {
                            int stmtEnd = FindSingleStatementEnd(src, b);
                            if (stmtEnd > b)
                            {
                                string body = src.Substring(b, stmtEnd - b);
                                blocks.Add(new GmlIfBlock(start, stmtEnd, condStart, condEnd, false, condition, body));
                                i = stmtEnd;
                                continue;
                            }
                        }
                    }
                }
            }
            i++;
        }

        return blocks;
    }

    private static int FindSingleStatementEnd(string src, int start)
    {
        int n = src.Length;
        int i = start;
        int paren = 0;
        int brace = 0;
        bool enteredBrace = false;

        while (i < n)
        {
            if (SkipStringOrComment(src, ref i)) continue;
            char c = src[i];
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '{') { brace++; enteredBrace = true; }
            else if (c == '}')
            {
                brace--;
                if (enteredBrace && brace == 0 && paren == 0)
                {
                    i++;
                    int look = SkipWhitespaceAndComments(src, i);
                    bool hasElse = look + 4 <= n
                                   && string.Compare(src, look, "else", 0, 4, StringComparison.Ordinal) == 0
                                   && (look + 4 == n || !IsIdentChar(src[look + 4]));
                    if (!hasElse) return i;
                    continue;
                }
            }
            else if (c == ';' && paren == 0 && brace == 0)
            {
                i++;
                int look = SkipWhitespaceAndComments(src, i);
                bool hasElse = look + 4 <= n
                               && string.Compare(src, look, "else", 0, 4, StringComparison.Ordinal) == 0
                               && (look + 4 == n || !IsIdentChar(src[look + 4]));
                if (!hasElse) return i;
                i = SkipWhitespaceAndComments(src, look + 4);
                continue;
            }
            i++;
        }
        return -1;
    }

    private static List<string> SplitTopLevelStatements(string body)
    {
        var result = new List<string>();
        int n = body.Length;
        int i = 0;

        while (i < n)
        {
            i = SkipWhitespaceAndComments(body, i);
            if (i >= n) break;

            int lineStart = i;
            while (lineStart > 0 && body[lineStart - 1] == ' ') lineStart--;

            int end = FindSingleStatementEnd(body, i);
            if (end <= i) break;

            result.Add(body.Substring(lineStart, end - lineStart));
            i = end;
        }
        return result;
    }

    private static int FindMatchingDelimiter(string src, int openPos, char openChar, char closeChar)
    {
        int depth = 0;
        int i = openPos;
        while (i < src.Length)
        {
            if (SkipStringOrComment(src, ref i)) continue;
            if (src[i] == openChar) depth++;
            else if (src[i] == closeChar)
            {
                depth--;
                if (depth == 0) return i;
            }
            i++;
        }
        return -1;
    }

    private static int SkipWhitespaceAndComments(string src, int i)
    {
        while (i < src.Length)
        {
            if (char.IsWhiteSpace(src[i])) { i++; continue; }
            if (src[i] == '/' && i + 1 < src.Length)
            {
                if (src[i + 1] == '/') { i += 2; while (i < src.Length && src[i] != '\n') i++; continue; }
                if (src[i + 1] == '*') { i += 2; while (i + 1 < src.Length && !(src[i] == '*' && src[i + 1] == '/')) i++; i = Math.Min(src.Length, i + 2); continue; }
            }
            break;
        }
        return i;
    }

    private static bool SkipStringOrComment(string src, ref int i)
    {
        char c = src[i];
        if (c == '"' || c == '\'')
        {
            char quote = c;
            i++;
            while (i < src.Length)
            {
                if (src[i] == '\\' && i + 1 < src.Length) { i += 2; continue; }
                if (src[i] == quote) { i++; break; }
                i++;
            }
            return true;
        }
        if (c == '/' && i + 1 < src.Length)
        {
            if (src[i + 1] == '/') { i += 2; while (i < src.Length && src[i] != '\n') i++; return true; }
            if (src[i + 1] == '*') { i += 2; while (i + 1 < src.Length && !(src[i] == '*' && src[i + 1] == '/')) i++; i = Math.Min(src.Length, i + 2); return true; }
        }
        return false;
    }

    private static bool IsIdentChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';
}
