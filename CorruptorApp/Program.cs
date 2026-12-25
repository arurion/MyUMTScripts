using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Eto;
using Eto.Forms;
using Eto.Drawing;
using UndertaleModLib;
using UndertaleModLib.Models;
using UndertaleModLib.Compiler;

namespace UndertaleCorruptor
{
    public class AppSettings
    {
        public string LastInputWin { get; set; } = "";
        public string ProductionOutputBaseDir { get; set; } = "";
        public string RunnerPath { get; set; } = "";
        public bool UseBox64 { get; set; } = false;
        public string Box64Path { get; set; } = "box64";

        private static string SettingsDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "UndertaleCorruptor");

        private static string SettingsPath => Path.Combine(SettingsDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                    if (loaded != null) return loaded;
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsPath, json);
            }
            catch { }
        }
    }

    public class CorruptOption
    {
        public string OriginalText = "";
        public string TagName = "";
        public float Power = -1f;
    }

    public class CorruptNodeItem : TreeGridItem
    {
        public bool IsChecked { get; set; }
        public CorruptOption? Option { get; set; }
        public string DisplayTitle { get; set; } = "";

        public CorruptNodeItem(string title, CorruptOption? opt = null, bool isChecked = true)
        {
            DisplayTitle = title;
            Option = opt;
            IsChecked = isChecked;
            Expanded = true;
            UpdateDisplay();
        }

        public void UpdateDisplay()
        {
            if (Option != null && Option.TagName != "ProtectFrisk" && !Option.TagName.StartsWith("Debug:"))
            {
                if (Option.Power < 0)
                    DisplayTitle = Option.OriginalText + " [Default]";
                else
                    DisplayTitle = Option.OriginalText + $" [Power: {Option.Power:F2}]";
            }
            Values = new object[] { IsChecked, DisplayTitle };
        }

        public void SetCheckedRecursive(bool check)
        {
            IsChecked = check;
            Values[0] = check;
            foreach (CorruptNodeItem child in Children.OfType<CorruptNodeItem>())
            {
                child.SetCheckedRecursive(check);
            }
        }
    }

    public class MainForm : Form
    {
        private AppSettings settings = AppSettings.Load();
        private string outputPath = "";

        private TextBox txtInputWin = null!;
        private TextBox txtRunnerPath = null!;
        private TextBox txtBox64Path = null!;
        private CheckBox chkUseBox64 = null!;
        private TextBox txtProductionDir = null!;

        private TextBox txtSeed = null!;
        private TextBox txtPower = null!;
        private TreeGridItemCollection rootNodes = new();
        private TreeGridItemCollection debugRootNodes = new();

        private Label lblItemPower = null!;
        private TextBox txtItemPower = null!;
        private Button btnSetItemPower = null!;
        private Button btnResetItemPower = null!;

        private Button btnApply = null!;
        private Button btnTestRun = null!;
        private Button btnProductionRun = null!;
        private Label lblStatus = null!;
        private bool isGenerating = false;

        public MainForm(string[] args)
        {
            if (args.Length >= 1) settings.LastInputWin = args[0];

            Title = "Custom Corruptor (Advanced Options)";
            ClientSize = new Size(620, 840);
            MinimumSize = new Size(560, 720);

            InitializeUI();

            Closing += (s, e) => settings.Save();
        }

        private void InitializeUI()
        {
            var lblInfo = new Label
            {
                Text = "破壊する項目とPowerを指定してください。\n各項目をクリックすると、個別にPowerを微調整できます。",
                Font = Fonts.Sans(SystemFonts.Default().Size, FontStyle.Bold)
            };

            var lblFileSection = new Label { Text = "【ファイル設定】", Font = Fonts.Sans(SystemFonts.Default().Size, FontStyle.Bold) };

            txtInputWin = new TextBox { Text = settings.LastInputWin, Width = 300 };
            var btnBrowseInput = new Button { Text = "参照...", Width = 70 };
            btnBrowseInput.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Title = "対象の .win ファイルを選択" };
                dlg.Filters.Add(new FileFilter("GameMaker Data File (*.win)", ".win"));
                dlg.Filters.Add(new FileFilter("すべてのファイル", ".*"));
                if (!string.IsNullOrEmpty(txtInputWin.Text) && File.Exists(txtInputWin.Text))
                    dlg.Directory = new Uri(Path.GetDirectoryName(Path.GetFullPath(txtInputWin.Text))!);

                if (dlg.ShowDialog(this) == DialogResult.Ok)
                {
                    txtInputWin.Text = dlg.FileName;
                    settings.LastInputWin = dlg.FileName;
                }
            };
            var rowInput = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { new Label { Text = "入力 .win:", Width = 100, VerticalAlignment = VerticalAlignment.Center }, txtInputWin, btnBrowseInput }
            };

            txtRunnerPath = new TextBox { Text = settings.RunnerPath, Width = 300 };
            var btnBrowseRunner = new Button { Text = "参照...", Width = 70 };
            btnBrowseRunner.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Title = "UNDERTALE Runner (実行ファイル) を選択" };
                dlg.Filters.Add(new FileFilter("すべてのファイル", ".*"));
                if (!string.IsNullOrEmpty(txtRunnerPath.Text) && File.Exists(txtRunnerPath.Text))
                    dlg.Directory = new Uri(Path.GetDirectoryName(Path.GetFullPath(txtRunnerPath.Text))!);

                if (dlg.ShowDialog(this) == DialogResult.Ok)
                {
                    txtRunnerPath.Text = dlg.FileName;
                    settings.RunnerPath = dlg.FileName;
                }
            };
            var rowRunner = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { new Label { Text = "ランナー:", Width = 100, VerticalAlignment = VerticalAlignment.Center }, txtRunnerPath, btnBrowseRunner }
            };

            chkUseBox64 = new CheckBox { Text = "Box64経由で起動する", Checked = settings.UseBox64 };
            chkUseBox64.CheckedChanged += (s, e) => settings.UseBox64 = chkUseBox64.Checked ?? false;

            txtBox64Path = new TextBox { Text = settings.Box64Path, Width = 240 };
            txtBox64Path.TextChanged += (s, e) => settings.Box64Path = txtBox64Path.Text;
            var rowBox64 = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { chkUseBox64, new Label { Text = "box64コマンド:", VerticalAlignment = VerticalAlignment.Center }, txtBox64Path }
            };

            txtProductionDir = new TextBox { Text = settings.ProductionOutputBaseDir, Width = 300 };
            var btnBrowseProdDir = new Button { Text = "参照...", Width = 70 };
            btnBrowseProdDir.Click += (s, e) =>
            {
                var dlg = new SelectFolderDialog { Title = "本番起動用の保存先フォルダを選択" };
                if (!string.IsNullOrEmpty(txtProductionDir.Text) && Directory.Exists(txtProductionDir.Text))
                    dlg.Directory = txtProductionDir.Text;

                if (dlg.ShowDialog(this) == DialogResult.Ok)
                {
                    txtProductionDir.Text = dlg.Directory;
                    settings.ProductionOutputBaseDir = dlg.Directory;
                }
            };
            var rowProdDir = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { new Label { Text = "本番保存先:", Width = 100, VerticalAlignment = VerticalAlignment.Center }, txtProductionDir, btnBrowseProdDir }
            };

            var lblSeed = new Label { Text = "Seed:", VerticalAlignment = VerticalAlignment.Center };
            txtSeed = new TextBox { Text = "0", Width = 80 };
            var btnRandomSeed = new Button { Text = "乱数", Width = 50 };
            btnRandomSeed.Click += (s, e) => { txtSeed.Text = new Random().Next(1, 99999999).ToString(); };

            var lblPower = new Label { Text = "全体(Base) Power:", VerticalAlignment = VerticalAlignment.Center };
            txtPower = new TextBox { Text = "0.6", Width = 50 };

            var topBar = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { lblSeed, txtSeed, btnRandomSeed, lblPower, txtPower }
            };

            BuildTree();

            var nodeCheckBoxes = new Dictionary<CorruptNodeItem, CheckBox>();
            var nodeLabels = new Dictionary<CorruptNodeItem, Label>();
            var nodeRows = new Dictionary<CorruptNodeItem, Control>();
            var nodeToggles = new Dictionary<CorruptNodeItem, Label>();
            var nodeParents = new Dictionary<CorruptNodeItem, CorruptNodeItem?>();

            bool IsNodeVisible(CorruptNodeItem node)
            {
                var parent = nodeParents[node];
                while (parent != null)
                {
                    if (!parent.Expanded) return false;
                    parent = nodeParents[parent];
                }
                return true;
            }

            void RefreshTreeRows()
            {
                foreach (var pair in nodeCheckBoxes)
                {
                    pair.Value.Checked = pair.Key.IsChecked;
                    pair.Key.UpdateDisplay();
                    nodeLabels[pair.Key].Text = pair.Key.DisplayTitle;
                    nodeRows[pair.Key].Visible = IsNodeVisible(pair.Key);
                    nodeToggles[pair.Key].Text = pair.Key.Children.Count == 0 ? "" : (pair.Key.Expanded ? "−" : "+");
                }
            }

            void AddTreeRows(TreeGridItemCollection nodes, int depth, CorruptNodeItem? parent, bool[] ancestorHasNext, StackLayout treeRows)
            {
                var nodeList = nodes.OfType<CorruptNodeItem>().ToList();
                for (int i = 0; i < nodeList.Count; i++)
                {
                    var node = nodeList[i];
                    bool isLast = i == nodeList.Count - 1;
                    nodeParents[node] = parent;

                    var guide = new Drawable { Size = new Size(depth * 22, 24) };
                    guide.Paint += (s, e) =>
                    {
                        if (depth == 0) return;
                        var pen = new Pen(Colors.LightGrey, 1);
                        float midY = guide.Height / 2f;
                        for (int level = 0; level < depth - 1; level++)
                        {
                            if (!ancestorHasNext[level]) continue;
                            float x = level * 22 + 11;
                            e.Graphics.DrawLine(pen, x, 0, x, guide.Height);
                        }
                        float parentX = (depth - 1) * 22 + 11;
                        e.Graphics.DrawLine(pen, parentX, 0, parentX, isLast ? midY : guide.Height);
                        e.Graphics.DrawLine(pen, parentX, midY, guide.Width, midY);
                    };

                    var toggle = new Label
                    {
                        Text = node.Children.Count == 0 ? "" : "−",
                        Width = 16,
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextColor = Colors.Gray,
                        BackgroundColor = Colors.White,
                        Font = Fonts.Sans(SystemFonts.Default().Size, FontStyle.Bold)
                    };
                    var checkBox = new CheckBox { Checked = node.IsChecked };
                    var label = new Label
                    {
                        Text = node.DisplayTitle,
                        VerticalAlignment = VerticalAlignment.Center,
                        Font = node.Option == null
                            ? Fonts.Sans(SystemFonts.Default().Size, FontStyle.Bold)
                            : Fonts.Sans(SystemFonts.Default().Size)
                    };
                    nodeCheckBoxes[node] = checkBox;
                    nodeLabels[node] = label;
                    nodeToggles[node] = toggle;

                    toggle.MouseDown += (s, e) =>
                    {
                        if (node.Children.Count == 0) return;
                        node.Expanded = !node.Expanded;
                        RefreshTreeRows();
                    };
                    checkBox.CheckedChanged += (s, e) =>
                    {
                        node.SetCheckedRecursive(checkBox.Checked ?? false);
                        RefreshTreeRows();
                    };
                    label.MouseDown += (s, e) => SelectNode(node);

                    var row = new StackLayout
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 4,
                        Items = { guide, toggle, checkBox, label }
                    };
                    nodeRows[node] = row;
                    treeRows.Items.Add(row);

                    var childAncestors = ancestorHasNext.Concat(new[] { !isLast }).ToArray();
                    AddTreeRows(node.Children, depth + 1, node, childAncestors, treeRows);
                }
            }

            void SelectNode(CorruptNodeItem node)
            {
                foreach (var pair in nodeLabels)
                    pair.Value.BackgroundColor = pair.Key == node ? Colors.LightBlue : Colors.Transparent;

                if (node.Option != null && node.Option.TagName != "ProtectFrisk" && !node.Option.TagName.StartsWith("Debug:"))
                {
                    lblItemPower.Text = $"選択中: {node.Option.OriginalText}";
                    txtItemPower.Enabled = true;
                    btnSetItemPower.Enabled = true;
                    btnResetItemPower.Enabled = true;
                    txtItemPower.Text = node.Option.Power < 0 ? "" : node.Option.Power.ToString("F2");
                }
                else
                {
                    lblItemPower.Text = "項目を選択してください (個別設定可能)";
                    txtItemPower.Enabled = false;
                    btnSetItemPower.Enabled = false;
                    btnResetItemPower.Enabled = false;
                    txtItemPower.Text = "";
                }
            }

            Scrollable MakeTreeView(TreeGridItemCollection roots)
            {
                var rows = new StackLayout { Orientation = Orientation.Vertical, Spacing = 0, Padding = new Padding(6) };
                AddTreeRows(roots, 0, null, Array.Empty<bool>(), rows);
                return new Scrollable
                {
                    Content = rows,
                    Border = BorderType.Line,
                    BackgroundColor = Colors.White,
                    MinimumSize = new Size(0, 300)
                };
            }
            var treeView = MakeTreeView(rootNodes);
            var debugTreeView = MakeTreeView(debugRootNodes);
            RefreshTreeRows();

            lblItemPower = new Label { Text = "項目を選択してください (個別設定可能)" };
            txtItemPower = new TextBox { Width = 50, Enabled = false };
            btnSetItemPower = new Button { Text = "適用", Enabled = false, Width = 50 };
            btnResetItemPower = new Button { Text = "デフォルトに戻す", Enabled = false, Width = 110 };

            btnSetItemPower.Click += (s, e) =>
            {
                var node = nodeLabels.FirstOrDefault(pair => pair.Value.BackgroundColor == Colors.LightBlue).Key;
                if (node?.Option != null)
                {
                    if (float.TryParse(txtItemPower.Text, out float p))
                    {
                        if (p < 0f) p = 0f;
                        if (p > 1f) p = 1f;
                        node.Option.Power = p;
                        txtItemPower.Text = p.ToString("F2");
                        RefreshTreeRows();
                    }
                }
            };

            btnResetItemPower.Click += (s, e) =>
            {
                var node = nodeLabels.FirstOrDefault(pair => pair.Value.BackgroundColor == Colors.LightBlue).Key;
                if (node?.Option != null)
                {
                    node.Option.Power = -1f;
                    txtItemPower.Text = "";
                    RefreshTreeRows();
                }
            };

            var itemPowerBar = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Items = { txtItemPower, btnSetItemPower, btnResetItemPower }
            };

            btnApply = new Button
            {
                Text = "Corrupt !!",
                Size = new Size(180, 40),
                BackgroundColor = Colors.LightCoral,
                Font = Fonts.Sans(SystemFonts.Default().Size, FontStyle.Bold)
            };
            btnApply.Click += OnCorruptClicked;

            btnTestRun = new Button { Text = "テスト起動", Size = new Size(140, 40), Enabled = false };
            btnTestRun.Click += (s, e) => LaunchRunner(outputPath, isProduction: false);

            btnProductionRun = new Button { Text = "本番起動", Size = new Size(140, 40), Enabled = false, BackgroundColor = Colors.LightGoldenrodYellow };
            btnProductionRun.Click += (s, e) => OnProductionRunClicked();

            var actionBar = new TableLayout
            {
                Spacing = new Size(0, 0),
                Rows = { new TableRow(null, btnApply, null) }
            };

            var launchBar = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Items = { btnTestRun, btnProductionRun }
            };
            var fileSettings = new StackLayout
            {
                Orientation = Orientation.Vertical,
                Spacing = 6,
                Padding = new Padding(6),
                Items = { rowInput, rowRunner, rowBox64, rowProdDir, launchBar }
            };
            var fileExpander = new Expander
            {
                Header = lblFileSection,
                Content = fileSettings,
                Expanded = string.IsNullOrWhiteSpace(settings.LastInputWin)
            };

            lblStatus = new Label { Text = "" };

            // コラプト項目とデバッグ機能は別メニュー（タブ）に分ける
            var corruptPageLayout = new DynamicLayout { Padding = new Padding(6), Spacing = new Size(6, 6) };
            corruptPageLayout.Add(treeView, yscale: true);
            corruptPageLayout.Add(lblItemPower);
            corruptPageLayout.Add(itemPowerBar);

            var debugPageLayout = new DynamicLayout { Padding = new Padding(6), Spacing = new Size(6, 6) };
            debugPageLayout.Add(new Label { Text = "global.debugは立てず、選択した機能だけを強制有効化します（既定オフ）" });
            debugPageLayout.Add(debugTreeView, yscale: true);

            var tabs = new TabControl
            {
                Pages =
                {
                    new TabPage { Text = "コラプト", Content = corruptPageLayout },
                    new TabPage { Text = "デバッグ機能", Content = debugPageLayout }
                }
            };

            var layout = new DynamicLayout { Padding = new Padding(15), Spacing = new Size(8, 8) };
            layout.Add(lblInfo);
            layout.Add(topBar);
            layout.Add(tabs, yscale: true);
            layout.Add(actionBar, xscale: true);
            layout.Add(lblStatus);
            layout.Add(fileExpander);

            Content = layout;
        }

        private void BuildTree()
        {
            CorruptNodeItem AddOption(TreeGridItemCollection parent, string text, string tag)
            {
                var opt = new CorruptOption { OriginalText = text, TagName = tag };
                var node = new CorruptNodeItem(text, opt, isChecked: true);
                parent.Add(node);
                return node;
            }

            var gfxNode = new CorruptNodeItem("【グラフィック崩壊】", null, true);
            rootNodes.Add(gfxNode);
            var sprNode = AddOption(gfxNode.Children, "スプライト(画像)をシャッフル", "ShuffleSprites");
            AddOption(sprNode.Children, "フリスク(主人公)の見た目を保護", "ProtectFrisk");
            AddOption(gfxNode.Children, "背景画像とマップチップをシャッフル", "ShuffleBackgrounds");

            var audioNode = new CorruptNodeItem("【オーディオ崩壊】", null, true);
            rootNodes.Add(audioNode);
            AddOption(audioNode.Children, "BGMを個別にシャッフル", "ShuffleBGM");
            AddOption(audioNode.Children, "効果音(SE)を個別にシャッフル", "ShuffleSE");
            AddOption(audioNode.Children, "★ BGMとSEをすべて混ぜてカオスにシャッフル", "ShuffleAudioMixed");

            var textNode = new CorruptNodeItem("【テキスト崩壊】", null, true);
            rootNodes.Add(textNode);
            AddOption(textNode.Children, "テキスト(セリフ)をシャッフル", "ShuffleDialogs");
            AddOption(textNode.Children, "フォントをシャッフル", "ShuffleFonts");

            var eventNode = new CorruptNodeItem("【イベント・挙動崩壊】", null, true);
            rootNodes.Add(eventNode);
            AddOption(eventNode.Children, "会話・調査イベントをシャッフル", "ShuffleEvents");
            AddOption(eventNode.Children, "パス(移動軌道)をシャッフル", "ShufflePaths");

            var roomNode = new CorruptNodeItem("【ルーム・空間崩壊】", null, true);
            rootNodes.Add(roomNode);
            AddOption(roomNode.Children, "マップ配置物の見た目(スプライト)を無作為化", "CorruptObjSprite");
            AddOption(roomNode.Children, "マップ配置物のサイズ(スケール)を崩壊", "CorruptObjScale");
            AddOption(roomNode.Children, "ルームの背景設定を書き換え", "CorruptRoomBG");

            // デバッグ機能の強制有効化（global.debugは立てない。既定オフ・折りたたみ）
            var debugRoot = new CorruptNodeItem("【デバッグ機能強制有効化】", null, false);
            debugRootNodes.Add(debugRoot);
            var debugCategories = new Dictionary<string, CorruptNodeItem>();
            for (int i = 0; i < DebugCatalog.Entries.Length; i++)
            {
                var entry = DebugCatalog.Entries[i];
                CorruptNodeItem parent = debugRoot;
                string pathKey = "";
                foreach (string category in entry.CategoryPath)
                {
                    pathKey += "/" + category;
                    if (!debugCategories.TryGetValue(pathKey, out var categoryNode))
                    {
                        categoryNode = new CorruptNodeItem(category, null, false) { Expanded = false };
                        parent.Children.Add(categoryNode);
                        debugCategories[pathKey] = categoryNode;
                    }
                    parent = categoryNode;
                }
                var opt = new CorruptOption { OriginalText = entry.Label, TagName = $"Debug:{i}" };
                parent.Children.Add(new CorruptNodeItem(entry.Label, opt, isChecked: false));
            }
        }

        private async void OnCorruptClicked(object? sender, EventArgs e)
        {
            if (isGenerating) return;

            string inputPath = txtInputWin.Text;

            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
            {
                MessageBox.Show(this, $"入力ファイルが見つかりません:\n{inputPath}", "エラー", MessageBoxType.Error);
                return;
            }
            settings.LastInputWin = inputPath;

            int.TryParse(txtSeed.Text, out int seedValue);
            float.TryParse(txtPower.Text, out float powerValue);
            if (powerValue < 0) powerValue = 0;
            if (powerValue > 1) powerValue = 1;

            var finalTargetPowers = new Dictionary<string, float>();
            var debugTargets = new List<string>();
            void Collect(TreeGridItemCollection nodes)
            {
                foreach (CorruptNodeItem node in nodes.OfType<CorruptNodeItem>())
                {
                    if (node.IsChecked && node.Option != null)
                    {
                        if (node.Option.TagName.StartsWith("Debug:"))
                        {
                            int index = int.Parse(node.Option.TagName.Substring("Debug:".Length));
                            debugTargets.AddRange(DebugCatalog.Entries[index].Targets);
                        }
                        else if (node.Option.TagName == "ProtectFrisk")
                            finalTargetPowers[node.Option.TagName] = 1.0f;
                        else
                            finalTargetPowers[node.Option.TagName] = node.Option.Power < 0 ? powerValue : node.Option.Power;
                    }
                    Collect(node.Children);
                }
            }
            Collect(rootNodes);
            Collect(debugRootNodes);

            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "UndertaleCorruptor");
            Directory.CreateDirectory(cacheDir);
            string cacheOutput = Path.Combine(cacheDir, $"corrupt_seed{seedValue}.win");

            string logSavedPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "seedHistory.log");
            try
            {
                string customLog = "";
                foreach (var kvp in finalTargetPowers)
                {
                    if (kvp.Key != "ProtectFrisk" && kvp.Value != powerValue)
                        customLog += $" [{kvp.Key}:{kvp.Value:F2}]";
                }
                string logLine = $"[{DateTime.Now:yyyy/MM/dd HH:mm:ss}] Seed: {seedValue}, BasePower: {powerValue:F2}{customLog}\r\n";
                File.AppendAllText(logSavedPath, logLine);
            }
            catch { }

            // 生成は数十秒かかるためUIスレッドで回さない（画面フリーズ防止）
            isGenerating = true;
            btnApply.Enabled = false;
            btnTestRun.Enabled = false;
            btnProductionRun.Enabled = false;
            lblStatus.Text = "生成中...（画面はそのまま操作できます）";
            try
            {
                // 原本を上書きしないための停止条件（エンジン側でも同じ確認をする）
                if (string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(cacheOutput), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("入力ファイルと出力先が同じです。原本を上書きしないため中止します。");

                // 原本バックアップの保持と上書き防止はエンジン側で行う
                string backupPath = await Task.Run(() =>
                    CorruptorEngine.Generate(inputPath, cacheOutput, seedValue, finalTargetPowers, debugTargets));

                outputPath = cacheOutput;
                btnTestRun.Enabled = true;
                btnProductionRun.Enabled = true;
                lblStatus.Text = "生成完了";

                string finalMsg = "* CUSTOM CORRUPTION APPLIED SUCCESSFULLY *\n\n[一時保存先]\n" + outputPath +
                                   "\n\n[原本バックアップ]\n" + backupPath +
                                   "\n\n「テスト起動」または「本番起動」で実行できます。\n\n[履歴ログの保存先]\n" + logSavedPath;
                MessageBox.Show(this, finalMsg, "完了", MessageBoxType.Information);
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

        private void LaunchRunner(string winFilePath, bool isProduction)
        {
            if (string.IsNullOrWhiteSpace(winFilePath) || !File.Exists(winFilePath))
            {
                MessageBox.Show(this, "起動対象の .win ファイルがありません。先に Corrupt を実行してください。", "エラー", MessageBoxType.Error);
                return;
            }

            string runnerPath = txtRunnerPath.Text;
            if (string.IsNullOrWhiteSpace(runnerPath) || !File.Exists(runnerPath))
            {
                MessageBox.Show(this, $"ランナーの実行ファイルが見つかりません:\n{runnerPath}\n\n「ランナー」欄でUNDERTALEのrunnerファイルを指定してください。", "エラー", MessageBoxType.Error);
                return;
            }

            string fileName;
            List<string> argList = new List<string>();

            if (chkUseBox64.Checked ?? false)
            {
                fileName = string.IsNullOrWhiteSpace(txtBox64Path.Text) ? "box64" : txtBox64Path.Text;
                argList.Add(runnerPath);
            }
            else
            {
                fileName = runnerPath;
            }

            argList.Add("-game");
            argList.Add(winFilePath);

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    WorkingDirectory = Path.GetDirectoryName(runnerPath) ?? Environment.CurrentDirectory,
                    UseShellExecute = false
                };
                foreach (var a in argList) psi.ArgumentList.Add(a);

                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "ランナーの起動に失敗しました:\n" + ex.Message, "エラー", MessageBoxType.Error);
            }
        }

        private void OnProductionRunClicked()
        {
            if (string.IsNullOrWhiteSpace(outputPath) || !File.Exists(outputPath))
            {
                MessageBox.Show(this, "起動対象がありません。先に Corrupt を実行してください。", "エラー", MessageBoxType.Error);
                return;
            }

            string baseDir = txtProductionDir.Text;
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                MessageBox.Show(this, "「本番保存先」フォルダが指定されていません。", "エラー", MessageBoxType.Error);
                return;
            }

            try
            {
                Directory.CreateDirectory(baseDir);
                string buildDirName = $"corrupt_{DateTime.Now:yyyyMMdd_HHmmss}_seed{txtSeed.Text}";
                string buildDir = Path.Combine(baseDir, buildDirName);
                Directory.CreateDirectory(buildDir);

                string destWin = Path.Combine(buildDir, "data.win");
                File.Copy(outputPath, destWin, overwrite: true);

                LaunchRunner(destWin, isProduction: true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "本番用フォルダの作成に失敗しました:\n" + ex.Message, "エラー", MessageBoxType.Error);
            }
        }
    }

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
