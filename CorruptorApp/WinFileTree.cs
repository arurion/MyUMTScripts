using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

// WinFile風フラットツリー: フラットな行リスト＋深さ／末尾フラグ＋1px実線ブランチ＋固定行高＋キーボード操作。
// CorruptorAppとDebugToggleAppで共有する。
namespace UndertaleCorruptor
{
    public sealed class CorruptOption
    {
        public string OriginalText { get; set; } = "";
        public string TagName { get; set; } = "";
        public float Power { get; set; } = -1f;
    }

    [Flags]
    public enum WinFileNodeFlags
    {
        None = 0,
        LastInLevel = 1 << 0,
        HasChildren = 1 << 1,
        Expanded = 1 << 2,
    }

    public sealed class WinFileTreeNode : INotifyPropertyChanged
    {
        private bool _isChecked;
        private WinFileNodeFlags _flags;
        private string _displayTitle;

        public CorruptOption? Option { get; }
        public WinFileTreeNode? Parent { get; private set; }
        public int Level { get; private set; }
        public List<WinFileTreeNode> Children { get; } = new();

        public string DisplayTitle
        {
            get => _displayTitle;
            private set
            {
                if (_displayTitle == value) return;
                _displayTitle = value;
                OnPropertyChanged();
            }
        }

        public bool IsCategory => Option == null;
        public bool HasChildren => (_flags & WinFileNodeFlags.HasChildren) != 0;
        public bool IsLastInLevel => (_flags & WinFileNodeFlags.LastInLevel) != 0;
        public FontWeight TextWeight => IsCategory ? FontWeight.Bold : FontWeight.Normal;

        public bool IsExpanded
        {
            get => (_flags & WinFileNodeFlags.Expanded) != 0;
            set
            {
                if (IsExpanded == value) return;
                _flags = value
                    ? (_flags | WinFileNodeFlags.Expanded)
                    : (_flags & ~WinFileNodeFlags.Expanded);
                OnPropertyChanged();
            }
        }

        // 自分自身のチェック状態（子へは伝播しない素の値）
        public bool IsChecked
        {
            get => _isChecked;
            set => SetCheckedRecursive(value);
        }

        // CheckBox表示用三状態: 子が混在していればnull（不定表示）。
        // IsThreeState=FalseのCheckBoxにバインドすると、不定表示からのクリックはtrueになる。
        public bool? IsCheckedNullable
        {
            get
            {
                if (Children.Count == 0) return _isChecked;
                bool? result = null;
                foreach (var child in Children)
                {
                    bool? childState = child.IsCheckedNullable;
                    if (result == null && childState != null) result = childState;
                    else if (result != childState) return null;
                }
                return result ?? _isChecked;
            }
            set => SetCheckedRecursive(value ?? true);
        }

        public WinFileTreeNode(string title, CorruptOption? option = null, bool isChecked = true, bool isExpanded = true)
        {
            _displayTitle = title;
            Option = option;
            _isChecked = isChecked;
            if (isExpanded) _flags |= WinFileNodeFlags.Expanded;
            UpdateDisplay();
        }

        public WinFileTreeNode AddChild(string title, CorruptOption? option = null, bool isChecked = true, bool isExpanded = true)
        {
            var child = new WinFileTreeNode(title, option, isChecked, isExpanded);
            Children.Add(child);
            _flags |= WinFileNodeFlags.HasChildren;
            return child;
        }

        public void SetCheckedRecursive(bool value)
        {
            SetCheckedRecursiveCore(value);
            NotifyAncestorsCheckChanged();
        }

        private void SetCheckedRecursiveCore(bool value)
        {
            if (_isChecked != value)
            {
                _isChecked = value;
                OnPropertyChanged(nameof(IsChecked));
                OnPropertyChanged(nameof(IsCheckedNullable));
            }
            foreach (var child in Children)
                child.SetCheckedRecursiveCore(value);
            if (Children.Count > 0)
                OnPropertyChanged(nameof(IsCheckedNullable));
        }

        private void NotifyAncestorsCheckChanged()
        {
            for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
                ancestor.OnPropertyChanged(nameof(IsCheckedNullable));
        }

        public void UpdateDisplay()
        {
            if (Option != null && Option.TagName != "ProtectFrisk" && !Option.TagName.StartsWith("Debug:", StringComparison.Ordinal))
            {
                DisplayTitle = Option.Power < 0
                    ? Option.OriginalText + " [Default]"
                    : $"{Option.OriginalText} [Power: {Option.Power:F2}]";
            }
        }

        public static void UpdateMetadata(IList<WinFileTreeNode> roots)
        {
            for (int i = 0; i < roots.Count; i++)
                UpdateRecursive(roots[i], null, 0, isLast: i == roots.Count - 1);
        }

        private static void UpdateRecursive(WinFileTreeNode node, WinFileTreeNode? parent, int level, bool isLast)
        {
            node.Parent = parent;
            node.Level = level;

            var f = node._flags & WinFileNodeFlags.Expanded;
            if (node.Children.Count > 0) f |= WinFileNodeFlags.HasChildren;
            if (isLast) f |= WinFileNodeFlags.LastInLevel;
            node._flags = f;

            for (int i = 0; i < node.Children.Count; i++)
                UpdateRecursive(node.Children[i], node, level + 1, isLast: i == node.Children.Count - 1);
        }

        public void CollectChecked(Action<CorruptOption> visitor)
        {
            if (_isChecked && Option != null)
                visitor(Option);

            foreach (var child in Children)
                child.CollectChecked(visitor);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>
    /// 1行分の枝線（1px実線・末尾で止まる）とフォルダ／ページアイコン、[+]/[-]バッジを描画する軽量コントロール。
    /// </summary>
    public sealed class TreeBranchControl : Control
    {
        public const double IndentStep = 18.0;
        public const double RowHeight = 20.0;
        private const double IconWidth = 14.0;

        private static readonly Pen BranchPen = new(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)), 1.0);
        private static readonly Pen OutlinePen = new(new SolidColorBrush(Color.FromRgb(0x40, 0x40, 0x40)), 1.0);
        private static readonly Pen BadgeInkPen = new(Brushes.Black, 1.0);
        private static readonly IBrush FolderClosedFill = new SolidColorBrush(Color.FromRgb(0xF0, 0xC8, 0x50));
        private static readonly IBrush FolderOpenFill = new SolidColorBrush(Color.FromRgb(0xFF, 0xE2, 0x80));
        private static readonly IBrush PageFill = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));

        public static readonly StyledProperty<WinFileTreeNode?> NodeProperty =
            AvaloniaProperty.Register<TreeBranchControl, WinFileTreeNode?>(nameof(Node));

        public static readonly StyledProperty<bool> NodeExpandedProperty =
            AvaloniaProperty.Register<TreeBranchControl, bool>(nameof(NodeExpanded));

        public WinFileTreeNode? Node
        {
            get => GetValue(NodeProperty);
            set => SetValue(NodeProperty, value);
        }

        public bool NodeExpanded
        {
            get => GetValue(NodeExpandedProperty);
            set => SetValue(NodeExpandedProperty, value);
        }

        public event EventHandler? ToggleRequested;

        static TreeBranchControl()
        {
            AffectsMeasure<TreeBranchControl>(NodeProperty);
            AffectsRender<TreeBranchControl>(NodeProperty, NodeExpandedProperty);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            int level = Node?.Level ?? 0;
            double width = 4 + level * IndentStep + IconWidth + 4;
            return new Size(width, RowHeight);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);

            if (Node is { HasChildren: true } node && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                double x = e.GetPosition(this).X;
                double iconStart = 4 + node.Level * IndentStep - 2;
                if (x >= iconStart && x <= Bounds.Width)
                {
                    ToggleRequested?.Invoke(this, EventArgs.Empty);
                    e.Handled = true;
                }
            }
        }

        public override void Render(DrawingContext ctx)
        {
            var node = Node;
            if (node is null) return;

            double h = Bounds.Height;
            double midY = Math.Floor(h * 0.5) + 0.5;
            double iconX = 4 + node.Level * IndentStep;

            // 枝線（1px実線・末尾の縦線も正確に止める）
            if (node.Parent is not null)
            {
                double bx = Math.Floor(iconX - IndentStep * 0.5) + 0.5;
                ctx.DrawLine(BranchPen, new Point(bx, midY), new Point(iconX, midY));
                ctx.DrawLine(BranchPen, new Point(bx, 0), new Point(bx, midY));
                if (!node.IsLastInLevel)
                    ctx.DrawLine(BranchPen, new Point(bx, midY), new Point(bx, h));

                var ancestor = node.Parent;
                int ancLevel = node.Level - 1;
                while (ancestor is not null)
                {
                    if (ancestor.Parent is not null && !ancestor.IsLastInLevel)
                    {
                        double ax = Math.Floor(4 + ancLevel * IndentStep - IndentStep * 0.5) + 0.5;
                        ctx.DrawLine(BranchPen, new Point(ax, 0), new Point(ax, h));
                    }
                    ancestor = ancestor.Parent;
                    ancLevel--;
                }
            }

            double iconY = Math.Floor((h - 12) * 0.5) + 0.5;

            if (!node.HasChildren)
            {
                // 葉ノードはページアイコン
                ctx.DrawRectangle(PageFill, OutlinePen, new Rect(iconX + 2, iconY, 10, 12));
                ctx.DrawLine(BranchPen, new Point(iconX + 4.5, iconY + 3.5), new Point(iconX + 9.5, iconY + 3.5));
                ctx.DrawLine(BranchPen, new Point(iconX + 4.5, iconY + 6.5), new Point(iconX + 9.5, iconY + 6.5));
                ctx.DrawLine(BranchPen, new Point(iconX + 4.5, iconY + 9.5), new Point(iconX + 8.5, iconY + 9.5));
                return;
            }

            // フォルダアイコン＋[+]/[-]バッジ
            bool isOpen = NodeExpanded;
            ctx.DrawRectangle(FolderClosedFill, OutlinePen, new Rect(iconX, iconY, 6, 3));
            ctx.DrawRectangle(isOpen ? FolderOpenFill : FolderClosedFill, OutlinePen, new Rect(iconX, iconY + 2, IconWidth, 9));
            if (isOpen)
                ctx.DrawRectangle(FolderOpenFill, OutlinePen, new Rect(iconX + 1, iconY + 5, IconWidth - 1, 6));

            double badgeX = Math.Floor(iconX + 3) + 0.5;
            double badgeY = Math.Floor(iconY + 3) + 0.5;
            ctx.DrawRectangle(Brushes.White, OutlinePen, new Rect(badgeX, badgeY, 7, 7));
            ctx.DrawLine(BadgeInkPen, new Point(badgeX + 1.5, badgeY + 3.5), new Point(badgeX + 5.5, badgeY + 3.5));
            if (!isOpen)
                ctx.DrawLine(BadgeInkPen, new Point(badgeX + 3.5, badgeY + 1.5), new Point(badgeX + 3.5, badgeY + 5.5));
        }
    }

    /// <summary>
    /// フラットなListBox上で展開・折りたたみ・キーボード操作を管理するコントローラ。
    /// </summary>
    public sealed class WinFileTreeController
    {
        private readonly List<WinFileTreeNode> _roots = new();
        private readonly ListBox _listBox;

        public ObservableCollection<WinFileTreeNode> VisibleRows { get; } = new();
        public WinFileTreeNode? SelectedNode => _listBox.SelectedItem as WinFileTreeNode;

        public WinFileTreeController(ListBox listBox)
        {
            _listBox = listBox;
            _listBox.ItemsSource = VisibleRows;
            _listBox.KeyDown += OnKeyDown;
        }

        public void Load(IList<WinFileTreeNode> roots)
        {
            _roots.Clear();
            _roots.AddRange(roots);
            WinFileTreeNode.UpdateMetadata(_roots);
            RebuildVisible();
            if (VisibleRows.Count > 0)
                _listBox.SelectedIndex = 0;
        }

        public bool ToggleIfContains(WinFileTreeNode node)
        {
            int index = VisibleRows.IndexOf(node);
            if (index < 0) return false;

            if (!node.HasChildren) return true;
            if (node.IsExpanded) CollapseAt(node, index);
            else ExpandAt(node, index);

            _listBox.SelectedIndex = index;
            _listBox.Focus();
            return true;
        }

        public void CollectChecked(Action<CorruptOption> visitor)
        {
            foreach (var root in _roots)
                root.CollectChecked(visitor);
        }

        private void ExpandAt(WinFileTreeNode node, int index)
        {
            if (node.IsExpanded || !node.HasChildren) return;
            node.IsExpanded = true;

            var list = new List<WinFileTreeNode>();
            CollectExpandedDescendants(node, list);
            for (int i = 0; i < list.Count; i++)
                VisibleRows.Insert(index + 1 + i, list[i]);
        }

        private void CollapseAt(WinFileTreeNode node, int index)
        {
            if (!node.IsExpanded) return;
            node.IsExpanded = false;

            int removeIndex = index + 1;
            while (removeIndex < VisibleRows.Count && VisibleRows[removeIndex].Level > node.Level)
                VisibleRows.RemoveAt(removeIndex);
        }

        private void RebuildVisible()
        {
            VisibleRows.Clear();
            foreach (var root in _roots)
            {
                VisibleRows.Add(root);
                if (root.IsExpanded && root.HasChildren)
                {
                    var list = new List<WinFileTreeNode>();
                    CollectExpandedDescendants(root, list);
                    foreach (var item in list) VisibleRows.Add(item);
                }
            }
        }

        private static void CollectExpandedDescendants(WinFileTreeNode node, List<WinFileTreeNode> buffer)
        {
            foreach (var child in node.Children)
            {
                buffer.Add(child);
                if (child.IsExpanded && child.HasChildren)
                    CollectExpandedDescendants(child, buffer);
            }
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            // CheckBoxにフォーカスがあるときのSpaceはCheckBox自身が処理する（二重トグル防止）
            if (e.Source is CheckBox) return;

            int i = _listBox.SelectedIndex;
            if (i < 0 || i >= VisibleRows.Count) return;

            var node = VisibleRows[i];
            bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);

            switch (e.Key)
            {
                case Key.Left:
                    if (node.IsExpanded && node.HasChildren && !ctrl)
                        CollapseAt(node, i);
                    else if (node.Parent is not null)
                        SelectAndScroll(VisibleRows.IndexOf(node.Parent));
                    e.Handled = true;
                    break;

                case Key.Right:
                    if (!node.IsExpanded && node.HasChildren && !ctrl)
                        ExpandAt(node, i);
                    else if (i + 1 < VisibleRows.Count && ReferenceEquals(VisibleRows[i + 1].Parent, node))
                        SelectAndScroll(i + 1);
                    e.Handled = true;
                    break;

                case Key.Up when ctrl:
                    for (int k = i - 1; k >= 0; k--)
                    {
                        if (ReferenceEquals(VisibleRows[k].Parent, node.Parent))
                        {
                            SelectAndScroll(k);
                            break;
                        }
                    }
                    e.Handled = true;
                    break;

                case Key.Down when ctrl:
                    for (int k = i + 1; k < VisibleRows.Count; k++)
                    {
                        if (ReferenceEquals(VisibleRows[k].Parent, node.Parent))
                        {
                            SelectAndScroll(k);
                            break;
                        }
                    }
                    e.Handled = true;
                    break;

                case Key.Back:
                    if (node.Parent is not null)
                        SelectAndScroll(VisibleRows.IndexOf(node.Parent));
                    e.Handled = true;
                    break;

                case Key.Space:
                    node.SetCheckedRecursive(!node.IsChecked);
                    e.Handled = true;
                    break;
            }
        }

        private void SelectAndScroll(int index)
        {
            if (index < 0 || index >= VisibleRows.Count) return;
            _listBox.SelectedIndex = index;
            _listBox.ScrollIntoView(VisibleRows[index]);
        }
    }
}
