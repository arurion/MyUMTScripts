using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace UndertaleCorruptor;

/// <summary>GUI / CLI で完全に同一フォーマットの実行記録。100% 再現可能。</summary>
public sealed record RunRecord(
    string AppName,
    string InputPath,
    string OutputPath,
    int Seed,
    float BasePower,
    IReadOnlyDictionary<string, float> EnabledPowers,
    IReadOnlyCollection<string> DebugIds,
    IReadOnlyList<string> Warnings)
{
    public string FormatSettingsFile()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"app={AppName}");
        sb.AppendLine($"generated_at={DateTime.Now:yyyy-MM-ddTHH:mm:sszzz}");
        sb.AppendLine($"input={Path.GetFullPath(InputPath)}");
        sb.AppendLine($"output={Path.GetFullPath(OutputPath)}");
        sb.AppendLine($"seed={Seed}");
        sb.AppendLine($"base_power={BasePower.ToString("F2", CultureInfo.InvariantCulture)}");

        var enabled = CorruptorEngine.AllTags.Where(EnabledPowers.ContainsKey).ToArray();
        var disabled = CorruptorEngine.AllTags.Where(t => !EnabledPowers.ContainsKey(t)).ToArray();

        sb.AppendLine("enabled=" + string.Join(",", enabled));
        sb.AppendLine("disabled=" + string.Join(",", disabled));
        sb.AppendLine("debug_ids=" + string.Join(",", DebugIds.Distinct(StringComparer.Ordinal)));

        foreach (string tag in enabled)
        {
            if (tag == "ProtectFrisk") continue;
            sb.AppendLine($"power.{tag}={EnabledPowers[tag].ToString("F2", CultureInfo.InvariantCulture)}");
        }

        if (Warnings.Count > 0)
        {
            sb.AppendLine("warnings=" + Warnings.Count);
            foreach (string w in Warnings)
                sb.AppendLine("warning=" + w.Replace('\n', ' ').Replace('\r', ' '));
        }

        return sb.ToString();
    }

    public string FormatHistoryLine()
    {
        var parts = new List<string>();
        foreach (string tag in CorruptorEngine.AllTags)
        {
            if (EnabledPowers.TryGetValue(tag, out float val))
            {
                if (tag != "ProtectFrisk" && Math.Abs(val - BasePower) > 0.0001f)
                    parts.Add($"[{tag}:{val.ToString("F2", CultureInfo.InvariantCulture)}]");
            }
            else
            {
                parts.Add($"[{tag}:OFF]");
            }
        }

        var debugDistinct = DebugIds.Distinct(StringComparer.Ordinal).ToList();
        if (debugDistinct.Count > 0)
            parts.Add($"[Debug:{string.Join(",", debugDistinct)}]");

        return $"[{DateTime.Now:yyyy/MM/dd HH:mm:ss}] App:{AppName} Seed:{Seed} BasePower:{BasePower.ToString("F2", CultureInfo.InvariantCulture)} In:{Path.GetFileName(InputPath)} Out:{Path.GetFileName(OutputPath)} {string.Concat(parts)}";
    }

    public void SaveHistoryAndSidecar(bool writeSidecar, IList<string> warningsOut)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.AppendAllText(AppPaths.HistoryLogPath, FormatHistoryLine() + Environment.NewLine, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            warningsOut.Add($"履歴ログの保存に失敗しました ({AppPaths.HistoryLogPath}): {ex.Message}");
        }

        if (writeSidecar)
        {
            try
            {
                AtomicFile.WriteAllText(OutputPath + ".settings.txt", FormatSettingsFile(), overwrite: true);
            }
            catch (Exception ex)
            {
                warningsOut.Add($"条件ファイルの保存に失敗しました ({OutputPath}.settings.txt): {ex.Message}");
            }
        }
    }
}
