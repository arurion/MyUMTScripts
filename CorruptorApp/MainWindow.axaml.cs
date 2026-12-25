using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace UndertaleCorruptor
{
    public partial class MainWindow : Window
    {
        private readonly AppSettings _settings = AppSettings.Load();
        private readonly WinFileTreeController _corruptTree;
        private readonly WinFileTreeController _debugTree;
        private string _outputPath = "";
        private bool _isGenerating;

        public MainWindow(string[] args)
        {
            if (args.Length >= 1)
                _settings.LastInputWin = args[0];

            InitializeComponent();

            TxtInputWin.Text = _settings.LastInputWin;
            TxtRunnerPath.Text = _settings.RunnerPath;
            ChkUseBox64.IsChecked = _settings.UseBox64;
            TxtBox64Path.Text = _settings.Box64Path;
            TxtProductionDir.Text = _settings.ProductionOutputBaseDir;
            FileExpander.IsExpanded = string.IsNullOrWhiteSpace(_settings.LastInputWin);

            _corruptTree = new WinFileTreeController(CorruptTreeList);
            _debugTree = new WinFileTreeController(DebugTreeList);

            var (corruptRoots, debugRoots) = BuildTrees();
            _corruptTree.Load(corruptRoots);
            _debugTree.Load(debugRoots);

            CorruptTreeList.SelectionChanged += (_, _) => UpdateItemPowerPanel();
            Closing += (_, _) => _settings.Save();
            UpdateItemPowerPanel();
        }

        private static (List<WinFileTreeNode> corrupt, List<WinFileTreeNode> debug) BuildTrees()
        {
            static WinFileTreeNode AddOpt(WinFileTreeNode parent, string text, string tag)
            {
                var opt = new CorruptOption { OriginalText = text, TagName = tag };
                return parent.AddChild(text, opt, isChecked: true, isExpanded: true);
            }

            var corrupt = new List<WinFileTreeNode>();

            var gfx = new WinFileTreeNode("【グラフィック崩壊】");
            var spr = AddOpt(gfx, "スプライト(画像)をシャッフル", "ShuffleSprites");
            AddOpt(spr, "フリスク(主人公)の見た目を保護", "ProtectFrisk");
            AddOpt(gfx, "背景画像とマップチップをシャッフル", "ShuffleBackgrounds");
            corrupt.Add(gfx);

            var audio = new WinFileTreeNode("【オーディオ崩壊】");
            AddOpt(audio, "BGMを個別にシャッフル", "ShuffleBGM");
            AddOpt(audio, "効果音(SE)を個別にシャッフル", "ShuffleSE");
            AddOpt(audio, "★ BGMとSEをすべて混ぜてカオスにシャッフル", "ShuffleAudioMixed");
            corrupt.Add(audio);

            var text = new WinFileTreeNode("【テキスト崩壊】");
            AddOpt(text, "テキスト(セリフ)をシャッフル", "ShuffleDialogs");
            AddOpt(text, "フォントをシャッフル", "ShuffleFonts");
            corrupt.Add(text);

            var ev = new WinFileTreeNode("【イベント・挙動崩壊】");
            AddOpt(ev, "会話・調査イベントをシャッフル", "ShuffleEvents");
            AddOpt(ev, "パス(移動軌道)をシャッフル", "ShufflePaths");
            corrupt.Add(ev);

            var room = new WinFileTreeNode("【ルーム・空間崩壊】");
            AddOpt(room, "マップ配置物の見た目(スプライト)を無作為化", "CorruptObjSprite");
            AddOpt(room, "マップ配置物のサイズ(スケール)を崩壊", "CorruptObjScale");
            AddOpt(room, "ルームの背景設定を書き換え", "CorruptRoomBG");
            corrupt.Add(room);

            var debug = new List<WinFileTreeNode>();
            var debugRoot = new WinFileTreeNode("【デバッグ機能強制有効化】", null, isChecked: false, isExpanded: true);
            debug.Add(debugRoot);

            var categories = new Dictionary<string, WinFileTreeNode>();
            for (int i = 0; i < DebugCatalog.Entries.Length; i++)
            {
                var entry = DebugCatalog.Entries[i];
                var parent = debugRoot;
                string pathKey = "";
                foreach (string category in entry.CategoryPath)
                {
                    pathKey += "/" + category;
                    if (!categories.TryGetValue(pathKey, out var catNode))
                    {
                        catNode = parent.AddChild(category, null, isChecked: false, isExpanded: false);
                        categories[pathKey] = catNode;
                    }
                    parent = catNode;
                }
                var opt = new CorruptOption { OriginalText = entry.Label, TagName = $"Debug:{i}" };
                parent.AddChild(entry.Label, opt, isChecked: false, isExpanded: false);
            }

            return (corrupt, debug);
        }

        private void OnBranchToggleRequested(object? sender, EventArgs e)
        {
            if (sender is TreeBranchControl { Node: { } node })
            {
                if (!_corruptTree.ToggleIfContains(node))
                    _debugTree.ToggleIfContains(node);
            }
        }

        private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
        {
            // CheckBox上のダブルクリックはチェック操作だけにする
            if (e.Source is CheckBox) return;
            if (sender is Control { DataContext: WinFileTreeNode { HasChildren: true } node })
            {
                if (!_corruptTree.ToggleIfContains(node))
                    _debugTree.ToggleIfContains(node);
            }
        }

        private void UpdateItemPowerPanel()
        {
            var node = _corruptTree.SelectedNode;
            if (node?.Option != null && node.Option.TagName != "ProtectFrisk")
            {
                LblItemPower.Text = $"選択中: {node.Option.OriginalText}";
                TxtItemPower.IsEnabled = true;
                BtnSetItemPower.IsEnabled = true;
                BtnResetItemPower.IsEnabled = true;
                TxtItemPower.Text = node.Option.Power < 0
                    ? ""
                    : node.Option.Power.ToString("F2", CultureInfo.InvariantCulture);
            }
            else
            {
                LblItemPower.Text = "項目を選択してください (個別設定可能)";
                TxtItemPower.IsEnabled = false;
                BtnSetItemPower.IsEnabled = false;
                BtnResetItemPower.IsEnabled = false;
                TxtItemPower.Text = "";
            }
        }

        private void OnRandomSeedClicked(object? sender, RoutedEventArgs e)
        {
            TxtSeed.Text = Random.Shared.Next(1, 99999999).ToString(CultureInfo.InvariantCulture);
        }

        private void OnSetItemPowerClicked(object? sender, RoutedEventArgs e)
        {
            var node = _corruptTree.SelectedNode;
            if (node?.Option == null) return;

            if (float.TryParse(TxtItemPower.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float p))
            {
                p = Math.Clamp(p, 0f, 1f);
                node.Option.Power = p;
                TxtItemPower.Text = p.ToString("F2", CultureInfo.InvariantCulture);
                node.UpdateDisplay();
            }
        }

        private void OnResetItemPowerClicked(object? sender, RoutedEventArgs e)
        {
            var node = _corruptTree.SelectedNode;
            if (node?.Option == null) return;

            node.Option.Power = -1f;
            TxtItemPower.Text = "";
            node.UpdateDisplay();
        }

        private void OnSettingsTextChanged(object? sender, TextChangedEventArgs e)
        {
            _settings.LastInputWin = TxtInputWin.Text ?? "";
            _settings.RunnerPath = TxtRunnerPath.Text ?? "";
            _settings.ProductionOutputBaseDir = TxtProductionDir.Text ?? "";
        }

        private void OnBox64OptionChanged(object? sender, RoutedEventArgs e)
        {
            _settings.UseBox64 = ChkUseBox64.IsChecked ?? false;
            _settings.Box64Path = TxtBox64Path.Text ?? "box64";
        }

        private async void OnBrowseInputClicked(object? sender, RoutedEventArgs e)
        {
            var path = await PickFileAsync("対象の .win ファイルを選択", TxtInputWin.Text, winOnly: true);
            if (path != null)
            {
                TxtInputWin.Text = path;
                _settings.LastInputWin = path;
            }
        }

        private async void OnBrowseRunnerClicked(object? sender, RoutedEventArgs e)
        {
            var path = await PickFileAsync("UNDERTALE Runner (実行ファイル) を選択", TxtRunnerPath.Text, winOnly: false);
            if (path != null)
            {
                TxtRunnerPath.Text = path;
                _settings.RunnerPath = path;
            }
        }

        private async void OnBrowseProdDirClicked(object? sender, RoutedEventArgs e)
        {
            IStorageFolder? start = null;
            if (!string.IsNullOrEmpty(TxtProductionDir.Text) && Directory.Exists(TxtProductionDir.Text))
                start = await StorageProvider.TryGetFolderFromPathAsync(TxtProductionDir.Text);

            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "本番起動用の保存先フォルダを選択",
                AllowMultiple = false,
                SuggestedStartLocation = start
            });
            if (folders.Count > 0)
            {
                string local = folders[0].Path.LocalPath;
                TxtProductionDir.Text = local;
                _settings.ProductionOutputBaseDir = local;
            }
        }

        private async Task<string?> PickFileAsync(string title, string? currentPath, bool winOnly)
        {
            IStorageFolder? start = null;
            if (!string.IsNullOrEmpty(currentPath) && File.Exists(currentPath))
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(currentPath));
                if (!string.IsNullOrEmpty(dir))
                    start = await StorageProvider.TryGetFolderFromPathAsync(dir);
            }

            var filters = new List<FilePickerFileType>();
            if (winOnly)
                filters.Add(new FilePickerFileType("GameMaker Data File (*.win)") { Patterns = new[] { "*.win" } });
            filters.Add(FilePickerFileTypes.All);

            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                SuggestedStartLocation = start,
                FileTypeFilter = filters
            });
            return files.Count > 0 ? files[0].Path.LocalPath : null;
        }

        private async void OnCorruptClicked(object? sender, RoutedEventArgs e)
        {
            if (_isGenerating) return;

            string inputPath = TxtInputWin.Text ?? "";
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
            {
                await ShowMessageAsync("エラー", $"入力ファイルが見つかりません:\n{inputPath}");
                return;
            }
            _settings.LastInputWin = inputPath;

            int.TryParse(TxtSeed.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seedValue);
            if (!float.TryParse(TxtPower.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float powerValue))
                powerValue = 0.6f;
            powerValue = Math.Clamp(powerValue, 0f, 1f);

            var finalTargetPowers = new Dictionary<string, float>();
            _corruptTree.CollectChecked(opt =>
            {
                if (opt.TagName == "ProtectFrisk")
                    finalTargetPowers[opt.TagName] = 1.0f;
                else
                    finalTargetPowers[opt.TagName] = opt.Power < 0 ? powerValue : opt.Power;
            });

            var debugTargets = new List<string>();
            _debugTree.CollectChecked(opt =>
            {
                if (opt.TagName.StartsWith("Debug:", StringComparison.Ordinal))
                {
                    int index = int.Parse(opt.TagName.AsSpan("Debug:".Length), CultureInfo.InvariantCulture);
                    debugTargets.AddRange(DebugCatalog.Entries[index].Targets);
                }
            });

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
                        customLog += $" [{kvp.Key}:{kvp.Value.ToString("F2", CultureInfo.InvariantCulture)}]";
                }
                string logLine = $"[{DateTime.Now:yyyy/MM/dd HH:mm:ss}] Seed: {seedValue}, BasePower: {powerValue.ToString("F2", CultureInfo.InvariantCulture)}{customLog}\r\n";
                File.AppendAllText(logSavedPath, logLine);
            }
            catch { }

            _isGenerating = true;
            BtnApply.IsEnabled = false;
            BtnTestRun.IsEnabled = false;
            BtnProductionRun.IsEnabled = false;
            LblStatus.Text = "生成中...（画面はそのまま操作できます）";

            try
            {
                string backupPath = await Task.Run(() =>
                    CorruptorEngine.Generate(inputPath, cacheOutput, seedValue, finalTargetPowers, debugTargets));

                _outputPath = cacheOutput;
                BtnTestRun.IsEnabled = true;
                BtnProductionRun.IsEnabled = true;
                LblStatus.Text = "生成完了";

                await ShowMessageAsync("完了",
                    "* CUSTOM CORRUPTION APPLIED SUCCESSFULLY *\n\n" +
                    $"[一時保存先]\n{_outputPath}\n\n" +
                    $"[原本バックアップ]\n{backupPath}\n\n" +
                    "「テスト起動」または「本番起動」で実行できます。\n\n" +
                    $"[履歴ログの保存先]\n{logSavedPath}");
            }
            catch (Exception ex)
            {
                LblStatus.Text = "エラー";
                await ShowMessageAsync("エラー", "エラーが発生しました:\n" + ex.Message);
            }
            finally
            {
                _isGenerating = false;
                BtnApply.IsEnabled = true;
            }
        }

        private async void OnTestRunClicked(object? sender, RoutedEventArgs e)
            => await LaunchRunnerAsync(_outputPath);

        private async void OnProductionRunClicked(object? sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_outputPath) || !File.Exists(_outputPath))
            {
                await ShowMessageAsync("エラー", "起動対象がありません。先に Corrupt を実行してください。");
                return;
            }

            string baseDir = TxtProductionDir.Text ?? "";
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                await ShowMessageAsync("エラー", "「本番保存先」フォルダが指定されていません。");
                return;
            }

            try
            {
                Directory.CreateDirectory(baseDir);
                string buildDirName = $"corrupt_{DateTime.Now:yyyyMMdd_HHmmss}_seed{TxtSeed.Text}";
                string buildDir = Path.Combine(baseDir, buildDirName);
                Directory.CreateDirectory(buildDir);

                string destWin = Path.Combine(buildDir, "data.win");
                File.Copy(_outputPath, destWin, overwrite: true);

                await LaunchRunnerAsync(destWin);
            }
            catch (Exception ex)
            {
                await ShowMessageAsync("エラー", "本番用フォルダの作成に失敗しました:\n" + ex.Message);
            }
        }

        private async Task LaunchRunnerAsync(string winFilePath)
        {
            if (string.IsNullOrWhiteSpace(winFilePath) || !File.Exists(winFilePath))
            {
                await ShowMessageAsync("エラー", "起動対象の .win ファイルがありません。先に Corrupt を実行してください。");
                return;
            }

            string runnerPath = TxtRunnerPath.Text ?? "";
            if (string.IsNullOrWhiteSpace(runnerPath) || !File.Exists(runnerPath))
            {
                await ShowMessageAsync("エラー", $"ランナーの実行ファイルが見つかりません:\n{runnerPath}\n\n「ランナー」欄でUNDERTALEのrunnerファイルを指定してください。");
                return;
            }

            bool useBox64 = ChkUseBox64.IsChecked ?? false;
            string fileName = useBox64
                ? (string.IsNullOrWhiteSpace(TxtBox64Path.Text) ? "box64" : TxtBox64Path.Text!)
                : runnerPath;

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    WorkingDirectory = Path.GetDirectoryName(runnerPath) ?? Environment.CurrentDirectory,
                    UseShellExecute = false
                };
                if (useBox64) psi.ArgumentList.Add(runnerPath);
                psi.ArgumentList.Add("-game");
                psi.ArgumentList.Add(winFilePath);

                Process.Start(psi);
            }
            catch (Exception ex)
            {
                await ShowMessageAsync("エラー", "ランナーの起動に失敗しました:\n" + ex.Message);
            }
        }

        private async Task ShowMessageAsync(string title, string message)
        {
            var okBtn = new Button
            {
                Content = "OK",
                Width = 90,
                HorizontalAlignment = HorizontalAlignment.Right,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };

            var dlg = new Window
            {
                Title = title,
                Width = 460,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(16),
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                        okBtn
                    }
                }
            };

            okBtn.Click += (_, _) => dlg.Close();
            await dlg.ShowDialog(this);
        }
    }
}
