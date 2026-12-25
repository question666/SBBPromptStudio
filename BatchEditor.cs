using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SBBPromptStudioApp;

public sealed partial class MainWindow
{
    private sealed class PartsListBox : ListBox
    {
        public void SelectRows(IEnumerable<PartRow> rows) => SetSelectedItems(rows);
    }

    private sealed record PartRow(int Id, string Label, string Type, string Group, string Material,
        double Height, string Paint, bool Paintable)
    {
        public override string ToString() => $"{Label}   ·   {(Paintable ? Paint : "不可涂色")}";
    }

    private readonly List<PartRow> _rows = new();
    private readonly Dictionary<int, Point> _projected = new();
    private readonly List<List<int[]>> _undoPaint = new(), _redoPaint = new();
    private CompactData? _listed;
    private bool _updatingParts, _painting;
    private ComboBox _partGroup = null!, _partMaterial = null!, _partHeight = null!, _partPaint = null!;
    private TextBox _batchHex = null!;
    private TextBlock _selectionSummary = null!;
    private Button _undoButton = null!, _redoButton = null!;
    internal HashSet<int> SelectedParts() => _lstParts?.SelectedItems.Cast<PartRow>().Select(r => r.Id).ToHashSet() ?? new();

    private static Button MenuButton(string label, Brush background, double width, double height)
    {
        var menu = new ContextMenu();
        var button = MakeSizedButton(label, background, () => menu.IsOpen = true, width, height);
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        button.ContextMenu = menu;
        return button;
    }

    private void BuildBatchPanel(StackPanel panel)
    {
        _selectionSummary = MakeLabel("", true, TextMain);
        panel.Children.Add(_selectionSummary);
        var filters = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = 5 };
        ComboBox Filter(string name)
        {
            var box = MakeComboBox((name, ""));
            box.Margin = new Thickness(0, 2, 4, 2);
            box.SelectionChanged += (_, _) => { if (!_updatingParts) FilterParts(SelectedParts()); };
            filters.Children.Add(box);
            return box;
        }
        _partGroup = Filter("全部类型");
        _partMaterial = Filter("全部材质");
        _partHeight = Filter("全部高度");
        _partPaint = Filter("全部涂色");
        filters.Children.Add(MakeButton("重置筛选", CardBg, ResetPartFilters, 12, 28));
        panel.Children.Add(filters);
        _lstParts = MakeDarkListBox(true, 105);
        _lstParts.SelectionChanged += (_, _) => { if (!_updatingParts) UpdatePreviewOnly(); };
        var select = new WrapPanel();
        void ActionButton(string label, Action action, double width = 58) =>
            select.Children.Add(MakeSizedButton(label, CardBg, action, width, 26));
        ActionButton("全选", _lstParts.SelectAll);
        ActionButton("反选", () => {
            var ids = SelectedParts();
            SelectParts(_lstParts.Items.Cast<PartRow>().Where(r => !ids.Contains(r.Id)).Select(r => r.Id).ToHashSet());
        });
        ActionButton("取消", _lstParts.UnselectAll);
        ActionButton("同类", () => ExpandSelection(r => r.Type));
        ActionButton("同高", () => ExpandSelection(r => r.Height));
        ActionButton("同色", () => ExpandSelection(r => r.Paint));
        var single = MenuButton("单件操作 ▾", CardBg, 88, 26);
        void Menu(string label, Action action)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => action();
            single.ContextMenu.Items.Add(item);
        }
        Menu("旋转 90°", RotateSelectedPart);
        Menu("移除构件", RemoveSelectedPart);
        Menu("设为锚点", SetSelectedPartAsAnchor);

        select.Children.Add(single);
        panel.Children.Add(select);
        var paint = new WrapPanel();
        var swatch = MenuButton("▾", AccentBlue, 40, 28);
        swatch.ToolTip = "选取批量涂色颜色，与整栋配色独立";
        _batchHex = MakeTextBox("#E33B35", 28);
        _batchHex.Width = 86;
        _batchHex.Margin = new Thickness(0,3,6,3);
        void UpdateColor()
        {
            try { swatch.Background = new SolidColorBrush(PaintHelper.Color24ToColor(ReadBatchColor())); }
            catch (FormatException) { swatch.Background = CardBg; }
        }
        _batchHex.TextChanged += (_, _) => UpdateColor();
        UpdateColor();
        foreach (var (name, hex) in PaintHelper.PaletteSwatches)
        {
            var item = new MenuItem { Header = name, Icon = new Border { Width = 16, Height = 16,
                Background = new SolidColorBrush(PaintHelper.Color24ToColor(PaintHelper.ParseHexColor(hex))) } };
            item.Click += (_, _) => _batchHex.Text = "#" + hex.TrimStart('#');
            swatch.ContextMenu.Items.Add(item);
        }

        paint.Children.Add(swatch);
        paint.Children.Add(_batchHex);
        paint.Children.Add(MakeSizedButton("涂色", AccentGreen, () => ChangePaint(false), 64, 28));
        paint.Children.Add(MakeSizedButton("清除涂色", CardBg, () => ChangePaint(true), 82, 28));
        _undoButton = MakeSizedButton("撤销", CardBg, () => RestorePaint(false), 60, 28);
        _redoButton = MakeSizedButton("重做", CardBg, () => RestorePaint(true), 60, 28);
        paint.Children.Add(_undoButton);
        paint.Children.Add(_redoButton);
        panel.Children.Add(paint);
        panel.Children.Add(_lstParts);
        panel.Children.Add(MakeLabel("Ctrl 多选 · Shift 连选 · Ctrl+A 全选筛选结果 · 拖动预览框选，单击旋转"));
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.FocusedElement is TextBox || Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key is Key.Z or Key.Y)
            {
                RestorePaint(e.Key == Key.Y);
                e.Handled = true;
            }
        };
    }

    private int ReadBatchColor()
    {
        string hex = _batchHex.Text.Trim().TrimStart('#');
        if (hex.Length is not (3 or 6)) throw new FormatException("请填写三位或六位十六进制颜色，例如 #E33B35。");
        return PaintHelper.ParseHexColor(hex);
    }

    private void UpdateSelectionSummary(HashSet<int> selected)
    {
        if (_selectionSummary == null || _currentCompact == null) return;
        int count = selected.Count(id => PaintHelper.IsPaintableIndex(_currentCompact, id));
        _selectionSummary.Text = $"构件  {_lstParts.Items.Count} / {_rows.Count}     已选 {selected.Count}     可涂 {count}     不可涂 {selected.Count - count}";
        _undoButton.IsEnabled = _undoPaint.Count > 0;
        _redoButton.IsEnabled = _redoPaint.Count > 0;
    }

    private void ExpandSelection<T>(Func<PartRow,T> key)
    {
        var values = _lstParts.SelectedItems.Cast<PartRow>().Select(key).ToHashSet();
        if (values.Count == 0) { SetStatus("请先选中一个或多个构件。", true); return; }
        SelectParts(_lstParts.Items.Cast<PartRow>().Where(r => values.Contains(key(r))).Select(r => r.Id).ToHashSet());
    }

    private void SelectParts(HashSet<int> ids)
    {
        ((PartsListBox)_lstParts).SelectRows(_lstParts.Items.Cast<PartRow>().Where(r => ids.Contains(r.Id)).ToArray());
    }

    private void ResetPartFilters()
    {
        _updatingParts = true;
        _partGroup.SelectedIndex = _partMaterial.SelectedIndex = _partHeight.SelectedIndex = _partPaint.SelectedIndex = 0;
        FilterParts(SelectedParts());
    }

    private void FilterParts(HashSet<int> keep, bool render = true)
    {
        _updatingParts = true;
        try
        {
            bool Match(ComboBox box, string value) => box.SelectedIndex <= 0 || (string)box.SelectedItem == value;
            bool PaintMatches(PartRow row) => (_partPaint.SelectedItem as string) switch
            {
                "可涂色" => row.Paintable,
                "不可涂色" => !row.Paintable,
                "已涂色" => row.Paint != "未涂色",
                _ => Match(_partPaint, row.Paint)
            };
            _lstParts.ItemsSource = _rows.Where(r => Match(_partGroup, r.Group) &&
                Match(_partMaterial, r.Material) && Match(_partHeight, $"Z {r.Height:g} cm") && PaintMatches(r)).ToList();
            SelectParts(keep);
        }
        finally { _updatingParts = false; }
        if (render) UpdatePreviewOnly();
    }
    public void RefreshPartsList()
    {
        if (_currentCompact == null || _lstParts == null) return;
        var c = _currentCompact;
        bool changed = _listed != c || _rows.Count != c.Buildings.Count;
        var keep = changed ? new HashSet<int> { c.Anchor } : SelectedParts();
        if (changed || !_painting && _undoPaint.Count + _redoPaint.Count > 0 &&
            !_rows.Select(r => r.Paint).SequenceEqual(Colors(c)))
        {
            _undoPaint.Clear();
            _redoPaint.Clear();
        }
        _listed = c;
        _rows.Clear();
        int id = 0;
        foreach (var color in Colors(c))
        {
            var b = c.Buildings[id++];
            var type = c.Types[(int)b[0] - 1];
            Catalog.Data.Items.TryGetValue(type, out var item);
            string group = item == null ? "其他" : PaintHelper.GroupOf(item) switch {
                "wall" => "墙体", "roof" => "屋顶 / 楼板", "foundation" => "地基", "stairs" => "楼梯",
                "fence" => "围栏", _ => string.IsNullOrEmpty(item.CatZh) ? "其他" : item.CatZh };
            string material = item?.Material switch {
                "stone" => "石材", "wood" => "木材", "metal" => "金属", "glass" => "玻璃",
                "ancient" => "古石", "sf" => "科幻", "japanese" => "和风", null or "" => "其他", var name => name };
            _rows.Add(new PartRow(id, BlueprintEditor.ShortLabel(c,id), type, group, material, b[3], color, item?.Paintable == true));
        }
        _updatingParts = true;
        void Options(ComboBox box, IEnumerable<string> values)
        {
            string? old = changed ? null : box.SelectedItem as string;
            var first = box.Items[0];
            box.Items.Clear();
            box.Items.Add(first);
            foreach (var value in values.Distinct()) box.Items.Add(value);
            box.SelectedIndex = old != null && box.Items.Contains(old) ? box.Items.IndexOf(old) : 0;
        }
        Options(_partGroup, _rows.Select(r => r.Group));
        Options(_partMaterial, _rows.Select(r => r.Material));
        Options(_partHeight, _rows.Select(r => r.Height).Distinct().Order().Select(z => $"Z {z:g} cm"));
        Options(_partPaint, new[] { "可涂色", "不可涂色", "已涂色", "未涂色" }.Concat(_rows.Select(r => r.Paint)));
        FilterParts(keep, false);
    }

    private static IEnumerable<string> Colors(CompactData c)
    {
        var colors = c.Paints.ToDictionary(p => p[0], p => PaintHelper.ToHex(p[1]));
        return Enumerable.Range(1, c.Buildings.Count).Select(id => colors.GetValueOrDefault(id, "未涂色"));
    }

    internal void ChangePaint(bool clear)
    {
        if (_currentCompact == null) return;
        var selected = SelectedParts();
        if (selected.Count == 0) { SetStatus("请先选中构件。", true); return; }
        int color;
        try { color = clear ? 0 : ReadBatchColor(); }
        catch (FormatException ex) { SetStatus(ex.Message, true); return; }
        var colors = _currentCompact.Paints.ToDictionary(p => p[0], p => p[1]);
        int changed = 0, skipped = 0;
        foreach (int id in selected)
        {
            if (!PaintHelper.IsPaintableIndex(_currentCompact, id)) { skipped++; continue; }
            if (clear)
            {
                if (colors.Remove(id)) changed++;
            }
            else if (!colors.TryGetValue(id, out int old) || old != color)
            {
                colors[id] = color;
                changed++;
            }
        }
        if (changed > 0)
        {
            _undoPaint.Add(_currentCompact.Paints);
            if (_undoPaint.Count > 40) _undoPaint.RemoveAt(0);
            _redoPaint.Clear();
            CommitPaint(colors.OrderBy(p => p.Key).Select(p => new[] { p.Key, p.Value }).ToList());
        }
        string label = clear ? "清除涂色" : $"涂成 {PaintHelper.ToHex(color)}";
        SetStatus($"已{label} {changed} 件，跳过不可涂色 {skipped} 件。", false);
    }

    internal void RestorePaint(bool redo)
    {
        var source = redo ? _redoPaint : _undoPaint;
        if (_currentCompact == null || source.Count == 0) return;
        (redo ? _undoPaint : _redoPaint).Add(_currentCompact.Paints);
        var snapshot = source[^1];
        source.RemoveAt(source.Count - 1);
        CommitPaint(snapshot);
        SetStatus(redo ? "已重做涂色。" : "已撤销涂色。", false);
    }

    private void CommitPaint(List<int[]> paints)
    {
        _painting = true;
        try
        {
            _currentCompact!.Paints = paints;
            _manualEdited = true;
            RefreshFromCurrentCompact();
        }
        finally { _painting = false; }
    }

    private void AttachBoxSelection(Border holder)
    {
        var grid = new Grid();
        grid.Children.Add(_previewImage);
        var overlay = new Canvas { IsHitTestVisible = false };
        grid.Children.Add(overlay);
        holder.Child = grid;
        var box = new Border { Background = new SolidColorBrush(Color.FromArgb(58,48,177,255)),
            BorderBrush = Brushes.DeepSkyBlue, BorderThickness = new Thickness(1), Visibility = Visibility.Hidden };
        overlay.Children.Add(box);
        Point start = default;
        holder.MouseLeftButtonDown += (_,e) =>
        {
            start = e.GetPosition(grid);
            holder.CaptureMouse();
        };
        holder.LostMouseCapture += (_,_) => box.Visibility = Visibility.Hidden;
        holder.MouseMove += (_,e) =>
        {
            if (!holder.IsMouseCaptured) return;
            var rect = new Rect(start, e.GetPosition(grid));
            Canvas.SetLeft(box, rect.Left);
            Canvas.SetTop(box, rect.Top);
            box.Width = rect.Width;
            box.Height = rect.Height;
            box.Visibility = Visibility.Visible;
        };
        holder.MouseLeftButtonUp += (_, e) =>
        {
            if (!holder.IsMouseCaptured) return;
            holder.ReleaseMouseCapture();
            var rect = new Rect(start, e.GetPosition(grid));
            if (rect.Width < 4 && rect.Height < 4)
            {
                _rotation = (_rotation + 1) % 4;
                UpdatePreviewOnly();
                return;
            }
            SelectPreviewArea(rect, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            SetStatus("按构件中心框选，包含被遮挡的构件。可先筛选高度再框选。", false);
        };
    }

    internal void SelectPreviewArea(Rect rect, bool extend)
    {
        if (_previewImage.Source is not DrawingImage image || _previewImage.Parent is not Grid grid) return;
        double scale = Math.Min(_previewImage.ActualWidth / _previewImage.Source.Width,
            _previewImage.ActualHeight / _previewImage.Source.Height);
        var origin = _previewImage.TranslatePoint(new Point(), grid);
        var ids = extend ? SelectedParts() : new HashSet<int>();
        var bounds = image.Drawing.Bounds;
        foreach (var (id, point) in _projected)
            if (rect.Contains(new Point(origin.X + (point.X - bounds.X) * scale, origin.Y + (point.Y - bounds.Y) * scale))) ids.Add(id);
        SelectParts(ids);
    }
}

