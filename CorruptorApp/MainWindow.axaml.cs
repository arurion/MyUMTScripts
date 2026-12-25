using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace UndertaleCorruptor
{
    public partial class MainWindow : Window
    {
        private readonly AppSettings _settings = AppSettings.Load();

        private static string ConfigDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config", "UndertaleCorruptor");

        private static string HistoryLogPath => Path.Combine(ConfigDir, "seedHistory.log");
        private readonly WinFileTreeController _corruptTree;
        private readonly WinFileTreeController _debugTree;
        private string _outputPath = "";
        private bool _isGenerating;
        private bool _syncingPower;
        private float _basePower = 0.6f;

        public MainWindow(string[] args)
        {
            if (args.Length >= 1)
                _settings.LastInputWin = args[0];

            InitializeComponent();

            TxtInputWin.Text = _settings.LastInputWin;
            TxtRunnerPath.Text = _settings.RunnerPath;
            ChkUseBox64.IsChecked = _settings.UseBox64;
            TxtBox64Path.Text = _settings.Box64Path;
            TxtBox64Path.IsEnabled = _settings.UseBox64;
            TxtProductionDir.Text = _settings.ProductionOutputBaseDir;

            _corruptTree = new WinFileTreeController(CorruptTreeList);
            _debugTree = new WinFileTreeController(DebugTreeList);

            var (corruptRoots, debugRoots) = BuildTrees();
            _corruptTree.Load(corruptRoots);
            _debugTree.Load(debugRoots);

            CorruptTreeList.SelectionChanged += (_, _) => UpdateItemPowerPanel();
            Closing += (_, _) => _settings.Save();
            UpdateItemPowerPanel();
            UpdateSummary();
            LblConfigPaths.Text =
                $"設定ファイル: {Path.Combine(ConfigDir, "settings.json")}\n" +
                $"履歴ログ: {HistoryLogPath}（生成ボタンを押した時点でSeedとPowerを追記）";
        }

        private (List<WinFileTreeNode> corrupt, List<WinFileTreeNode> debug) BuildTrees()
        {
            void WatchCheck(WinFileTreeNode node)
            {
                node.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(WinFileTreeNode.IsChecked))
                        UpdateSummary();
                };
            }

            WinFileTreeNode AddOpt(WinFileTreeNode parent, string text, string tag)
            {
                var opt = new CorruptOption { OriginalText = text, TagName = tag };
                var node = parent.AddChild(text, opt, isChecked: true, isExpanded: true);
                WatchCheck(node);
                return node;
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
                WatchCheck(parent.AddChild(entry.Label, opt, isChecked: false, isExpanded: false));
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


        private void UpdateSummary()
        {
            if (_isGenerating || LblStatus == null) return;

            int corruptCount = 0;
            _corruptTree.CollectChecked(opt =>
            {
                if (opt.TagName != "ProtectFrisk") corruptCount++;
            });

            int debugCount = 0;
            _debugTree.CollectChecked(_ => debugCount++);

            string summary = $"コラプト: {corruptCount}件  /  デバッグ: {debugCount}件";
            LblStatus.Text = string.IsNullOrEmpty(_outputPath)
                ? summary
                : $"{summary}  —  前回出力: {Path.GetFileName(_outputPath)}";
        }

        private void OnBasePowerSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
        {
            if (_syncingPower || TxtPower == null) return;
            _syncingPower = true;
            _basePower = Math.Clamp((float)e.NewValue, 0f, 1f);
            TxtPower.Text = _basePower.ToString("F2", CultureInfo.InvariantCulture);
            RefreshItemPowerWatermark();
            _syncingPower = false;
        }

        private void OnBasePowerTextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_syncingPower || SldBasePower == null) return;
            if (float.TryParse(TxtPower.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float p))
            {
                _syncingPower = true;
                _basePower = Math.Clamp(p, 0f, 1f);
                SldBasePower.Value = _basePower;
                RefreshItemPowerWatermark();
                _syncingPower = false;
            }
        }

        private void RefreshItemPowerWatermark()
        {
            if (TxtItemPower == null || SldItemPower == null) return;
            var node = _corruptTree?.SelectedNode;
            if (node?.Option != null && node.Option.TagName != "ProtectFrisk" && node.Option.Power < 0)
            {
                TxtItemPower.Watermark = _basePower.ToString("F2", CultureInfo.InvariantCulture);
                SldItemPower.Value = _basePower;
            }
        }

        private void OnItemPowerSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
        {
            if (_syncingPower) return;
            var node = _corruptTree?.SelectedNode;
            if (node?.Option == null || node.Option.TagName == "ProtectFrisk") return;

            _syncingPower = true;
            float p = Math.Clamp((float)Math.Round(e.NewValue, 2), 0f, 1f);
            node.Option.Power = p;
            TxtItemPower.Text = p.ToString("F2", CultureInfo.InvariantCulture);
            LblItemPower.Text = $"個別 Power — {node.Option.OriginalText}";
            BtnResetItemPower.IsEnabled = true;
            node.UpdateDisplay();
            _syncingPower = false;
        }

        private void OnItemPowerTextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_syncingPower) return;
            var node = _corruptTree?.SelectedNode;
            if (node?.Option == null || node.Option.TagName == "ProtectFrisk") return;

            if (float.TryParse(TxtItemPower.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float p))
            {
                _syncingPower = true;
                p = Math.Clamp(p, 0f, 1f);
                node.Option.Power = p;
                SldItemPower.Value = p;
                LblItemPower.Text = $"個別 Power — {node.Option.OriginalText}";
                BtnResetItemPower.IsEnabled = true;
                node.UpdateDisplay();
                _syncingPower = false;
            }
        }

        private void UpdateItemPowerPanel()
        {
            if (LblItemPower == null || SldItemPower == null || TxtItemPower == null || BtnResetItemPower == null) return;

            _syncingPower = true;
            var node = _corruptTree.SelectedNode;
            if (node?.Option != null && node.Option.TagName != "ProtectFrisk")
            {
                bool isDefault = node.Option.Power < 0;
                LblItemPower.Text = isDefault
                    ? $"個別 Power — {node.Option.OriginalText}（既定値を使用中）"
                    : $"個別 Power — {node.Option.OriginalText}";
                SldItemPower.IsEnabled = true;
                TxtItemPower.IsEnabled = true;
                BtnResetItemPower.IsEnabled = !isDefault;
                SldItemPower.Value = isDefault ? _basePower : node.Option.Power;
                TxtItemPower.Text = isDefault ? "" : node.Option.Power.ToString("F2", CultureInfo.InvariantCulture);
                TxtItemPower.Watermark = _basePower.ToString("F2", CultureInfo.InvariantCulture);
            }
            else
            {
                LblItemPower.Text = "個別 Power — 項目を選択";
                SldItemPower.IsEnabled = false;
                TxtItemPower.IsEnabled = false;
                BtnResetItemPower.IsEnabled = false;
                SldItemPower.Value = _basePower;
                TxtItemPower.Text = "";
                TxtItemPower.Watermark = "既定";
            }
            _syncingPower = false;
        }

        private void OnRandomSeedClicked(object? sender, RoutedEventArgs e)
        {
            TxtSeed.Text = Random.Shared.Next(1, 99999999).ToString(CultureInfo.InvariantCulture);
        }

        private void OnResetItemPowerClicked(object? sender, RoutedEventArgs e)
        {
            var node = _corruptTree.SelectedNode;
            if (node?.Option == null) return;

            node.Option.Power = -1f;
            node.UpdateDisplay();
            UpdateItemPowerPanel();
        }

        private void OnSettingsTextChanged(object? sender, TextChangedEventArgs e)
        {
            _settings.LastInputWin = TxtInputWin.Text ?? "";
            _settings.RunnerPath = TxtRunnerPath.Text ?? "";
            _settings.ProductionOutputBaseDir = TxtProductionDir.Text ?? "";
        }

        private void OnBox64OptionChanged(object? sender, RoutedEventArgs e)
        {
            bool useBox64 = ChkUseBox64.IsChecked ?? false;
            _settings.UseBox64 = useBox64;
            _settings.Box64Path = TxtBox64Path.Text ?? "box64";
            TxtBox64Path.IsEnabled = useBox64;
        }

        private void OnOpenConfigFolderClicked(object? sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(ConfigDir);
                if (OperatingSystem.IsWindows())
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ConfigDir}\"") { UseShellExecute = true });
                else if (OperatingSystem.IsMacOS())
                    Process.Start("open", ConfigDir);
                else
                    Process.Start("xdg-open", ConfigDir);
            }
            catch { }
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
            float powerValue = _basePower;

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

            string logSavedPath = HistoryLogPath;
            Directory.CreateDirectory(ConfigDir);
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
            LblStatus.Text = $"生成中 (Seed {seedValue}, コラプト {finalTargetPowers.Count}件 / デバッグ {debugTargets.Count}箇所)...";

            try
            {
                string backupPath = await Task.Run(() =>
                    CorruptorEngine.Generate(inputPath, cacheOutput, seedValue, finalTargetPowers, debugTargets));

                _outputPath = cacheOutput;
                BtnTestRun.IsEnabled = true;
                BtnProductionRun.IsEnabled = true;
                _isGenerating = false;
                UpdateSummary();

                await ShowMessageAsync("生成完了",
                    $"[出力]\n{_outputPath}\n\n[原本バックアップ]\n{backupPath}\n\n[履歴ログ]\n{logSavedPath}");
            }
            catch (Exception ex)
            {
                _isGenerating = false;
                LblStatus.Text = "エラー: " + ex.Message;
                await ShowMessageAsync("エラー", ex.Message);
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
                await ShowMessageAsync("エラー", "「本番用コピーの保存先」フォルダが指定されていません。");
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
