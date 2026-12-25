using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace UndertaleCorruptor
{
    public partial class MainWindow : Window
    {
        private readonly WinFileTreeController _debugTree;
        private bool _isGenerating;

        public MainWindow(string[] args)
        {
            InitializeComponent();

            if (args.Length >= 1)
                TxtInputWin.Text = args[0];

            _debugTree = new WinFileTreeController(DebugTreeList);
            _debugTree.Load(BuildDebugTree());
            UpdateSummary();
        }

        private List<WinFileTreeNode> BuildDebugTree()
        {
            var roots = new List<WinFileTreeNode>();
            var root = new WinFileTreeNode("【デバッグ機能強制有効化】", null, isChecked: false, isExpanded: true);
            roots.Add(root);

            var categories = new Dictionary<string, WinFileTreeNode>();
            for (int i = 0; i < DebugCatalog.Entries.Length; i++)
            {
                var entry = DebugCatalog.Entries[i];
                var parent = root;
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
                var leaf = parent.AddChild(entry.Label, opt, isChecked: false, isExpanded: false);
                leaf.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(WinFileTreeNode.IsChecked))
                        UpdateSummary();
                };
            }

            return roots;
        }

        private void UpdateSummary()
        {
            if (_isGenerating || LblStatus == null) return;
            int count = 0;
            _debugTree.CollectChecked(_ => count++);
            LblStatus.Text = $"選択中: {count}件";
        }

        private void OnBranchToggleRequested(object? sender, EventArgs e)
        {
            if (sender is TreeBranchControl { Node: { } node })
                _debugTree.ToggleIfContains(node);
        }

        private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (e.Source is CheckBox) return;
            if (sender is Control { DataContext: WinFileTreeNode { HasChildren: true } node })
                _debugTree.ToggleIfContains(node);
        }

        private async void OnBrowseInputClicked(object? sender, RoutedEventArgs e)
        {
            IStorageFolder? start = null;
            string? current = TxtInputWin.Text;
            if (!string.IsNullOrEmpty(current) && File.Exists(current))
            {
                string? dir = Path.GetDirectoryName(Path.GetFullPath(current));
                if (!string.IsNullOrEmpty(dir))
                    start = await StorageProvider.TryGetFolderFromPathAsync(dir);
            }

            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "対象の .win ファイルを選択",
                AllowMultiple = false,
                SuggestedStartLocation = start,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("GameMaker Data File (*.win)") { Patterns = new[] { "*.win" } },
                    FilePickerFileTypes.All
                }
            });

            if (files.Count > 0)
                TxtInputWin.Text = files[0].Path.LocalPath;
        }

        private async void OnApplyClicked(object? sender, RoutedEventArgs e)
        {
            if (_isGenerating) return;

            string inputPath = TxtInputWin.Text ?? "";
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
            {
                await ShowMessageAsync("エラー", $"入力ファイルが見つかりません:\n{inputPath}");
                return;
            }

            var targets = new List<string>();
            int selectedCount = 0;
            _debugTree.CollectChecked(opt =>
            {
                if (opt.TagName.StartsWith("Debug:", StringComparison.Ordinal))
                {
                    selectedCount++;
                    int index = int.Parse(opt.TagName.AsSpan("Debug:".Length), CultureInfo.InvariantCulture);
                    targets.AddRange(DebugCatalog.Entries[index].Targets);
                }
            });

            if (targets.Count == 0)
            {
                await ShowMessageAsync("エラー", "有効化する機能が選択されていません。");
                return;
            }

            string? inputDir = Path.GetDirectoryName(Path.GetFullPath(inputPath));
            string suggestedName = Path.GetFileNameWithoutExtension(inputPath) + "_debug.win";
            IStorageFolder? startFolder = !string.IsNullOrEmpty(inputDir)
                ? await StorageProvider.TryGetFolderFromPathAsync(inputDir)
                : null;

            var saveFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "書き換え後の .win ファイルの保存先を選択",
                SuggestedStartLocation = startFolder,
                SuggestedFileName = suggestedName,
                DefaultExtension = "win",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("GameMaker Data File (*.win)") { Patterns = new[] { "*.win" } },
                    FilePickerFileTypes.All
                }
            });

            if (saveFile == null) return;
            string outputPath = saveFile.Path.LocalPath;

            if (string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
            {
                await ShowMessageAsync("エラー", "入力ファイルと出力先が同じです。原本を上書きしないため中止します。");
                return;
            }

            _isGenerating = true;
            BtnApply.IsEnabled = false;
            LblStatus.Text = $"適用中 ({selectedCount}件)...";

            try
            {
                var (backupPath, queued) = await Task.Run(() => DebugEngine.Apply(inputPath, outputPath, targets));
                _isGenerating = false;
                LblStatus.Text = $"完了: {queued}箇所を書き換え — {Path.GetFileName(outputPath)}";
                await ShowMessageAsync("完了",
                    $"書き換え対象コード: {queued}件\n\n[出力]\n{outputPath}\n\n[原本バックアップ]\n{backupPath}");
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
                        new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                        okBtn
                    }
                }
            };

            okBtn.Click += (_, _) => dlg.Close();
            await dlg.ShowDialog(this);
        }
    }
}
