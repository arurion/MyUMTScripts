using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Eto;
using Eto.Forms;
using Eto.Drawing;
using UndertaleModLib;
using UndertaleModLib.Compiler;

// DebugToggleApp: UNDERTALEのデバッグ機能を選択して強制有効化する独立ツール。
// global.debugは立てず、選択コード内の if (global.debug == 1) を if (true) に書き換える。
// 項目一覧はCorruptorAppのDebugCatalog.csを共有している。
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

    public class MainForm : Form
    {
        private TextBox txtInputWin = null!;
        private TextBox txtRunnerPath = null!;
        private Button btnApply = null!;
        private Button btnLaunch = null!;
        private Label lblStatus = null!;
        private string outputPath = "";
        private bool isGenerating = false;
        private readonly List<(CheckBox check, DebugEntry entry)> entryChecks = new();

        public MainForm(string[] args)
        {
            Title = "Debug Functions Toggle";
            ClientSize = new Size(640, 720);
            MinimumSize = new Size(520, 600);

            var lblInfo = new Label
            {
                Text = "global.debugは立てず、チェックした機能だけを強制有効化します。",
                Font = Fonts.Sans(SystemFonts.Default().Size, FontStyle.Bold)
            };

            txtInputWin = new TextBox { Text = args.Length >= 1 ? args[0] : "", Width = 340 };
            var btnBrowseInput = new Button { Text = "参照...", Width = 70 };
            btnBrowseInput.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Title = "対象の .win ファイルを選択" };
                dlg.Filters.Add(new FileFilter("GameMaker Data File (*.win)", ".win"));
                dlg.Filters.Add(new FileFilter("すべてのファイル", ".*"));
                if (dlg.ShowDialog(this) == DialogResult.Ok) txtInputWin.Text = dlg.FileName;
            };
            var rowInput = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { new Label { Text = "入力 .win:", Width = 90, VerticalAlignment = VerticalAlignment.Center }, txtInputWin, btnBrowseInput }
            };

            txtRunnerPath = new TextBox { Width = 340 };
            var btnBrowseRunner = new Button { Text = "参照...", Width = 70 };
            btnBrowseRunner.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Title = "UNDERTALE Runner (実行ファイル) を選択" };
                dlg.Filters.Add(new FileFilter("すべてのファイル", ".*"));
                if (dlg.ShowDialog(this) == DialogResult.Ok) txtRunnerPath.Text = dlg.FileName;
            };
            var rowRunner = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { new Label { Text = "ランナー:", Width = 90, VerticalAlignment = VerticalAlignment.Center }, txtRunnerPath, btnBrowseRunner }
            };

            // カテゴリ見出し + チェックボックス一覧
            var rows = new StackLayout { Orientation = Orientation.Vertical, Spacing = 2, Padding = new Padding(6) };
            string lastPath = "";
            var categoryChecks = new List<(CheckBox check, List<CheckBox> children)>();
            List<CheckBox>? currentChildren = null;
            foreach (var entry in DebugCatalog.Entries)
            {
                string path = string.Join(" / ", entry.CategoryPath);
                if (path != lastPath)
                {
                    lastPath = path;
                    currentChildren = new List<CheckBox>();
                    var children = currentChildren;
                    var catCheck = new CheckBox { Text = path, Checked = false };
                    catCheck.CheckedChanged += (s, e) =>
                    {
                        foreach (var child in children) child.Checked = catCheck.Checked;
                    };
                    categoryChecks.Add((catCheck, children));
                    rows.Items.Add(catCheck);
                }
                var check = new CheckBox { Text = "    " + entry.Label, Checked = false };
                entryChecks.Add((check, entry));
                currentChildren!.Add(check);
                rows.Items.Add(check);
            }
            var treeView = new Scrollable { Content = rows, Border = BorderType.Line, BackgroundColor = Colors.White };

            btnApply = new Button
            {
                Text = "選択した特権を解放！",
                Size = new Size(220, 40),
                BackgroundColor = Colors.LightBlue,
                Font = Fonts.Sans(SystemFonts.Default().Size, FontStyle.Bold)
            };
            btnApply.Click += OnApplyClicked;

            btnLaunch = new Button { Text = "テスト起動", Size = new Size(140, 40), Enabled = false };
            btnLaunch.Click += (s, e) => LaunchRunner();

            lblStatus = new Label { Text = "" };

            var layout = new DynamicLayout { Padding = new Padding(15), Spacing = new Size(8, 8) };
            layout.Add(lblInfo);
            layout.Add(rowInput);
            layout.Add(rowRunner);
            layout.Add(treeView, yscale: true);
            layout.Add(new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Items = { btnApply, btnLaunch }
            });
            layout.Add(lblStatus);
            Content = layout;
        }

        private async void OnApplyClicked(object? sender, EventArgs e)
        {
            if (isGenerating) return;
            string inputPath = txtInputWin.Text;
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
            {
                MessageBox.Show(this, $"入力ファイルが見つかりません:\n{inputPath}", "エラー", MessageBoxType.Error);
                return;
            }
            var targets = entryChecks.Where(x => x.check.Checked == true)
                                     .SelectMany(x => x.entry.Targets)
                                     .ToList();
            if (targets.Count == 0)
            {
                MessageBox.Show(this, "有効化する機能が選択されていません。", "エラー", MessageBoxType.Error);
                return;
            }

            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "UndertaleCorruptor");
            Directory.CreateDirectory(cacheDir);
            string cacheOutput = Path.Combine(cacheDir, "debug_enabled.win");

            isGenerating = true;
            btnApply.Enabled = false;
            btnLaunch.Enabled = false;
            lblStatus.Text = "生成中...（画面はそのまま操作できます）";
            try
            {
                var (backupPath, queued) = await Task.Run(() => DebugEngine.Apply(inputPath, cacheOutput, targets));
                outputPath = cacheOutput;
                btnLaunch.Enabled = true;
                lblStatus.Text = "生成完了";
                MessageBox.Show(this,
                    $"完了しました！\n\n書き換え対象コード: {queued}件\n[出力]\n{outputPath}\n\n[原本バックアップ]\n{backupPath}",
                    "完了", MessageBoxType.Information);
            }
            catch (Exception ex)
            {
                lblStatus.Text = "エラー";
                MessageBox.Show(this, "エラーが発生しました:\n" + ex.Message, "エラー", MessageBoxType.Error);
            }
            finally
            {
                isGenerating = false;
                btnApply.Enabled = true;
            }
        }

        private void LaunchRunner()
        {
            if (string.IsNullOrWhiteSpace(outputPath) || !File.Exists(outputPath))
            {
                MessageBox.Show(this, "起動対象がありません。先に生成してください。", "エラー", MessageBoxType.Error);
                return;
            }
            string runnerPath = txtRunnerPath.Text;
            if (string.IsNullOrWhiteSpace(runnerPath) || !File.Exists(runnerPath))
            {
                MessageBox.Show(this, $"ランナーの実行ファイルが見つかりません:\n{runnerPath}", "エラー", MessageBoxType.Error);
                return;
            }
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = runnerPath,
                    WorkingDirectory = Path.GetDirectoryName(runnerPath) ?? Environment.CurrentDirectory,
                    UseShellExecute = false
                };
                psi.ArgumentList.Add("-game");
                psi.ArgumentList.Add(outputPath);
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "ランナーの起動に失敗しました:\n" + ex.Message, "エラー", MessageBoxType.Error);
            }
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

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (Cli.IsCliInvocation(args)) return Cli.Run(args);
#if WINDOWS
            new Application(Platforms.Wpf).Run(new MainForm(args));
#else
            new Application(Platforms.Gtk).Run(new MainForm(args));
#endif
            return 0;
        }
    }
}
