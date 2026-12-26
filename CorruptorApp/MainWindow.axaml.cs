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
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace UndertaleCorruptor;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly WinFileTreeController _corruptTree;
    private readonly WinFileTreeController _debugTree;
    private string _outputPath = "";
    private int _lastGeneratedSeed;
    private bool _isGenerating;
    private bool _loadingSettings;
    private bool _syncingPower;
    private float _basePower = 0.6f;

    public MainWindow(string[] args)
    {
        if (args.Length >= 1)
            _settings.LastInputWin = args[0];

        InitializeComponent();

        _loadingSettings = true;
        try
        {
            TxtInputWin.Text = _settings.LastInputWin;
            TxtRunnerPath.Text = _settings.RunnerPath;
            ChkUseBox64.IsChecked = _settings.UseBox64;
            TxtBox64Path.Text = _settings.Box64Path;
            TxtBox64Path.IsEnabled = _settings.UseBox64;
            TxtProductionDir.Text = _settings.ProductionOutputBaseDir;
        }
        finally
        {
            _loadingSettings = false;
        }

        _corruptTree = new WinFileTreeController(CorruptTreeList);
        _debugTree = new WinFileTreeController(DebugTreeList);

        var (corruptRoots, debugRoots) = BuildTrees();
        _corruptTree.Load(corruptRoots);
        _debugTree.Load(debugRoots);

        CorruptTreeList.SelectionChanged += (_, _) => UpdateItemPowerPanel();
        Closing += (_, _) => SaveSettingsQuiet();

        UpdateItemPowerPanel();
        UpdateSummary();
        LblConfigPaths.Text =
            $"設定ファイル: {AppSettings.SettingsPath}\n" +
            $"履歴ログ: {AppPaths.HistoryLogPath}\n" +
            $"原本バックアップ: {AppPaths.BackupDir}\n" +
            $"生成キャッシュ: {AppPaths.CacheDir}";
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

        WinFileTreeNode AddOpt(WinFileTreeNode parent, string text, string tag, bool isChecked = true)
        {
            var opt = new CorruptOption { OriginalText = text, TagName = tag };
            var n = parent.AddChild(text, opt, isChecked: isChecked, isExpanded: true);
            WatchCheck(n);
            return n;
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
        AddOpt(text, "全テキスト(制御コード保持)をシャッフル", "ShuffleDialogs");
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

        // 既定オフ（明示的に選んだときだけ有効）
        var battle = new WinFileTreeNode("【戦闘ロジック・物理崩壊】(既定オフ)", null, isChecked: false, isExpanded: true);
        AddOpt(battle, "通常エンカウント編成をシャッフル", "ShuffleBattleGroups", isChecked: false);
        AddOpt(battle, "敵ステータス・報酬をシャッフル", "ShuffleMonsterStats", isChecked: false);
        AddOpt(battle, "弾幕の速度・重力・回転を崩壊", "CorruptBulletPhysics", isChecked: false);
        AddOpt(battle, "ソウル物理 (重力・ジャンプ・連射) を崩壊", "CorruptHeartPhysics", isChecked: false);
        corrupt.Add(battle);

        var debug = new List<WinFileTreeNode>();
        var debugRoot = new WinFileTreeNode("【デバッグ機能強制有効化】", null, isChecked: false, isExpanded: true);
        debug.Add(debugRoot);

        var categories = new Dictionary<string, WinFileTreeNode>();
        foreach (var entry in DebugCatalog.Entries)
        {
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
            var opt = new CorruptOption { OriginalText = entry.Label, TagName = $"Debug:{entry.Id}" };
            WatchCheck(parent.AddChild(entry.Label, opt, isChecked: false, isExpanded: false));
        }

        return (corrupt, debug);
    }

    private void SaveSettingsQuiet()
    {
        if (!_settings.Save(out string? err) && err != null)
            LblStatus.Text = $"設定保存失敗: {err}";
    }

    private void OnSettingsTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (ReferenceEquals(sender, TxtInputWin)) _settings.LastInputWin = TxtInputWin.Text ?? "";
        else if (ReferenceEquals(sender, TxtRunnerPath)) _settings.RunnerPath = TxtRunnerPath.Text ?? "";
        else if (ReferenceEquals(sender, TxtProductionDir)) _settings.ProductionOutputBaseDir = TxtProductionDir.Text ?? "";
    }

    // ボタン表記どおりデータフォルダ（history.log / original/ / save-backups/）を開く
    private void OnOpenConfigFolderClicked(object? sender, RoutedEventArgs e)
        => OpenFolder(AppPaths.DataDir);

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var psi = new ProcessStartInfo { UseShellExecute = false };
            if (OperatingSystem.IsWindows()) psi.FileName = "explorer.exe";
            else if (OperatingSystem.IsMacOS()) psi.FileName = "open";
            else psi.FileName = "xdg-open";
            psi.ArgumentList.Add(path);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            LblStatus.Text = "フォルダを開けませんでした: " + ex.Message;
        }
    }

    private void OnSaveBackupClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            var (destDir, fileCount) = SaveBackup.Backup();
            LblSaveBackup.Text = $"バックアップしました（{fileCount}ファイル）: {destDir}";
        }
        catch (Exception ex)
        {
            LblSaveBackup.Text = "バックアップ失敗: " + ex.Message;
        }
    }

    private void OnOpenSaveBackupFolderClicked(object? sender, RoutedEventArgs e)
        => OpenFolder(SaveBackup.BackupRootDir);

    private void UpdateSummary()
    {
        if (_isGenerating || LblStatus == null) return;

        int corruptCount = 0;
        bool mixed = false, bgm = false, se = false;
        _corruptTree.CollectChecked(opt =>
        {
            if (opt.TagName != "ProtectFrisk") corruptCount++;
            if (opt.TagName == "ShuffleAudioMixed") mixed = true;
            if (opt.TagName == "ShuffleBGM") bgm = true;
            if (opt.TagName == "ShuffleSE") se = true;
        });

        int debugCount = 0;
        _debugTree.CollectChecked(_ => debugCount++);

        string summary = $"コラプト: {corruptCount}件 / デバッグ: {debugCount}件";
        if (mixed && (bgm || se))
            summary += "（音声混在が優先されBGM/SE個別はスキップ）";
        else if (!string.IsNullOrEmpty(_outputPath))
            summary += $" — 前回出力: {Path.GetFileName(_outputPath)}";

        LblStatus.Text = summary;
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
        if (e.Source is CheckBox) return;
        if (sender is Control { DataContext: WinFileTreeNode { HasChildren: true } node })
        {
            if (!_corruptTree.ToggleIfContains(node))
                _debugTree.ToggleIfContains(node);
        }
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

    private void OnResetItemPowerClicked(object? sender, RoutedEventArgs e)
    {
        var node = _corruptTree.SelectedNode;
        if (node?.Option == null) return;

        node.Option.Power = -1f;
        node.UpdateDisplay();
        UpdateItemPowerPanel();
    }

    private void OnRandomSeedClicked(object? sender, RoutedEventArgs e)
        => TxtSeed.Text = Random.Shared.Next(1, 99999999).ToString(CultureInfo.InvariantCulture);

    private void OnBox64OptionChanged(object? sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        if (ChkUseBox64 == null || TxtBox64Path == null) return;
        bool useBox64 = ChkUseBox64.IsChecked ?? false;
        _settings.UseBox64 = useBox64;
        _settings.Box64Path = TxtBox64Path.Text ?? "box64";
        TxtBox64Path.IsEnabled = useBox64;
    }

    private async void OnBrowseInputClicked(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync("対象の .win ファイルを選択", TxtInputWin.Text, winOnly: true);
        if (path != null)
        {
            TxtInputWin.Text = path;
            _settings.LastInputWin = path;
            SaveSettingsQuiet();
        }
    }

    private async void OnBrowseRunnerClicked(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync("ゲーム実行ファイルを選択", TxtRunnerPath.Text, winOnly: false);
        if (path != null)
        {
            TxtRunnerPath.Text = path;
            _settings.RunnerPath = path;
            SaveSettingsQuiet();
        }
    }

    private async void OnBrowseProdDirClicked(object? sender, RoutedEventArgs e)
    {
        IStorageFolder? start = null;
        if (!string.IsNullOrEmpty(TxtProductionDir.Text) && Directory.Exists(TxtProductionDir.Text))
            start = await StorageProvider.TryGetFolderFromPathAsync(TxtProductionDir.Text);

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "本番用コピーの保存先フォルダを選択",
            AllowMultiple = false,
            SuggestedStartLocation = start
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } local)
        {
            TxtProductionDir.Text = local;
            _settings.ProductionOutputBaseDir = local;
            SaveSettingsQuiet();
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
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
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
        SaveSettingsQuiet();

        if (!int.TryParse(TxtSeed.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seedValue))
        {
            await ShowMessageAsync("エラー", $"Seed が整数ではありません: {TxtSeed.Text}");
            return;
        }

        var finalTargetPowers = new Dictionary<string, float>(StringComparer.Ordinal);
        _corruptTree.CollectChecked(opt =>
        {
            finalTargetPowers[opt.TagName] = opt.TagName == "ProtectFrisk"
                ? 1.0f
                : (opt.Power < 0 ? _basePower : opt.Power);
        });

        var debugIds = new List<string>();
        _debugTree.CollectChecked(opt =>
        {
            if (opt.TagName.StartsWith("Debug:", StringComparison.Ordinal))
                debugIds.Add(opt.TagName["Debug:".Length..]);
        });

        if (finalTargetPowers.Count == 0 && debugIds.Count == 0)
        {
            await ShowMessageAsync("エラー", "有効な項目が選択されていません。");
            return;
        }

        string cacheOutput = Path.Combine(AppPaths.CacheDir, $"corrupt_seed{seedValue}.win");
        _isGenerating = true;
        BtnApply.IsEnabled = false;
        BtnTestRun.IsEnabled = false;
        BtnProductionRun.IsEnabled = false;
        LblStatus.Text = $"生成中 (Seed {seedValue}, コラプト {finalTargetPowers.Count}件 / デバッグ {debugIds.Count}件)...";

        try
        {
            var res = await Task.Run(() =>
                CorruptorEngine.Generate(inputPath, cacheOutput, seedValue, finalTargetPowers, debugIds, verifyAfterWrite: true));

            var allWarnings = new List<string>(res.Warnings);
            var record = new RunRecord("CorruptorApp", inputPath, cacheOutput, seedValue, _basePower, finalTargetPowers, debugIds, allWarnings);
            record.SaveHistoryAndSidecar(writeSidecar: true, allWarnings);

            _outputPath = cacheOutput;
            _lastGeneratedSeed = seedValue;
            BtnTestRun.IsEnabled = true;
            BtnProductionRun.IsEnabled = true;
            _isGenerating = false;
            UpdateSummary();

            string warnText = allWarnings.Count > 0 ? $"\n\n[警告 {allWarnings.Count}件]\n" + string.Join("\n", allWarnings) : "";
            string verifyText = res.VerifySummary != null ? $"\n[検証OK] {res.VerifySummary}" : "";
            string debugText = debugIds.Count > 0 ? $"\n[デバッグ] {res.DebugResult.PatchedEntries}項目 / {res.DebugResult.PatchedBlocks}ブロック" : "";
            string textText = res.TextResult != null ? $"\n[テキスト] {res.TextResult.ValuesModified}件" : "";
            string battleText = (res.BattleGroupsShuffled > 0 || res.MonsterStatsShuffled > 0 || res.BulletPhysicsModified > 0 || res.HeartPhysicsModified)
                ? $"\n[戦闘・物理] 編成{res.BattleGroupsShuffled}件 / ステータス{res.MonsterStatsShuffled}件 / 弾幕定数{res.BulletPhysicsModified}箇所" + (res.HeartPhysicsModified ? " / ソウル物理変更" : "")
                : "";

            await ShowMessageAsync("生成完了",
                $"[出力]\n{_outputPath}\n\n[原本バックアップ]\n{res.BackupPath}\n\n[履歴ログ]\n{AppPaths.HistoryLogPath}" +
                textText + battleText + debugText + verifyText + warnText);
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
            await ShowMessageAsync("エラー", "起動対象がありません。先に生成を実行してください。");
            return;
        }

        string baseDir = TxtProductionDir.Text ?? "";
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            await ShowMessageAsync("エラー", "「起動・出力設定」タブで本番用コピーの保存先を指定してください。");
            return;
        }

        try
        {
            string buildDirName = $"corrupt_{DateTime.Now:yyyyMMdd_HHmmss}_seed{_lastGeneratedSeed}";
            string buildDir = Path.Combine(baseDir, buildDirName);
            for (int i = 2; Directory.Exists(buildDir); i++)
                buildDir = Path.Combine(baseDir, $"{buildDirName}-{i}");
            Directory.CreateDirectory(buildDir);

            string destWin = Path.Combine(buildDir, "data.win");
            AtomicFile.Copy(_outputPath, destWin, overwrite: true);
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
            await ShowMessageAsync("エラー", "起動対象の .win ファイルがありません。");
            return;
        }

        string runnerPath = TxtRunnerPath.Text ?? "";
        if (string.IsNullOrWhiteSpace(runnerPath) || !File.Exists(runnerPath))
        {
            await ShowMessageAsync("エラー", $"「起動・出力設定」タブでゲーム実行ファイルを指定してください:\n{runnerPath}");
            return;
        }

        bool useBox64 = ChkUseBox64.IsChecked ?? false;
        string fileName = useBox64
            ? (string.IsNullOrWhiteSpace(TxtBox64Path.Text) ? "box64" : TxtBox64Path.Text!)
            : runnerPath;

        if (useBox64 && !ExistsInPath(fileName))
        {
            await ShowMessageAsync("エラー", $"box64 コマンドが見つかりません:\n{fileName}\nPATH を確認するかフルパスで指定してください。");
            return;
        }

        try
        {
            if (!useBox64 && OperatingSystem.IsLinux())
            {
                var mode = File.GetUnixFileMode(runnerPath);
                if ((mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0)
                {
                    await ShowMessageAsync("エラー", $"ゲーム実行ファイルに実行権限がありません:\n{runnerPath}\nchmod +x を実行してください。");
                    return;
                }
            }

            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                WorkingDirectory = Path.GetDirectoryName(runnerPath) ?? Environment.CurrentDirectory,
                UseShellExecute = false
            };
            if (useBox64) psi.ArgumentList.Add(runnerPath);
            psi.ArgumentList.Add("-game");
            psi.ArgumentList.Add(winFilePath);

            var proc = Process.Start(psi);
            if (proc == null)
                await ShowMessageAsync("エラー", "ゲームの起動に失敗しました（プロセスが作成されませんでした）。");
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("エラー", "ゲームの起動に失敗しました:\n" + ex.Message);
        }
    }

    private static bool ExistsInPath(string command)
    {
        if (Path.IsPathRooted(command) || command.Contains(Path.DirectorySeparatorChar) || command.Contains('/'))
            return File.Exists(command);

        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathEnv)) return false;
        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(Path.Combine(dir, command))) return true;
        }
        return false;
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        var okBtn = new Button { Content = "OK", MinWidth = 84, HorizontalAlignment = HorizontalAlignment.Right };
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
                    new TextBlock { Text = message, FontSize = 12, TextWrapping = TextWrapping.Wrap },
                    okBtn
                }
            }
        };
        okBtn.Click += (_, _) => dlg.Close();
        await dlg.ShowDialog(this);
    }
}
