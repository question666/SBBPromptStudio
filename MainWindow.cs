using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace SBBPromptStudioApp;

public sealed partial class MainWindow : Window
{
    private static readonly Brush BgDark = new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C));
    private static readonly Brush PanelBg = new SolidColorBrush(Color.FromRgb(0x18, 0x21, 0x2D));
    private static readonly Brush CardBg = new SolidColorBrush(Color.FromRgb(0x20, 0x2B, 0x39));
    private static readonly Brush TextMain = new SolidColorBrush(Color.FromRgb(0xEA, 0xF1, 0xF8));
    private static readonly Brush TextSub = new SolidColorBrush(Color.FromRgb(0x9F, 0xB2, 0xC8));
    private static readonly Brush AccentGreen = new SolidColorBrush(Color.FromRgb(0x1D, 0x8A, 0x62));
    private static readonly Brush AccentBlue = new SolidColorBrush(Color.FromRgb(0x24, 0x5A, 0x8F));

    private bool _suppress;
    private BuildParams _params = new();
    private CompactData? _currentCompact;
    private string _currentCode = "";
    private int _rotation;

    private readonly Dictionary<string, CheckBox> _facilityOptions = new();
    private TextBlock _layoutSummary = null!;
    private TextBox _txtName = null!;
    private TextBox _txtCategory = null!;
    private TextBox _txtLibDir = null!;
    private Slider _sldW = null!, _sldD = null!, _sldFloors = null!, _sldFloorH = null!;
    private TextBlock _lblW = null!, _lblD = null!, _lblFloors = null!, _lblFloorH = null!, _lblFloorHInfo = null!;
    private CheckBox _chkStairs = null!;
    private ComboBox _cbMaterial = null!, _cbDoor = null!, _cbRoof = null!, _cbAnchor = null!;
    private string _selectedStyle = "classic";
    private readonly Dictionary<string, Button> _templateButtons = new();
    private CheckBox _chkWindows = null!, _chkFence = null!, _chkPalbox = null!;
    private TextBlock _lblStats = null!;
    private Image _previewImage = null!;
    private TextBox _txtCodePreview = null!, _txtImportCode = null!;
    private TextBlock _lblStatus = null!;

    // Full official catalog browser & manual assembly state
    private Button _btnModeHouse = null!, _btnModeLib = null!;
    private StackPanel _panelHouse = null!, _panelLib = null!;
    private TextBox _txtLibSearch = null!, _txtLibZ = null!;
    private ComboBox _cbLibSub = null!, _cbLibYaw = null!;
    private TextBlock _lblLibCount = null!, _lblLibDetail = null!;
    private ListBox _lstLib = null!, _lstParts = null!;
    private readonly List<string> _libShownIds = new();
    private readonly Dictionary<string, Button> _libCatBtns = new();
    private string _libCategory = "Pal";
    private bool _libSubInit;
    private readonly List<ExtraItemSpec> _extraItems = new();
    private bool _manualEdited;
    private CheckBox _chkGhostRoof = null!;

    // v1.4.0 paint controls & state
    private HousePaintScheme _paintScheme = new() { Enabled = false, WallColor24 = 0xF5F5F2, RoofColor24 = 0xB83B32, FoundationColor24 = 0x8A929C };
    private CheckBox _chkPaintEnabled = null!;
    private ComboBox _cbPaintSlot = null!;
    private TextBox _txtPaintHex = null!;
    private TextBlock _lblPaintInfo = null!;

    // v1.4.0 reference image panel state
    private Button _btnModeRef = null!;
    private StackPanel _panelRef = null!;
    private Image _imgRefThumb = null!, _imgRefCompare = null!;
    private TextBox _txtRefPath = null!;
    private TextBlock _lblRefAnalysis = null!;
    private Slider _sldRefFloors = null!, _sldRefW = null!;
    private TextBlock _lblRefFloors = null!, _lblRefW = null!;
    private ComboBox _cbRefRoof = null!;
    private ComboBox _cbRefViewMode = null!;
    private CheckBox _chkRefPaint = null!;
    private BitmapSource? _refBitmap;
    private ReferenceAnalysisResult? _refAnalysis;

    // v1.4.0 blueprint file code extraction state
    private ComboBox _cbDetectedCodes = null!;
    private List<ExtractedCode> _detectedCodes = new();
    private bool _cbCodesUpdating;

    public MainWindow()
    {
        Title = "SBB Prompt Studio 2.0.9 — 独立蓝图生成器（MuMu）";
        Width = 1580; Height = 960;
        MinWidth = 1340; MinHeight = 820;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = BgDark;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Foreground = TextMain;

        BuildLayout();
        LoadParamsToControls(new BuildParams { Name = "双层石宅", W = 4, D = 4, FloorHeightGrids = 3, Stairs = true });
        Regenerate();
        RefreshLibrarySubCategories();
        RefreshLibraryList();
        RefreshPartsList();
        UpdatePreviewOnly();
    }

    private static Button MakeButton(string text, Brush bg, Action onClick, double fontSize = 13, double height = 34)
    {
        var b = new Button
        {
            Content = text,
            Background = bg,
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            Height = height,
            Margin = new Thickness(0, 3, 0, 3),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        b.Template = RoundedButtonTemplate();
        b.Click += (_, _) => onClick();
        return b;
    }

    private static ControlTemplate RoundedButtonTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        t.VisualTree = border;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x36, 0x4E, 0x6B))));
        t.Triggers.Add(hover);

        var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x14, 0x38, 0x5C))));
        t.Triggers.Add(pressed);
        return t;
    }

    private static TextBox MakeTextBox(string text = "", int height = 30, bool multiline = false)
        => new TextBox
        {
            Text = text,
            Height = height,
            Background = new SolidColorBrush(Color.FromRgb(0x10, 0x16, 0x1F)),
            Foreground = TextMain,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x35, 0x47, 0x5E)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 4, 7, 4),
            FontSize = 13,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            IsReadOnly = false,
        };

    private static TextBlock MakeLabel(string text, bool bold = false, Brush? color = null)
        => new TextBlock
        {
            Text = text,
            Foreground = color ?? TextSub,
            FontSize = 13,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Margin = new Thickness(0, 5, 0, 2),
            TextWrapping = TextWrapping.Wrap,
        };

    private static ComboBox MakeComboBox(params (string Label, string Tag)[] items)
    {
        var itemStyle = new Style(typeof(ComboBoxItem));
        itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x1E, 0x2A, 0x38))));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0xF0, 0xF6, 0xFC))));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));

        var cb = new ComboBox
        {
            Height = 30,
            Margin = new Thickness(0, 1, 0, 3),
            FontSize = 13,
            Background = new SolidColorBrush(Color.FromRgb(0xE6, 0xEE, 0xF7)),
            Foreground = Brushes.Black,
            ItemContainerStyle = itemStyle,
            Tag = items.Select(it => it.Tag).ToArray(),
        };
        foreach (var (label, _) in items) cb.Items.Add(label);
        cb.SelectedIndex = 0;
        return cb;
    }

    private static string SelectedTag(ComboBox cb)
    {
        int i = cb.SelectedIndex;
        string[] tags = cb.Tag as string[] ?? Array.Empty<string>();
        return i >= 0 && i < tags.Length ? tags[i] : "";
    }

    private void SelectTag(ComboBox cb, string tag)
    {
        string[] tags = cb.Tag as string[] ?? Array.Empty<string>();
        int idx = Array.IndexOf(tags, tag);
        cb.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private static ListBox MakeDarkListBox(bool multi, double height)
    {
        var itemStyle = new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x14, 0x1C, 0x27))));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0xEA, 0xF1, 0xF8))));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
        itemStyle.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));

        var hover = new Trigger { Property = ListBoxItem.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x2A, 0x3B, 0x50))));
        itemStyle.Triggers.Add(hover);

        var sel = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        sel.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x24, 0x5A, 0x8F))));
        sel.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
        itemStyle.Triggers.Add(sel);

        var lb = new PartsListBox
        {
            Height = height,
            Background = new SolidColorBrush(Color.FromRgb(0x10, 0x16, 0x1F)),
            Foreground = TextMain,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x35, 0x47, 0x5E)),
            BorderThickness = new Thickness(1),
            ItemContainerStyle = itemStyle,
            SelectionMode = multi ? SelectionMode.Extended : SelectionMode.Single,
            Margin = new Thickness(0, 4, 0, 4),
        };
        lb.Resources[System.Windows.SystemColors.HighlightBrushKey] = new SolidColorBrush(Color.FromRgb(0x24, 0x5A, 0x8F));
        lb.Resources[System.Windows.SystemColors.InactiveSelectionHighlightBrushKey] = new SolidColorBrush(Color.FromRgb(0x2E, 0x6B, 0xA8));
        lb.Resources[System.Windows.SystemColors.InactiveSelectionHighlightTextBrushKey] = Brushes.White;
        lb.Resources[System.Windows.SystemColors.HighlightTextBrushKey] = Brushes.White;
        return lb;
    }

    private void SwitchLeftMode(bool showLibrary) => SwitchLeftMode(showLibrary ? 1 : 0);

    public void SwitchLeftMode(int mode)
    {
        _panelHouse.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
        _panelLib.Visibility = mode == 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_panelRef != null) _panelRef.Visibility = mode == 2 ? Visibility.Visible : Visibility.Collapsed;
        _btnModeHouse.Background = mode == 0 ? AccentBlue : CardBg;
        _btnModeLib.Background = mode == 1 ? AccentBlue : CardBg;
        if (_btnModeRef != null) _btnModeRef.Background = mode == 2 ? AccentBlue : CardBg;
        if (mode == 1 && !_libSubInit) RefreshLibrarySubCategories();
        if (mode == 1) RefreshLibraryList();
    }

    private void SetLibraryCategory(string cat)
    {
        _libCategory = cat;
        RefreshLibrarySubCategories();
        RefreshLibraryList();
    }

    private void RefreshLibrarySubCategories()
    {
        _libSubInit = true;
        _suppress = true;
        try
        {
            string prev = SelectedTag(_cbLibSub);
            var subs = new List<string>();
            var seen = new HashSet<string>();
            foreach (var kv in Catalog.Data.Items)
            {
                if (_libCategory.Length > 0 && kv.Value.CatZh != _libCategory) continue;
                string sub = kv.Value.Sub ?? "其他";
                if (seen.Add(sub)) subs.Add(sub);
            }
            subs.Sort(StringComparer.Ordinal);
            _cbLibSub.Items.Clear();
            _cbLibSub.Items.Add("全部子分类");
            var tags = new List<string> { "" };
            foreach (var s in subs) { _cbLibSub.Items.Add(s); tags.Add(s); }
            _cbLibSub.Tag = tags.ToArray();
            int idx = tags.IndexOf(prev);
            _cbLibSub.SelectedIndex = idx >= 0 ? idx : 0;
        }
        finally { _suppress = false; }
    }

    public void RefreshLibraryList()
    {
        if (_lstLib == null || _cbLibSub == null) return;
        string kw = _txtLibSearch.Text.Trim();
        string sub = SelectedTag(_cbLibSub);
        _libShownIds.Clear();
        _lstLib.Items.Clear();

        var rows = new List<(string id, CatalogItem it, int sort)>();
        foreach (var kv in Catalog.Data.Items)
        {
            var it = kv.Value;
            // When search text is non-empty, search across all 10 categories
            if (kw.Length == 0)
            {
                if (_libCategory.Length > 0 && it.CatZh != _libCategory) continue;
                if (sub.Length > 0 && it.Sub != sub) continue;
            }
            int rank = -1;
            if (kw.Length > 0)
            {
                rank = MatchSearchRank(it, kv.Key, kw);
                if (rank < 0) continue;
            }
            rows.Add((kv.Key, it, rank < 0 ? 0 : rank));
        }
        // For ranked search results, order by match rank then official SortId; for category view, by SortId
        var finalRows = (kw.Length > 0
            ? rows.OrderBy(x => x.sort).ThenBy(x => x.it.SortId)
            : rows.OrderBy(x => x.it.SortId)).ToList();
        foreach (var (id, it, _) in finalRows)
        {
            string ptag = it.Paintable ? "【可涂色】 " : "";
            string label = kw.Length > 0
                ? $"{ptag}{it.Zh}  [{it.CatZh}/{it.Sub}]  ({id})"
                : $"{ptag}{it.Zh}  ({it.Sub})   —   {id}";
            _lstLib.Items.Add(label);
            _libShownIds.Add(id);
        }
        _lblLibCount.Text = kw.Length > 0
            ? $"跨全部 10 类搜索到 {_libShownIds.Count} 件（官方表共 552 件可用建筑，已隐藏 12 件未开放/测试项）"
            : $"显示 {_libShownIds.Count} 件 · 可多选 (Ctrl/Shift) 后批量加入";

        foreach (var kv in _libCatBtns)
            kv.Value.Background = (kw.Length == 0 && kv.Key == _libCategory) || (kw.Length == 0 && kv.Key == "" ) ? AccentBlue : CardBg;

        UpdateLibraryDetail();
    }

    public static int MatchSearchRank(CatalogItem it, string id, string kw)
    {
        if (string.IsNullOrWhiteSpace(kw)) return 0;
        kw = kw.Trim();
        // Support space-separated multi-keyword AND search: every token must match in any field
        var tokens = kw.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
        int best = 0;
        foreach (string t in tokens)
        {
            int tr = SingleTokenRank(it, id, t);
            if (tr < 0) return -1;
            best = Math.Max(best, tr);
        }
        return best;
    }

    private static int SingleTokenRank(CatalogItem it, string id, string t)
    {
        if (it.Zh.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) return 0;
        if (id.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0
            || it.En.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) return 1;
        // Loose character-containment fallback for Chinese queries typed in non-official word order
        // (e.g. "孵蛋器" matching official "帕鲁蛋孵化器")
        if (t.Length >= 2 && t.Length <= 8)
        {
            bool allChars = true;
            foreach (char ch in t)
            {
                if (it.Zh.IndexOf(ch) < 0) { allChars = false; break; }
            }
            if (allChars) return 2;
        }
        return -1;
    }

    private List<string> SelectedLibraryIds()
    {
        var ids = new List<string>();
        foreach (var item in _lstLib.SelectedItems)
        {
            int i = _lstLib.Items.IndexOf(item);
            if (i >= 0 && i < _libShownIds.Count) ids.Add(_libShownIds[i]);
        }
        if (ids.Count == 0 && _lstLib.SelectedIndex >= 0 && _lstLib.SelectedIndex < _libShownIds.Count)
            ids.Add(_libShownIds[_lstLib.SelectedIndex]);
        if (ids.Count == 0 && _lstLib.SelectedIndex >= 0 && _lstLib.SelectedIndex < _libShownIds.Count)
            ids.Add(_libShownIds[_lstLib.SelectedIndex]);
        return ids;
    }

    private void UpdateLibraryDetail()
    {
        if (_lblLibDetail == null) return;
        var ids = SelectedLibraryIds();
        if (ids.Count == 0)
        {
            _lblLibDetail.Text = "点击上方列表选中建筑；按住 Ctrl 可多选，批量加入当前蓝图或打包新建。";
            return;
        }
        var it = Catalog.Data.Items[ids[0]];
        string mats = string.IsNullOrEmpty(it.MaterialsText) ? "无/特殊" : it.MaterialsText;
        string desc = it.Desc.Length > 90 ? it.Desc[..90] + "…" : it.Desc;
        string paintInfo = it.Paintable ? "涂色：官方支持涂色（可在中间构件清单给选中件涂色）" : "涂色：官方不支持涂色（bIsPaintable=false）";
        _lblLibDetail.Text = ids.Count > 1
            ? $"已选中 {ids.Count} 件，首项：{it.Zh} ({ids[0]})\n{paintInfo}"
            : $"{it.Zh}  ·  ID: {ids[0]}\n{paintInfo}\n材料：{mats}" + (desc.Length > 0 ? $"\n{desc}" : "");
    }

    private void AddSelectedToCurrentCompact()
    {
        if (_currentCompact == null) { SetStatus("当前没有可添加的蓝图，请先点「加入」或切换模板。", true); return; }
        var ids = SelectedLibraryIds();
        if (ids.Count == 0) { SetStatus("请先在建筑库列表中选中至少一件建筑。", true); return; }
        if (!double.TryParse(_txtLibZ.Text.Trim(), out double zLayer)) zLayer = 0;
        double yaw = 0;
        string ys = SelectedTag(_cbLibYaw);
        double.TryParse(ys, out yaw);

        int added = 0;
        int firstNewIdx1 = _currentCompact.Buildings.Count + 1;
        foreach (string id in ids)
        {
            var (lx, ly) = BlueprintEditor.FindFreeSpot(_currentCompact, id, zLayer);
            BlueprintEditor.AddItem(_currentCompact, id, lx, ly, zLayer, yaw);
            _extraItems.Add(new ExtraItemSpec { Bid = id, Lx = lx, Ly = ly, Lz = zLayer, YawDeg = yaw });
            added++;
        }
        var (ok, err) = Generator.Validate(_currentCompact);
        if (!ok) { SetStatus("添加后蓝图校验未通过：" + err, true); return; }
        RefreshFromCurrentCompact();
        ResetPartFilters();
        SelectParts(new HashSet<int> { firstNewIdx1 });
        UpdatePreviewOnly();
        SetStatus($"已把 {added} 件建筑加入当前蓝图（自动寻找不重叠位置），可直接点右侧「生成并复制蓝图码」。", false);
    }

    public void NewBlueprintFromSelectedLibraryItems()
    {
        var ids = SelectedLibraryIds();
        if (ids.Count == 0) { SetStatus("请先选中至少一件建筑，再新建蓝图。", true); return; }
        var c = BlueprintEditor.BuildFromIds(ids);
        _extraItems.Clear();
        _manualEdited = true;
        _currentCompact = c;
        string name = ids.Count == 1 && Catalog.Data.Items.TryGetValue(ids[0], out var it) ? it.Zh : $"组合蓝图_{ids.Count}件";
        _suppress = true;
        try { _txtName.Text = name; } finally { _suppress = false; }
        RefreshFromCurrentCompact();
        SetStatus(ids.Count == 1
            ? $"已以「{name}」单独生成蓝图（锚点即该建筑本身）。点右侧「生成并复制蓝图码」即可去游戏导入。"
            : $"已把选中的 {ids.Count} 件建筑排布打包为新蓝图（锚点为首件）。点右侧「生成并复制蓝图码」即可。", false);
    }

    private void RefreshFromCurrentCompact()
    {
        if (_currentCompact == null) return;
        var (ok, err) = Generator.Validate(_currentCompact);
        if (!ok) { SetStatus("蓝图校验失败：" + err, true); return; }
        _currentCode = Pwb9Codec.EncodeCompact(_currentCompact);
        _txtCodePreview.Text = _currentCode;
        int palbox = 0, other = _currentCompact.Buildings.Count;
        foreach (var r in _currentCompact.Buildings)
        {
            string bid = _currentCompact.Types[(int)r[0] - 1];
            if (bid == "PalBoxV2") palbox++;
        }
        var review = BaseReview.Inspect(_currentCompact);
        _lblStats.ToolTip = review.Count == 0 ? null : string.Join(Environment.NewLine, review);
        other -= palbox;
        int stairCnt = _currentCompact.Buildings.Count(r => { string b = _currentCompact.Types[(int)r[0] - 1]; return Catalog.Data.Items.TryGetValue(b, out var ci) && ci.Role == "stairs"; });
        _lblStats.Text = (review.Count > 0 ? $"建造提示 {review.Count}（悬停查看） · " : "") + $"建筑件数：{_currentCompact.Buildings.Count}（楼梯 {stairCnt} 段，帕鲁终端 {palbox}）   |   部件种类：{_currentCompact.Types.Count}   |   连接关系：{_currentCompact.Connections.Count}   |   锚点序号：{_currentCompact.Anchor}\n" +
                         $"蓝图码长度：{_currentCode.Length} 字符" + (_currentCompact.Paints.Count > 0 ? $"   |   涂色构件：{_currentCompact.Paints.Count} 件" : "") + (_manualEdited ? "   |   已进行手动调整（点复制不会丢失）" : "");
        RefreshPartsList();
        UpdatePreviewOnly();
    }

    private void RemoveSelectedPart()
    {
        if (_currentCompact == null) return;
        if (_lstParts.SelectedItems.Count != 1) { SetStatus("此操作需要单选一个构件。", true); return; }
        int idx = ((PartRow)_lstParts.SelectedItem).Id - 1;
        if (idx < 0 || idx >= _currentCompact.Buildings.Count) { SetStatus("请先在下方构件清单中点选要移除的构件。", true); return; }
        var r = _currentCompact.Buildings[idx];
        string bid = _currentCompact.Types[(int)r[0] - 1];
        BlueprintEditor.RemoveItem(_currentCompact, idx + 1);
        _extraItems.RemoveAll(e => string.Equals(e.Bid, bid, StringComparison.OrdinalIgnoreCase)
            && Math.Abs(e.Lx - r[1]) < 0.5 && Math.Abs(e.Ly - r[2]) < 0.5 && Math.Abs(e.Lz - r[3]) < 0.5);
        _manualEdited = true;
        RefreshFromCurrentCompact();
        SetStatus($"已移除构件 #{idx + 1}（{bid}）及相关连接。", false);
    }

    internal void RotateSelectedPart()
    {
        if (_currentCompact == null) return;
        if (_lstParts.SelectedItems.Count != 1) { SetStatus("此操作需要单选一个构件。", true); return; }
        int idx = ((PartRow)_lstParts.SelectedItem).Id - 1;
        if (idx < 0 || idx >= _currentCompact.Buildings.Count) { SetStatus("请先在下方构件清单中点选要旋转的构件。", true); return; }
        BlueprintEditor.RotateItem(_currentCompact, idx + 1, 90);
        _manualEdited = true;
        RefreshFromCurrentCompact();

        UpdatePreviewOnly();
        SetStatus($"已将构件 #{idx + 1} 绕竖直轴旋转 90°。", false);
    }

    private void SetSelectedPartAsAnchor()
    {
        if (_currentCompact == null) return;
        if (_lstParts.SelectedItems.Count != 1) { SetStatus("此操作需要单选一个构件。", true); return; }
        int idx = ((PartRow)_lstParts.SelectedItem).Id - 1;
        if (idx < 0 || idx >= _currentCompact.Buildings.Count) { SetStatus("请先在下方构件清单中点选作为锚点的构件。", true); return; }
        BlueprintEditor.SetAnchorAndRebase(_currentCompact, idx + 1);
        _manualEdited = true;
        RefreshFromCurrentCompact();

        UpdatePreviewOnly();
        SetStatus($"已将构件 #{idx + 1} 设为锚点并平移到局部原点 (0,0,0)。", false);
    }

    private void BuildLayout()
    {
        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Content = root;

        // Top workflow banner
        var banner = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x2B, 0x28)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x24, 0x64, 0x55)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 9, 14, 9),
            Margin = new Thickness(0, 0, 0, 12),
        };
        banner.Child = new TextBlock
        {
            Text = "游戏内使用主流程（立即生效、无需重启游戏）：① 在下方点「生成并复制蓝图码」  →  ② 切回游戏按 B 打开建造菜单  →  ③ 点 SBB「蓝图」按钮  →  ④ 在库面板输入框按 Ctrl+V 后点「导入」  →  ⑤ 在命名框点确认，即进入 SBB 原生 3D 预览放置",
            Foreground = new SolidColorBrush(Color.FromRgb(0x9E, 0xF0, 0xCB)),
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetRow(banner, 0);
        root.Children.Add(banner);

        var cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(410) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(410) });
        Grid.SetRow(cols, 1);
        root.Children.Add(cols);

        // ---------- Left panel ----------
        var leftBorder = PanelContainer(cols, 0);
        var leftGrid = new Grid { Margin = new Thickness(10) };
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        leftBorder.Child = leftGrid;

        var modeRow = new Grid();
        modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _btnModeHouse = MakeButton("房屋模板生成", AccentBlue, () => SwitchLeftMode(0), 11.5, 34);
        _btnModeHouse.Margin = new Thickness(0, 2, 3, 6);
        Grid.SetColumn(_btnModeHouse, 0);
        _btnModeLib = MakeButton("全量建筑库 (552)", CardBg, () => SwitchLeftMode(1), 11.5, 34);
        _btnModeLib.Margin = new Thickness(3, 2, 3, 6);
        Grid.SetColumn(_btnModeLib, 1);
        _btnModeRef = MakeButton("参考图生成", CardBg, () => SwitchLeftMode(2), 11.5, 34);
        _btnModeRef.Margin = new Thickness(3, 2, 0, 6);
        Grid.SetColumn(_btnModeRef, 2);
        modeRow.Children.Add(_btnModeHouse);
        modeRow.Children.Add(_btnModeLib);
        modeRow.Children.Add(_btnModeRef);
        Grid.SetRow(modeRow, 0);
        leftGrid.Children.Add(modeRow);

        var leftScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var leftHost = new Grid();
        _panelHouse = new StackPanel();
        _panelLib = new StackPanel { Visibility = Visibility.Collapsed };
        _panelRef = new StackPanel { Visibility = Visibility.Collapsed };
        leftHost.Children.Add(_panelHouse);
        leftHost.Children.Add(_panelLib);
        leftHost.Children.Add(_panelRef);
        leftScroll.Content = leftHost;
        Grid.SetRow(leftScroll, 1);
        leftGrid.Children.Add(leftScroll);

        var leftStack = _panelHouse;
        leftStack.Children.Add(MakeLabel("建筑结构", true, TextMain));
        _galleryButton = MakeButton("选模板", AccentBlue, OpenGallery);
        static BuildParams Landmark(string name, string style, string material, int w, int d) =>
            new() { Name = name, Style = style, Material = material, W = w, D = d, Floors = 2, FloorHeightGrids = 2, Stairs = true, Windows = true };
        var stylePresets = new (string Label, BuildParams P)[]
        {
            ("火柴盒", new BuildParams { Name = "火柴盒", W = 5, D = 4 }),
            ("月井回廊庭院", Landmark("月井回廊庭院", "cloister", "ancient", 9, 9)),
            ("双塔堡", Landmark("双塔堡", "citadel", "stone", 10, 8)),
            ("晨光十字殿", Landmark("晨光十字殿", "basilica", "sf", 9, 10)),
            ("现代退台玻璃", new BuildParams { Name = "现代退台玻璃别墅", Style = "modern", Material = "sf", W = 6, D = 5, Floors = 2, FloorHeightGrids = 3, Stairs = true, FenceTerrace = true, Windows = true, Roof = "flat" }),
            ("门洞连廊海边别墅", new BuildParams { Name = "门洞连廊海边别墅", Style = "colonnade", Material = "ancient", W = 6, D = 5, Floors = 2, FloorHeightGrids = 4, Stairs = true, FenceTerrace = true, Windows = false, Roof = "flat" }),
            ("环海八庭堡", new BuildParams { Name = "环海八庭堡", Style = "sea_keep", W = 8, D = 8, Floors = 4, FloorHeightGrids = 2, Roof = "pyramid" }),
            ("八角灯楼", Landmark("八角灯楼", "lantern", "stone", 9, 9)),
            ("舰艏大厅", Landmark("舰艏大厅", "prow", "metal", 9, 10)),
            ("蝶翼馆", new BuildParams { Name = "蝶翼馆", Style = "butterfly", Material = "sf", W = 10, D = 9, Floors = 1, FloorHeightGrids = 2 }),
            ("环形竞技场", new BuildParams { Name = "环形竞技场", Style = "arena", Material = "stone", W = 10, D = 9, Floors = 3, FloorHeightGrids = 1 }),
            ("天守阁", new BuildParams { Name = "天守阁", Style = "pagoda", Material = "japanese", W = 9, D = 9, Floors = 4, FloorHeightGrids = 2, Roof = "pyramid" }),
            ("星环基地", Landmark("星环基地", "station", "sf", 10, 10)),
        };
        foreach (var (label, bp) in stylePresets.Concat(PlanTemplates.Presets.Values.Select(p => (p.Name,p))))
        {
            var captured = bp;
            var sb = MakeButton(label, CardBg, () =>
            {
                _extraItems.Clear();
                LoadParamsToControls(captured.Clone());
                Regenerate();
            }, 12.5, 31);
            sb.Width = 150;
            sb.Margin = new Thickness(0, 2, 5, 2);
            _templateButtons[bp.Style] = sb;
            _galleryItems[bp.Style] = bp;
        }
        leftStack.Children.Add(_galleryButton);
        var options = new WrapPanel();
        void AddOption(string id, string label)
        {
            var box = MakeCheckBox(label, true);
            box.Margin = new Thickness(0, 3, 12, 3);
            box.Click += (_, _) => Regenerate();
            _facilityOptions.Add(id, box);
            options.Children.Add(box);
        }
        string[] labels = { "作业流水线", "帕鲁球流水线", "武器流水线" };
        for (int i = 0; i < labels.Length; i++) AddOption(BaseLayout.Lines[i], labels[i]);
        foreach (var item in BaseLayout.Equipment) AddOption(item.Id, item.Label);
        leftStack.Children.Add(new Expander { Header = "首层设施与家具", Foreground = TextMain,
            Content = options, IsExpanded = true });
        _layoutSummary = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = TextSub, FontSize = 12 };
        leftStack.Children.Add(_layoutSummary);

        leftStack.Children.Add(MakeLabel("蓝图名称", true, TextMain));
        _txtName = MakeTextBox(_params.Name);
        _txtName.TextChanged += (_, _) => { if (!_suppress) Regenerate(); };
        leftStack.Children.Add(_txtName);

        AddSliderRow(leftStack, "宽（格，每格 4 米）", 1, 10, 4, out _sldW, out _lblW);
        AddSliderRow(leftStack, "深（格，每格 4 米）", 1, 10, 4, out _sldD, out _lblD);
        AddSliderRow(leftStack, "层数", 1, 8, 2, out _sldFloors, out _lblFloors);
        AddSliderRow(leftStack, "层高（格，1格=3.25米墙高，默认3格）", 1, 6, 3, out _sldFloorH, out _lblFloorH);
        _lblFloorHInfo = new TextBlock { Foreground = TextSub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        leftStack.Children.Add(_lblFloorHInfo);
        _chkStairs = MakeCheckBox("每层之间自动建双排加宽楼梯（楼板自动留洞）", true);
        _chkStairs.Checked += (_, _) => { if (!_suppress) Regenerate(); };
        _chkStairs.Unchecked += (_, _) => { if (!_suppress) Regenerate(); };
        leftStack.Children.Add(_chkStairs);

        leftStack.Children.Add(MakeLabel("主体材质", true, TextMain));
        _cbMaterial = MakeComboBox(("石材 (Stone)", "stone"), ("木材 (Wood)", "wood"), ("金属 (Metal)", "metal"), ("玻璃 (Glass)", "glass"), ("古石遗迹 (Ancient)", "ancient"), ("日式和风 (Japanese)", "japanese"), ("简约/科幻 (SF)", "sf"));
        _cbMaterial.SelectionChanged += (_, _) => { if (!_suppress) Regenerate(); };
        leftStack.Children.Add(_cbMaterial);

        leftStack.Children.Add(MakeLabel("大门所在边", true, TextMain));
        _cbDoor = MakeComboBox(("前边 (默认 -Y)", "front"), ("后边 (+Y)", "back"), ("左边 (-X)", "left"), ("右边 (+X)", "right"));
        _cbDoor.SelectionChanged += (_, _) => { if (!_suppress) Regenerate(); };
        leftStack.Children.Add(_cbDoor);

        leftStack.Children.Add(MakeLabel("屋顶样式", true, TextMain));
        _cbRoof = MakeComboBox(("平顶（可放露台家具）", "flat"), ("金字塔尖顶", "pyramid"));
        _cbRoof.SelectionChanged += (_, _) => { if (!_suppress) Regenerate(); };
        leftStack.Children.Add(_cbRoof);

        leftStack.Children.Add(MakeLabel("锚点位置（四个边角地基之一）", true, TextMain));
        _cbAnchor = MakeComboBox(("左前角地基 front_left（推荐）", "front_left"), ("右前角地基 front_right", "front_right"), ("左后角地基 back_left", "back_left"), ("右后角地基 back_right", "back_right"));
        _cbAnchor.SelectionChanged += (_, _) => { if (!_suppress) Regenerate(); };
        leftStack.Children.Add(_cbAnchor);

        _chkWindows = MakeCheckBox("带窗户（二层及非门侧开窗）", true);
        _chkFence = MakeCheckBox("顶层露台围栏", false);
        _chkPalbox = MakeCheckBox("内置帕鲁终端（放一楼）", false);
        foreach (var option in new[] { _chkWindows, _chkFence, _chkPalbox })
        {
            option.Checked += (_,_) => { if (!_suppress) Regenerate(); };
            option.Unchecked += (_,_) => { if (!_suppress) Regenerate(); };
        }
        leftStack.Children.Add(_chkWindows);
        leftStack.Children.Add(_chkFence);
        leftStack.Children.Add(_chkPalbox);

        BuildPaintSection(leftStack);

        leftStack.Children.Add(MakeLabel("SBB 库分类标签（可选，写入库时使用）", true, TextMain));
        _txtCategory = MakeTextBox("");
        leftStack.Children.Add(_txtCategory);

        leftStack.Children.Add(MakeLabel("SBB 官方库目录", true, TextMain));
        _txtLibDir = MakeTextBox(LibraryWriter.DefaultLibraryDirectory);
        leftStack.Children.Add(_txtLibDir);

        // ----- Library browser panel (official 552 buildings) -----
        _panelLib.Children.Add(MakeLabel("搜索（输入关键词时自动跨全部 10 大类查找）：", true, TextMain));
        _txtLibSearch = MakeTextBox("", 30);
        _txtLibSearch.ToolTip = "支持中文名、ObjectID（如 HatchingPalEgg）、英文或子分类（如 流水线 / 孵蛋 / 牧场）";
        _txtLibSearch.TextChanged += (_, _) => { if (!_suppress && _libSubInit) RefreshLibraryList(); };
        _panelLib.Children.Add(_txtLibSearch);

        _panelLib.Children.Add(MakeLabel("官方建造大类（与游戏 B 键顶部标签一致）：", true, TextMain));
        var catWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        var catList = new List<(string key, string label)> { ("", "全部") };
        foreach (var c in Catalog.Data.Categories) catList.Add((c.Zh, c.Zh));
        foreach (var (key, label) in catList)
        {
            string captured = key;
            var b = MakeButton(label, captured == _libCategory ? AccentBlue : CardBg, () =>
            {
                _txtLibSearch.Text = "";
                SetLibraryCategory(captured);
            }, 11.5, 28);
            b.Width = 62;
            b.Margin = new Thickness(0, 2, 4, 2);
            catWrap.Children.Add(b);
            _libCatBtns[key] = b;
        }
        _panelLib.Children.Add(catWrap);

        _panelLib.Children.Add(MakeLabel("二级子分类筛选：", true, TextMain));
        _cbLibSub = MakeComboBox(("全部子分类", ""));
        _cbLibSub.SelectionChanged += (_, _) => { if (!_suppress) RefreshLibraryList(); };
        _panelLib.Children.Add(_cbLibSub);

        _lblLibCount = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xDC, 0xFF)), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 2) };
        _panelLib.Children.Add(_lblLibCount);

        _lstLib = MakeDarkListBox(true, 215);
        _lstLib.SelectionChanged += (_, _) => { if (!_suppress) UpdateLibraryDetail(); };
        _panelLib.Children.Add(_lstLib);

        _lblLibDetail = new TextBlock { Foreground = TextSub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6), MinHeight = 74 };
        _panelLib.Children.Add(_lblLibDetail);

        var zRow = new Grid();
        zRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        zRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var zBox = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
        zBox.Children.Add(MakeLabel("放置层高度 Z (cm)：一楼 0 / 二楼 325 / 三楼 650", false, TextSub));
        _txtLibZ = MakeTextBox("0", 28);
        zBox.Children.Add(_txtLibZ);
        Grid.SetColumn(zBox, 0);
        var yawBox = new StackPanel { Margin = new Thickness(4, 0, 0, 0) };
        yawBox.Children.Add(MakeLabel("放置朝向（旋转角度）", false, TextSub));
        _cbLibYaw = MakeComboBox(("0° (默认朝向)", "0"), ("90° (顺时针)", "90"), ("180°", "180"), ("270°", "270"));
        yawBox.Children.Add(_cbLibYaw);
        Grid.SetColumn(yawBox, 1);
        zRow.Children.Add(zBox);
        zRow.Children.Add(yawBox);
        _panelLib.Children.Add(zRow);

        _panelLib.Children.Add(MakeButton("① 加入当前蓝图（自动找空位不重叠）", AccentGreen, AddSelectedToCurrentCompact, 13.5, 40));
        _panelLib.Children.Add(MakeButton("② 选中件新建独立 / 组合蓝图（替换当前）", AccentBlue, NewBlueprintFromSelectedLibraryItems, 13, 38));
        _panelLib.Children.Add(MakeLabel("小提示：加入后可到中间预览图下方的构件清单里旋转、删除或改锚点。列表中【可涂色】标签来自官方包 bIsPaintable 字段，选中后可用下方涂色按钮给箱子/收纳柜上色。", false, TextSub));

        BuildReferencePanel(_panelRef);

        // ---------- Center panel (preview) ----------
        var centerBorder = PanelContainer(cols, 1);
        var centerGrid = new Grid { Margin = new Thickness(12) };
        centerBorder.Child = centerGrid;
        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        centerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _lblStats = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xDC, 0xFF)), FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        Grid.SetRow(_lblStats, 0);
        centerGrid.Children.Add(_lblStats);

        var previewHolder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x1B, 0x26)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x2C, 0x3B, 0x4E)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 10, 0, 10),
        };
        _previewImage = new Image { Stretch = Stretch.Uniform };
        AttachBoxSelection(previewHolder);

        Grid.SetRow(previewHolder, 1);
        centerGrid.Children.Add(previewHolder);

        var centerBtns = new WrapPanel();
        centerBtns.Children.Add(MakeSizedButton("旋转视角 90°", AccentBlue, () => { _rotation = (_rotation + 1) % 4; UpdatePreviewOnly(); }, 150));
        centerBtns.Children.Add(MakeSizedButton("导出预览图 PNG", CardBg, ExportPreviewPng, 165));
        centerBtns.Children.Add(MakeSizedButton("按左侧参数重建房屋", AccentGreen, () => { _manualEdited = false; Regenerate(); }, 165));
        _chkGhostRoof = new CheckBox { Content = "透视屋顶(查看室内家具)", IsChecked = false, Foreground = TextMain, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), FontSize = 12.5 };
        _chkGhostRoof.Checked += (_, _) => UpdatePreviewOnly();
        _chkGhostRoof.Unchecked += (_, _) => UpdatePreviewOnly();
        centerBtns.Children.Add(MakeSizedButton("基地规划 · 覆盖 / 分区", AccentBlue, OpenLayout, 165));
        centerBtns.Children.Add(_chkGhostRoof);
        Grid.SetRow(centerBtns, 2);
        centerGrid.Children.Add(centerBtns);

        var partsBox = new Border { Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8), Background = CardBg, CornerRadius = new CornerRadius(5) };
        var partsStack = new StackPanel();
        BuildBatchPanel(partsStack);
        partsBox.Child = partsStack;
        Grid.SetRow(partsBox, 3);
        centerGrid.Children.Add(partsBox);

        // ---------- Right panel (code & actions) ----------
        var rightBorder = PanelContainer(cols, 2);
        var rightGrid = new Grid { Margin = new Thickness(12) };
        rightBorder.Child = rightGrid;
        rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var topStack = new StackPanel();
        Grid.SetRow(topStack, 0);
        rightGrid.Children.Add(topStack);

        topStack.Children.Add(MakeButton("生成并复制蓝图码（推荐）", AccentGreen, CopyCurrentCode, 17, 50));
        topStack.Children.Add(MakeButton("导出蓝图码 .txt 文件", AccentBlue, ExportCodeTxt, 13, 35));
        topStack.Children.Add(MakeButton("直接写入 SBB 官方库（需重启游戏生效）", CardBg, SaveToOfficialLibrary, 12.5, 34));

        _lblStatus = new TextBlock
        {
            Text = "就绪。所有参数改动会实时更新右侧蓝图码。",
            Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0xE8, 0xB5)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 4),
            FontSize = 12.5,
        };
        topStack.Children.Add(_lblStatus);

        topStack.Children.Add(MakeLabel("当前生成的蓝图码（点击框内 Ctrl+A 全选 / Ctrl+C 复制）", true, TextMain));
        _txtCodePreview = MakeTextBox("", 125, true);
        _txtCodePreview.IsReadOnly = true;
        _txtCodePreview.FontFamily = new FontFamily("Consolas");
        _txtCodePreview.FontSize = 11;
        topStack.Children.Add(_txtCodePreview);

        topStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(0x33, 0x44, 0x55)), Margin = new Thickness(0, 10, 0, 6) });
        topStack.Children.Add(MakeLabel("导入 / 查看已有的 PWB9D 蓝图码（粘贴整段文字也能自动提取码）", true, TextMain));

        var importGrid = new Grid();
        importGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var importBoxBorder = new Border { Child = importGrid };
        Grid.SetRow(importBoxBorder, 1);
        rightGrid.Children.Add(importBoxBorder);

        var importDock = new StackPanel { VerticalAlignment = VerticalAlignment.Stretch };
        var openBtnRow = new WrapPanel();
        openBtnRow.Children.Add(MakeSizedButton("打开文件识别蓝图码…", AccentBlue, OpenBlueprintFileDialog, 180, 32));
        openBtnRow.Children.Add(MakeSizedButton("从框内文本提取", CardBg, ExtractFromImportBoxText, 135, 32));
        importDock.Children.Add(openBtnRow);
        _cbDetectedCodes = MakeComboBox(("（文件中识别到多个码时在此切换）", ""));
        _cbDetectedCodes.SelectionChanged += (_, _) => OnDetectedCodeSelected();
        _cbDetectedCodes.Visibility = Visibility.Collapsed;
        importDock.Children.Add(_cbDetectedCodes);

        _txtImportCode = MakeTextBox("", 110, true);
        _txtImportCode.FontFamily = new FontFamily("Consolas");
        _txtImportCode.FontSize = 11;
        _txtImportCode.AllowDrop = true;
        _txtImportCode.PreviewDragOver += (_, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
        _txtImportCode.Drop += (_, e) =>
        {
            try
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                        LoadBlueprintCodeFromFile(files[0]);
                }
                else if (e.Data.GetDataPresent(DataFormats.Text))
                {
                    _txtImportCode.Text = e.Data.GetData(DataFormats.Text) as string ?? "";
                    ExtractFromImportBoxText();
                }
            }
            catch (Exception ex) { SetStatus("拖入识别失败：" + ex.Message, true); }
        };
        importDock.Children.Add(_txtImportCode);
        importDock.Children.Add(MakeButton("解析此码并预览外观", AccentBlue, ImportCodePreview, 12.5, 32));
        var importBtnRow = new WrapPanel();
        importBtnRow.Children.Add(MakeSizedButton("复制此码到剪贴板", AccentGreen, CopyImportedCode, 170, 31));
        importBtnRow.Children.Add(MakeSizedButton("将此码入库", CardBg, SaveImportedToLibrary, 130, 31));
        importDock.Children.Add(importBtnRow);
        importBoxBorder.Child = importDock;
        // Keep layout simple: outer rightGrid row 1 hosts the StackPanel directly
        Grid.SetRow(importBoxBorder, 1);
    }

    private static void SetCol(Border b, int col)
    {
        Grid.SetColumn(b, col);
        if (b.Parent is Grid g) g.Children.Remove(b);
    }

    private static Border PanelContainer(Grid parent, int col)
    {
        var b = new Border
        {
            Background = PanelBg,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x28, 0x37, 0x49)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(col == 0 ? 0 : 6, 0, col == 2 ? 0 : 6, 0),
        };
        Grid.SetColumn(b, col);
        parent.Children.Add(b);
        return b;
    }

    private void AddSliderRow(StackPanel parent, string label, int min, int max, int val, out Slider sliderOut, out TextBlock labelOut)
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var l = MakeLabel(label, true, TextMain);
        var valueLabel = new TextBlock { Text = val.ToString(), Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xDC, 0xFF)), FontWeight = FontWeights.Bold, Margin = new Thickness(8, 7, 4, 3) };
        Grid.SetColumn(valueLabel, 1);
        header.Children.Add(l);
        header.Children.Add(valueLabel);
        parent.Children.Add(header);

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = val,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            Height = 26,
        };
        slider.ValueChanged += (_, _) =>
        {
            valueLabel.Text = ((int)Math.Round(slider.Value)).ToString();
            if (!_suppress) Regenerate();
        };
        parent.Children.Add(slider);
        sliderOut = slider;
        labelOut = valueLabel;
    }

    private static CheckBox MakeCheckBox(string text, bool isChecked)
        => new CheckBox { Content = text, IsChecked = isChecked, Foreground = TextMain, FontSize = 13, Margin = new Thickness(0, 5, 0, 1) };

    private static Button MakeSizedButton(string text, Brush bg, Action click, double width, double height = 34)
    {
        var b = MakeButton(text, bg, click, 12.5, height);
        b.Width = width;
        b.Margin = new Thickness(0, 3, 7, 3);
        return b;
    }

    private void LoadParamsToControls(BuildParams p)
    {
        _suppress = true;
        try
        {
            _params = BuildParams.Normalize(p);
            bool plan = PlanTemplates.Presets.ContainsKey(_params.Style);
            _sldW.Maximum = _sldD.Maximum = plan ? 12 : 10;
            _sldW.IsEnabled = _sldD.IsEnabled = !plan;
            _galleryButton.Content = $"选模板   ·   {(_galleryItems.TryGetValue(_params.Style,out var item) ? item.Name : _params.Name)}   ▾";
            _sldFloors.Maximum = 8;
            _sldW.Minimum = _sldD.Minimum = 1;
            _txtName.Text = _params.Name;
            _sldW.Value = _params.W; _lblW.Text = _params.W.ToString();
            _sldD.Value = _params.D; _lblD.Text = _params.D.ToString();
            _sldFloors.Value = _params.Floors; _lblFloors.Text = _params.Floors.ToString();
            _sldFloorH.Value = _params.FloorHeightGrids; _lblFloorH.Text = _params.FloorHeightGrids.ToString();
            _chkStairs.IsChecked = _params.Stairs;
            _selectedStyle = _params.Style;
            foreach (var (style, button) in _templateButtons)
                button.Background = style == _selectedStyle ? AccentBlue : CardBg;
            bool landmark = plan || _selectedStyle is "arena" or "pagoda" or "cloister" or "citadel" or "basilica" or "lantern" or "prow" or "butterfly" or "station" or "harbor" or "sea_keep";
            _sldW.Minimum = _sldD.Minimum = landmark ? 7 : 1;
            _cbDoor.ToolTip = landmark ? "旋转整栋建筑，使主入口朝向所选方位。左右朝向会交换宽深。" : "选择大门所在边";
            _sldFloors.Maximum = _selectedStyle == "arena" ? 3 : 8;
            _sldFloorH.IsEnabled = _cbRoof.IsEnabled = _chkWindows.IsEnabled = _selectedStyle != "arena";
            _chkStairs.Content = landmark ? "自动布置楼梯与楼板开口" : "每层之间自动建双排加宽楼梯（楼板自动留洞）";
            SelectTag(_cbMaterial, _params.Material);
            SelectTag(_cbDoor, _params.DoorSide);
            SelectTag(_cbRoof, _params.Roof);
            SelectTag(_cbAnchor, _params.Anchor);
            _chkWindows.IsChecked = _params.Windows;
            _chkFence.IsChecked = _params.FenceTerrace;
            _chkPalbox.IsChecked = _params.Palbox;
        }
        finally { _suppress = false; }
    }

    private BuildParams ReadControlsToParams()
    {
        return BuildParams.Normalize(new BuildParams
        {
            Name = _txtName.Text,
            W = (int)Math.Round(_sldW.Value),
            D = (int)Math.Round(_sldD.Value),
            Floors = (int)Math.Round(_sldFloors.Value),
            FloorHeightGrids = (int)Math.Round(_sldFloorH.Value),
            Stairs = _chkStairs.IsChecked == true,
            Material = SelectedTag(_cbMaterial),
            Style = _selectedStyle,
            DoorSide = SelectedTag(_cbDoor),
            Roof = SelectedTag(_cbRoof),
            Anchor = SelectedTag(_cbAnchor),
            Windows = _chkWindows.IsChecked == true,
            FenceTerrace = _chkFence.IsChecked == true,
            Palbox = _chkPalbox.IsChecked == true,
        });
    }

    public void Regenerate()
    {
        try
        {
            _params = ReadControlsToParams();
            if (_lblFloorHInfo != null)
                _lblFloorHInfo.Text = PlanTemplates.Presets.ContainsKey(_params.Style)
                    ? "分层模板 · 固定 12×12 网格。层数调整最高层，其余区域按比例升降。"
                    : _params.Style == "arena" ? "宽深含看台，短边 7–8 格最多 2 级，9–10 格最多 3 级。南北入口，东西楼梯。"
                    : _params.Style == "pagoda" ? "每层向内收进，四面外挑一格古石檐。中央楼梯贯通各层。"
                    : _params.Style == "station" ? "四角停靠舱、玻璃连廊和中央指挥厅。"
                    : _params.Style == "sea_keep"
                    ? "宽 7 / 8–9 / 10 对应小、中、大八庭堡，深度调节主塔半径。层数控制主塔层数。"
                    : _params.Style is "lantern" or "prow" or "butterfly"
                    ? "斜边建筑 · 三角地基与楼板对齐。开启窗户可拼接正反三角墙。和风材质的三角屋顶采用木材。"
                    : _params.Style is "cloister" or "citadel" or "basilica" or "harbor"
                    ? $"分层建筑 · 实际尺寸 {Math.Max(7,_params.W)} × {Math.Max(7,_params.D)} 格。每层按轮廓铺设楼板，自动设门与锚点。"
                    : $"当前层高 = {_params.FloorHeightGrids} 格 × 3.25 米 = {_params.FloorHeightGrids * 3.25:0.##} 米（{_params.FloorHeightGrids * 325} cm）；楼梯每跑 {_params.FloorHeightGrids} 段";
            var res = Generator.Build(_params);
            _currentCompact = res.Compact;
            // Re-apply user-added extra buildings so changing house size/material does not drop them
            foreach (var ex in _extraItems)
                BlueprintEditor.AddItem(_currentCompact, ex.Bid, ex.Lx, ex.Ly, ex.Lz, ex.YawDeg);
            _layoutSummary.Text = "";
            var selected = _facilityOptions.Where(pair => pair.Value.IsChecked == true)
                .Select(pair => pair.Key).ToHashSet();
            if (selected.Count > 0)
            {
                var layout = new BaseLayout(_currentCompact, 35, false,
                    BaseLayout.Lines.Select(selected.Contains).ToArray(), 0, 0, selected);
                _currentCompact = layout.Result;
                _layoutSummary.Text = (layout.Virtual ? "无终端，按虚拟中心规划。 " : "") +
                    "首层已放置 / 目标（空间不足时跳过）\n" + string.Join("  ", layout.Summary);
            }
            if (_params.Style != "sea_keep" || _paintScheme.Enabled)
                PaintHelper.ApplyScheme(_currentCompact, _paintScheme);
            _manualEdited = false;
            var (ok, err) = Generator.Validate(_currentCompact);
            if (!ok) throw new InvalidOperationException(err);
            RefreshFromCurrentCompact();
        }
        catch (Exception ex)
        {
            SetStatus("生成失败：" + ex.Message, true);
        }
    }

    private void UpdatePreviewOnly()
    {
        if (_currentCompact == null) return;
        // Render crisp vector DrawingImage at a fixed high resolution
        var selected = SelectedParts();
        UpdateSelectionSummary(selected);
        _projected.Clear();
        bool ghost = _chkGhostRoof != null && _chkGhostRoof.IsChecked == true;
        var drawing = PreviewRenderer.RenderDrawing(_currentCompact, _rotation, 1200, 860, 0, ghost, selected, _projected);
        _previewImage.Source = drawing;
    }

    private static bool SetClipboardSafe(string text)
    {
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return true; }
            catch { System.Threading.Thread.Sleep(30); }
        }
        return false;
    }

    private void CopyCurrentCode()
    {
        if (!_manualEdited) Regenerate();
        else RefreshFromCurrentCompact();
        if (string.IsNullOrEmpty(_currentCode)) return;
        if (SetClipboardSafe(_currentCode))
            SetStatus($"已复制 { _currentCode.Length } 字符蓝图码！现在切回游戏按 B → 点 SBB「蓝图」→ Ctrl+V → 导入。", false);
        else
            SetStatus("系统剪贴板被其他程序短暂占用，请在上方蓝图码框内 Ctrl+A 后 Ctrl+C。", true);
    }

    private void ExportCodeTxt()
    {
        if (!_manualEdited) Regenerate();
        if (string.IsNullOrEmpty(_currentCode)) return;
        string safe = string.Join("_", (_params.Name.Length > 0 ? _params.Name : "blueprint").Split(Path.GetInvalidFileNameChars()));
        var dlg = new SaveFileDialog
        {
            Title = "保存蓝图码文件",
            Filter = "文本文件 (*.txt)|*.txt",
            FileName = safe + ".txt",
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                File.WriteAllText(dlg.FileName, _currentCode + Environment.NewLine, new System.Text.UTF8Encoding(false));
                SetStatus("已导出纯蓝图码文件：" + dlg.FileName, false);
            }
            catch (Exception ex) { SetStatus("导出失败：" + ex.Message, true); }
        }
    }

    private void ExportPreviewPng()
    {
        if (_currentCompact == null) return;
        string safe = string.Join("_", (_params.Name.Length > 0 ? _params.Name : "blueprint").Split(Path.GetInvalidFileNameChars()));
        var dlg = new SaveFileDialog
        {
            Title = "保存预览图 PNG",
            Filter = "PNG 图片 (*.png)|*.png",
            FileName = safe + "_preview.png",
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                PreviewRenderer.SavePng(_currentCompact, _rotation, dlg.FileName, 1600, 1150);
                SetStatus("预览图已保存：" + dlg.FileName, false);
            }
            catch (Exception ex) { SetStatus("保存预览图失败：" + ex.Message, true); }
        }
    }

    private void SaveToOfficialLibrary()
    {
        if (!_manualEdited) Regenerate();
        SaveCodeToLibrary(_currentCode, _params.Name);
    }

    private void SaveImportedToLibrary()
    {
        try
        {
            string code = ResolveImportCode(out _);
            _txtImportCode.Text = code;
            var c = Pwb9Codec.DecodeToCompact(code);
            string defaultName = c.Paints.Count > 0 ? "导入的涂色蓝图" : "导入的蓝图";
            SaveCodeToLibrary(code, defaultName);
        }
        catch (Exception ex) { SetStatus("蓝图码解析失败：" + ex.Message, true); }
    }

    private void SaveCodeToLibrary(string code, string name)
    {
        string dir = _txtLibDir.Text.Trim();
        var confirm = MessageBox.Show(
            $"确认将此蓝图写入 SBB 官方库文件？\n\n名称：{name}\n目录：{dir}\n\n注意：\n" +
            "1. 正在运行中的游戏把库索引缓存在内存里，需重启游戏后才会在 SBB 库列表看到此条目。\n" +
            "2. 写入后、重启前请避免在游戏里另存新蓝图，以免游戏用旧内存索引覆盖本次写入（程序已自动备份原索引到 sbbps_backups 文件夹）。\n\n" +
            "若希望立即免重启用，请用上方「生成并复制蓝图码」在游戏内 Ctrl+V 导入。",
            "写入 SBB 官方库确认", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (confirm != MessageBoxResult.Yes) return;
        try
        {
            string path = LibraryWriter.SaveToSbbLibrary(name, code, _txtCategory.Text, dir);
            SetStatus("已写入 SBB 官方库记录：" + Path.GetFileName(path) + "（重启游戏后可见）", false);
            MessageBox.Show("已成功写入 SBB 官方库！\n重启游戏后打开 SBB 蓝图库即可看到该条目。\n\n记录文件：\n" + path,
                "入库成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetStatus("写入 SBB 库失败：" + ex.Message, true);
            MessageBox.Show("写入失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportCodePreview()
    {
        try
        {
            string code = ResolveImportCode(out string hint);
            var c = Pwb9Codec.DecodeToCompact(code);
            var (ok, err) = Generator.Validate(c);
            if (!ok) throw new InvalidOperationException("Schema 校验失败：" + err);
            _currentCompact = c;
            _currentCode = code;
            _txtImportCode.Text = code;
            _txtCodePreview.Text = code;
            _manualEdited = true;
            _extraItems.Clear();
            RefreshPartsList();
            _lblStats.ToolTip = string.Join(Environment.NewLine, BaseReview.Inspect(c));
        _lblStats.Text = $"已导入码解析成功：建筑件数 {c.Buildings.Count}，部件种类 {c.Types.Count}，连接数 {c.Connections.Count}，锚点序号 {c.Anchor}，涂色构件 {c.Paints.Count} 件，码长 {code.Length} 字符";
            UpdatePreviewOnly();
            SetStatus($"已成功解析并预览该蓝图码（含涂色 {c.Paints.Count} 件）{hint}；可直接复制回剪贴板或导出。", false);
        }
        catch (Exception ex)
        {
            SetStatus("解析失败：" + ex.Message, true);
        }
    }

    /// <summary>Resolve a valid PWB9D code from import box text (pure code, surrounding prose, JSON or compact JSON).</summary>
    public string ResolveImportCode(out string hint)
    {
        hint = "";
        string raw = _txtImportCode.Text.Trim();
        if (raw.Length == 0) throw new InvalidOperationException("导入框为空，请粘贴蓝图码或点击「打开文件识别蓝图码」。");
        if (raw.StartsWith(Pwb9Codec.Prefix, StringComparison.Ordinal))
        {
            try { Pwb9Codec.DecodeCodeToJson(raw); return raw; }
            catch { /* fall through to extractor */ }
        }
        var list = BlueprintCodeExtractor.ExtractFromText(raw);
        if (list.Count == 0) throw new InvalidOperationException("框内文本中未找到 CRC32 校验通过的 PWB9D 蓝图码。");
        hint = list.Count > 1 ? $"（文本中识别到 {list.Count} 个码，已取第 1 个；可用上方下拉框切换）" : "";
        if (list.Count > 1) PopulateDetectedCodes(list);
        return list[0].Code;
    }

    public void OpenBlueprintFileDialog()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择包含蓝图码的文件（txt / json / 聊天记录等）",
            Filter = "文本与JSON文件 (*.txt;*.json;*.sbb;*.log)|*.txt;*.json;*.sbb;*.log|所有文件 (*.*)|*.*",
        };
        if (dlg.ShowDialog() == true) LoadBlueprintCodeFromFile(dlg.FileName);
    }

    public void LoadBlueprintCodeFromFile(string filePath)
    {
        try
        {
            var list = BlueprintCodeExtractor.ExtractFromFile(filePath);
            _detectedCodes = list;
            PopulateDetectedCodes(list);
            var first = list[0];
            _txtImportCode.Text = first.Code;
            // Immediately render preview without requiring extra click
            ShowImportedCompact(first.Compact, first.Code, $"来自文件 {Path.GetFileName(filePath)}");
            SetStatus(list.Count > 1
                ? $"已打开文件「{Path.GetFileName(filePath)}」，识别出 {list.Count} 个有效蓝图码，当前预览第 1 个；可点上方下拉框切换。"
                : $"已打开文件「{Path.GetFileName(filePath)}」，自动识别出 1 个有效蓝图码并完成预览（含涂色 {first.Compact.Paints.Count} 件）。", false);
        }
        catch (Exception ex)
        {
            SetStatus("文件识别失败：" + ex.Message, true);
        }
    }

    private void PopulateDetectedCodes(List<ExtractedCode> list)
    {
        _cbCodesUpdating = true;
        try
        {
            _cbDetectedCodes.Items.Clear();
            var tags = new List<string>();
            for (int i = 0; i < list.Count; i++)
            {
                _cbDetectedCodes.Items.Add($"码 {i + 1}：{list[i].Compact.Buildings.Count} 件，涂色 {list[i].Compact.Paints.Count} 件，码长 {list[i].Code.Length}（{list[i].SourceHint}）");
                tags.Add(i.ToString());
            }
            _cbDetectedCodes.Tag = tags.ToArray();
            _cbDetectedCodes.SelectedIndex = 0;
            _cbDetectedCodes.Visibility = list.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { _cbCodesUpdating = false; }
    }

    private void OnDetectedCodeSelected()
    {
        if (_cbCodesUpdating || _suppress) return;
        if (!int.TryParse(SelectedTag(_cbDetectedCodes), out int idx)) return;
        if (idx < 0 || idx >= _detectedCodes.Count) return;
        var item = _detectedCodes[idx];
        _txtImportCode.Text = item.Code;
        ShowImportedCompact(item.Compact, item.Code, item.SourceHint);
        SetStatus($"已切换到第 {idx + 1} 个蓝图码并完成预览（建筑 {item.Compact.Buildings.Count} 件，涂色 {item.Compact.Paints.Count} 件）。", false);
    }

    public void ExtractFromImportBoxText()
    {
        try
        {
            var list = BlueprintCodeExtractor.ExtractFromText(_txtImportCode.Text);
            if (list.Count == 0) throw new InvalidOperationException("框内未识别到有效的 PWB9D 蓝图码（或 compact JSON）。");
            _detectedCodes = list;
            PopulateDetectedCodes(list);
            _txtImportCode.Text = list[0].Code;
            ShowImportedCompact(list[0].Compact, list[0].Code, list[0].SourceHint);
            SetStatus(list.Count > 1
                ? $"从框内文本识别到 {list.Count} 个有效蓝图码，已预览第 1 个（可用上方下拉切换）。"
                : "从框内文本成功提取并预览蓝图码（已剔除多余说明文字）。", false);
        }
        catch (Exception ex) { SetStatus("提取失败：" + ex.Message, true); }
    }

    private void ShowImportedCompact(CompactData c, string code, string hint)
    {
        _currentCompact = c;
        _currentCode = code;
        _txtCodePreview.Text = code;
        _manualEdited = true;
        _extraItems.Clear();
        RefreshPartsList();
        _lblStats.ToolTip = string.Join(Environment.NewLine, BaseReview.Inspect(c));
        _lblStats.Text = $"已导入码解析成功：建筑件数 {c.Buildings.Count}，部件种类 {c.Types.Count}，连接数 {c.Connections.Count}，锚点序号 {c.Anchor}，涂色构件 {c.Paints.Count} 件，码长 {code.Length} 字符";
        UpdatePreviewOnly();
    }

    private void CopyImportedCode()
    {
        try
        {
            string code = ResolveImportCode(out _);
            if (SetClipboardSafe(code)) { _txtImportCode.Text = code; SetStatus("已将该蓝图码复制到剪贴板。", false); }
            else SetStatus("复制失败：剪贴板被占用，请稍后再试。", true);
        }
        catch (Exception ex) { SetStatus("复制失败：" + ex.Message, true); }
    }

    // ==================== Paint UI & actions ====================

    private void BuildPaintSection(StackPanel parent)
    {
        var box = new Border { Background = CardBg, CornerRadius = new CornerRadius(5), Padding = new Thickness(8), Margin = new Thickness(0, 8, 0, 4) };
        var sp = new StackPanel();
        sp.Children.Add(MakeLabel("官方组件涂色（v1.4.0 新功能）", true, TextMain));
        _chkPaintEnabled = MakeCheckBox("对当前蓝图应用下方配色方案（自动跳过不可涂组件）", _paintScheme.Enabled);
        _chkPaintEnabled.Checked += (_, _) => { _paintScheme.Enabled = true; if (!_changingSlot) ApplyPaintSchemeLive(); };
        _chkPaintEnabled.Unchecked += (_, _) => { _paintScheme.Enabled = false; ApplyPaintSchemeLive(); };
        sp.Children.Add(_chkPaintEnabled);

        _cbPaintSlot = MakeComboBox(("墙面颜色", "wall"), ("屋顶颜色", "roof"), ("地基颜色", "foundation"), ("楼梯颜色", "stairs"), ("围栏颜色", "fence"), ("收纳家具颜色", "storage"));
        _cbPaintSlot.SelectionChanged += (_, _) => { if (!_suppress) SyncHexFromSlot(); };
        sp.Children.Add(_cbPaintSlot);

        var swWrap = new WrapPanel { Margin = new Thickness(0, 3, 0, 3) };
        foreach (var (name, hex) in PaintHelper.PaletteSwatches)
        {
            int col24 = PaintHelper.ParseHexColor(hex);
            var b = new Button
            {
                Width = 25, Height = 22, Margin = new Thickness(0, 1, 3, 1), Padding = new Thickness(0),
                Background = new SolidColorBrush(PaintHelper.Color24ToColor(col24)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x62, 0x72)), BorderThickness = new Thickness(1),
                ToolTip = $"{name} #{hex}（点击涂到当前选中的颜色槽位）", Cursor = System.Windows.Input.Cursors.Hand,
            };
            b.Click += (_, _) => ApplySlot(col24);
            swWrap.Children.Add(b);
        }
        sp.Children.Add(swWrap);

        var hexRow = new StackPanel { Orientation = Orientation.Horizontal };
        hexRow.Children.Add(MakeLabel("HEX:", false, TextSub));
        _txtPaintHex = MakeTextBox("F5F5F2", 26);
        _txtPaintHex.Width = 88;
        _txtPaintHex.Margin = new Thickness(4, 4, 4, 3);
        hexRow.Children.Add(_txtPaintHex);
        hexRow.Children.Add(MakeSizedButton("应用此色到槽位", AccentBlue, () =>
        {
            try { ApplySlot(PaintHelper.ParseHexColor(_txtPaintHex.Text)); }
            catch (Exception ex) { SetStatus("颜色输入无效：" + ex.Message, true); }
        }, 125, 26));
        hexRow.Children.Add(MakeSizedButton("清空此槽", CardBg, () => ApplySlot(null), 85, 26));
        sp.Children.Add(hexRow);

        sp.Children.Add(MakeLabel("一键配色方案（仅涂官方可涂件）：", true, TextSub));
        var presetWrap = new WrapPanel();
        foreach (var (label, scheme) in PaintHelper.PresetSchemes)
        {
            var sCopy = scheme.Clone();
            string lbl = label;
            presetWrap.Children.Add(MakeSizedButton(lbl, CardBg, () => ApplyPresetPaint(sCopy), 108, 27));
        }
        sp.Children.Add(presetWrap);

        _lblPaintInfo = new TextBlock { Foreground = TextSub, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Text = "官方可涂范围：收纳 30 件 + 木/石/金属/玻璃/古石/科幻 6 套建造 121 件（和风与设施不可涂）。" };
        sp.Children.Add(_lblPaintInfo);
        box.Child = sp;
        parent.Children.Add(box);
        SyncHexFromSlot();
    }

    private bool _changingSlot;
    internal void ApplySlot(int? value)
    {
        string slot = SelectedTag(_cbPaintSlot);
        if (value.HasValue) SetSlotColor(_paintScheme, slot, value.Value);
        else ClearSlotColor(_paintScheme, slot);
        SyncHexFromSlot();
        if (value.HasValue)
        {
            _changingSlot = true;
            try { _chkPaintEnabled.IsChecked = true; }
            finally { _changingSlot = false; }
        }
        if (_currentCompact == null) return;
        var c = _currentCompact;
        var colors = new Dictionary<int,int>();
        foreach (var entry in c.Paints) colors[entry[0]] = entry[1];
        int matched = 0, changed = 0;
        for (int i=0; i<c.Buildings.Count; i++)
        {
            if (!PaintHelper.IsPaintableIndex(c,i+1)) continue;
            string group = PaintHelper.GroupOf(Catalog.Data.Items[c.Types[(int)c.Buildings[i][0]-1]]);
            if ((group == "other" ? "storage" : group) != slot) continue;
            matched++;
            if (value == null)
            {
                if (colors.Remove(i+1)) changed++;
            }
            else if (!colors.TryGetValue(i+1,out int old) || old != value.Value)
            {
                colors[i+1] = value.Value;
                changed++;
            }
        }
        if (changed > 0)
        {
            _undoPaint.Add(c.Paints);
            if (_undoPaint.Count>40) _undoPaint.RemoveAt(0);
            _redoPaint.Clear();
            CommitPaint(colors.OrderBy(pair=>pair.Key).Select(pair=>new[]{pair.Key,pair.Value}).ToList());
        }
        string label = value.HasValue ? PaintHelper.ToHex(value.Value) : "已清空";
        SetStatus($"槽位 {label}，匹配 {matched} 件可涂构件，更新 {changed} 件。",false);
    }

    private static void SetSlotColor(HousePaintScheme s, string slot, int col24)
    {
        switch (slot)
        {
            case "wall": s.WallColor24 = col24; break;
            case "roof": s.RoofColor24 = col24; break;
            case "foundation": s.FoundationColor24 = col24; break;
            case "stairs": s.StairsColor24 = col24; break;
            case "fence": s.FenceColor24 = col24; break;
            case "storage": s.StorageColor24 = col24; break;
        }
    }

    private static void ClearSlotColor(HousePaintScheme s, string slot)
    {
        switch (slot)
        {
            case "wall": s.WallColor24 = null; break;
            case "roof": s.RoofColor24 = null; break;
            case "foundation": s.FoundationColor24 = null; break;
            case "stairs": s.StairsColor24 = null; break;
            case "fence": s.FenceColor24 = null; break;
            case "storage": s.StorageColor24 = null; break;
        }
    }

    private int? GetSlotColor24(HousePaintScheme s, string slot) => slot switch
    {
        "wall" => s.WallColor24,
        "roof" => s.RoofColor24,
        "foundation" => s.FoundationColor24,
        "stairs" => s.StairsColor24,
        "fence" => s.FenceColor24,
        "storage" => s.StorageColor24,
        _ => s.WallColor24,
    };

    private void SyncHexFromSlot()
    {
        if (_txtPaintHex == null || _cbPaintSlot == null) return;
        var c = GetSlotColor24(_paintScheme, SelectedTag(_cbPaintSlot));
        _txtPaintHex.Text = c.HasValue ? PaintHelper.ToHex(c.Value)[1..] : "";
    }

    private void ApplyPresetPaint(HousePaintScheme scheme)
    {
        _paintScheme = scheme;
        _paintScheme.Enabled = true;
        if (_chkPaintEnabled != null) _chkPaintEnabled.IsChecked = true;
        SyncHexFromSlot();
        ApplyPaintSchemeLive();
    }

    private void ApplyPaintSchemeLive()
    {
        if (_currentCompact == null) return;
        if (!_manualEdited && _panelHouse.Visibility == Visibility.Visible)
        {
            Regenerate();
            SetStatus(_paintScheme.Enabled
                ? $"已应用配色方案，当前蓝图共涂色 {_currentCompact.Paints.Count} 件官方可涂组件。"
                : "已关闭涂色方案，蓝图恢复材质原色。", false);
        }
        else
        {
            var (p, sk) = PaintHelper.ApplyScheme(_currentCompact, _paintScheme);
            _manualEdited = true;
            RefreshFromCurrentCompact();
            SetStatus(_paintScheme.Enabled
                ? $"已给当前蓝图 {p} 件可涂色组件上色（跳过 {sk} 件官方不可涂组件）。"
                : "已清除当前方案范围内的涂色。", false);
        }
    }

    // ==================== Reference image panel ====================

    private void BuildReferencePanel(StackPanel parent)
    {
        parent.Children.Add(MakeLabel("参考图生成近似蓝图码（本地离线图像分析）", true, TextMain));
        parent.Children.Add(MakeLabel("支持两类图：① 房屋正面外观照片/渲染图（还原单栋配色、屋顶、层数）；② 俯视平面图/基地布局截图（重建多殿宇体块、庭院、水池与中轴红毯）。自动识别不准时可用下方「视角类型」手动指定。", false, TextSub));

        var thumbBorder = new Border { Background = new SolidColorBrush(Color.FromRgb(0x10, 0x16, 0x1F)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x35, 0x47, 0x5E)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 4, 0, 4), AllowDrop = true };
        _imgRefThumb = new Image { Height = 165, Stretch = Stretch.Uniform, ToolTip = "点击选择参考图片，或将图片文件拖到这里" };
        thumbBorder.Child = _imgRefThumb;
        thumbBorder.MouseLeftButtonDown += (_, _) => OpenReferenceDialog();
        thumbBorder.PreviewDragOver += (_, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
        thumbBorder.Drop += (_, e) =>
        {
            try
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                    LoadReferenceImageFromFile(files[0]);
            }
            catch (Exception ex) { SetStatus("参考图读取失败：" + ex.Message, true); }
        };
        parent.Children.Add(thumbBorder);

        _txtRefPath = MakeTextBox("尚未选择参考图（可点上方图框或下方按钮）", 28);
        _txtRefPath.IsReadOnly = true;
        parent.Children.Add(_txtRefPath);

        var btnRow = new WrapPanel();
        btnRow.Children.Add(MakeSizedButton("选择参考图片…", AccentBlue, OpenReferenceDialog, 130, 32));
        btnRow.Children.Add(MakeSizedButton("粘贴剪贴板图片", CardBg, PasteReferenceFromClipboard, 130, 32));
        btnRow.Children.Add(MakeSizedButton("示例图", CardBg, LoadBuiltInSampleReference, 90, 32));
        parent.Children.Add(btnRow);

        parent.Children.Add(MakeLabel("视角类型 · 环海截图可手动选择八庭堡拟合", false, TextSub));
        _cbRefViewMode = MakeComboBox(("自动识别（立面 / 平面 / 环海八庭堡）", "auto"), ("分层高度图（12×12 灰阶）", "heightmap"), ("环海八庭堡（截图拟合）", "sea_keep"), ("正面外观图（单栋房屋）", "elevation"), ("俯视平面布局图（多建筑/基地平面图）", "plan"));
        _cbRefViewMode.SelectionChanged += (_, _) => { if (_refBitmap != null) AnalyzeReferenceOnly(); };
        parent.Children.Add(_cbRefViewMode);
        AddRefSliderRow(parent, "层数覆盖（0=按图自动估算）", 0, 6, 0, out _sldRefFloors, out _lblRefFloors);
        AddRefSliderRow(parent, "面宽覆盖（海堡 7 小 / 8 中 / 10 大，0 自动）", 0, 26, 0, out _sldRefW, out _lblRefW);
        parent.Children.Add(MakeLabel("屋顶样式", false, TextSub));
        _cbRefRoof = MakeComboBox(("自动（按顶部轮廓识别）", "auto"), ("强制平顶", "flat"), ("强制金字塔尖顶", "pyramid"));
        parent.Children.Add(_cbRefRoof);
        _chkRefPaint = MakeCheckBox("把参考图墙面/屋顶颜色写入蓝图涂色（官方可涂件）", true);
        parent.Children.Add(_chkRefPaint);
        parent.Children.Add(MakeButton("校正平面网格", AccentBlue, EditReferenceGrid, 14, 36));
        _sldRefW.ValueChanged += (_, _) => _editedPlan = null;

        parent.Children.Add(MakeButton("① 分析参考图并生成近似蓝图", AccentGreen, () => { GenerateApproximateFromReference(); }, 14, 40));
        var btnRow2 = new WrapPanel();
        btnRow2.Children.Add(MakeSizedButton("② 生成并复制蓝图码", AccentBlue, () =>
        {
            if (GenerateApproximateFromReference()) CopyCurrentCode();
        }, 175, 34));
        btnRow2.Children.Add(MakeSizedButton("导出参考图对比 PNG", CardBg, ExportReferenceComparison, 165, 34));
        parent.Children.Add(btnRow2);

        _lblRefAnalysis = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xDC, 0xFF)), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4), Text = "提示：单张二维参考图只能近似还原外观配色、屋顶形态、开间层数比例，室内格局按标准房屋模板生成。" };
        parent.Children.Add(_lblRefAnalysis);

        var cmpBorder = new Border { Background = new SolidColorBrush(Color.FromRgb(0x10, 0x16, 0x1F)), CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 4, 0, 0) };
        _imgRefCompare = new Image { Height = 170, Stretch = Stretch.Uniform };
        cmpBorder.Child = _imgRefCompare;
        parent.Children.Add(cmpBorder);
    }

    private void AddRefSliderRow(StackPanel parent, string label, int min, int max, int val, out Slider sOut, out TextBlock lOut)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
        var topRow = new DockPanel { LastChildFill = true };
        var l = new TextBlock
        {
            Text = "当前：" + (val == 0 ? "自动" : val.ToString()),
            Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xDC, 0xFF)),
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 2, 0, 2),
        };
        DockPanel.SetDock(l, Dock.Right);
        topRow.Children.Add(l);
        var lbl = MakeLabel(label, true, TextMain);
        lbl.Margin = new Thickness(0, 2, 0, 2);
        topRow.Children.Add(lbl);
        var s = new Slider { Minimum = min, Maximum = max, Value = val, TickFrequency = 1, IsSnapToTickEnabled = true, Height = 22 };
        s.ValueChanged += (_, _) => l.Text = "当前：" + (((int)Math.Round(s.Value)) == 0 ? "自动" : ((int)Math.Round(s.Value)).ToString());
        sp.Children.Add(topRow);
        sp.Children.Add(s);
        parent.Children.Add(sp);
        sOut = s; lOut = l;
    }

    public void OpenReferenceDialog()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择建筑参考图片",
            Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|所有文件 (*.*)|*.*",
        };
        if (dlg.ShowDialog() == true) LoadReferenceImageFromFile(dlg.FileName);
    }

    public bool LoadReferenceImageFromFile(string path)
    {
        try
        {
            var bmp = ReferenceImageAnalyzer.LoadBitmapSource(path, 512);
            _refBitmap = bmp;
            _imgRefThumb.Source = bmp;
            _txtRefPath.Text = Path.GetFileName(path);
            AnalyzeReferenceOnly();
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("参考图加载失败：" + ex.Message, true);
            return false;
        }
    }

    public void PasteReferenceFromClipboard()
    {
        try
        {
            if (!Clipboard.ContainsImage()) { SetStatus("剪贴板里当前没有图片。", true); return; }
            var img = Clipboard.GetImage();
            _refBitmap = ReferenceImageAnalyzer.ResizeSource(img, 512);
            _imgRefThumb.Source = _refBitmap;
            _txtRefPath.Text = "剪贴板粘贴图片";
            AnalyzeReferenceOnly();
        }
        catch (Exception ex) { SetStatus("读取剪贴板图片失败：" + ex.Message, true); }
    }

    public void LoadBuiltInSampleReference()
    {
        // Built-in colorful cottage sample drawn procedurally so feature works offline out of the box
        _refBitmap = ReferenceImageAnalyzer.RenderSyntheticReference(
            Color.FromRgb(0xF2, 0xE4, 0xC9), Color.FromRgb(0xB8, 0x3B, 0x32), Color.FromRgb(0xA8, 0xD8, 0xB0), true, 2);
        _imgRefThumb.Source = _refBitmap;
        _txtRefPath.Text = "内置示例：奶油墙红尖顶小屋";
        AnalyzeReferenceOnly();
    }

    public void AnalyzeReferenceOnly()
    {
        if (_refBitmap == null) return;
        _editedPlan = null;
        _refAnalysis = null;
        try
        {
            _refAnalysis = ReferenceImageAnalyzer.Analyze(_refBitmap, SelectedTag(_cbRefViewMode), (int)_sldRefW.Value);
        }
        catch (Exception ex)
        {
            _lblRefAnalysis.Text = ex.Message;
            return;
        }
        _lblRefAnalysis.Text = _refAnalysis.SummaryText();
    }

    public bool GenerateApproximateFromReference()
    {
        try
        {
            if (_refBitmap == null)
            {
                SetStatus("请先选择、拖入或粘贴一张参考图（也可点「示例图」立即体验）。", true);
                return false;
            }
            string baseName = Path.GetFileName(_txtRefPath.Text);
            string ext = Path.GetExtension(baseName);
            if (!string.IsNullOrEmpty(ext)) baseName = baseName[..^ext.Length];
            if (string.IsNullOrWhiteSpace(baseName)) baseName = "参考图小屋";
            string name = string.Join("_", (baseName + "_近似").Split(Path.GetInvalidFileNameChars()));
            string roofSel = SelectedTag(_cbRefRoof);
            string viewSel = SelectedTag(_cbRefViewMode);
            var outcome = ReferenceImageAnalyzer.GenerateApproximate(_refBitmap, name,
                viewMode: viewSel,
                overrideFloors: (int)Math.Round(_sldRefFloors.Value),
                overrideW: (int)Math.Round(_sldRefW.Value),
                roofSel: roofSel,
                paint: _chkRefPaint.IsChecked == true, editedPlan: _editedPlan);
            var a = outcome.Analysis;
            var bp = outcome.Params;
            var res = outcome.Result;
            _refAnalysis = a;

            _params = bp;
            _currentCompact = res.Compact;
            _manualEdited = true; // keep reference result & paint intact when copying
            _extraItems.Clear();
            _rotation = 0;
            // Also load dimensions into house sliders so user can switch tab and fine-tune
            LoadParamsToControls(bp);
            _manualEdited = true;
            RefreshFromCurrentCompact();
            string sizeDesc = a.ViewMode == "sea_keep" ? $"环海八庭堡 · {res.FootprintW / 400} 格宽 · 主塔 {bp.Floors} 层" : a.ViewMode == "plan"
                ? $"{a.PlanWidth}×{a.PlanDepth} 格平面布局（墙高按 {bp.Floors} 层计算）"
                : $"{bp.W}×{bp.D} 格 × {bp.Floors} 层（层高 {bp.FloorHeightGrids} 格）";
            _lblRefAnalysis.Text = a.SummaryText() + $"\n实际生成：{sizeDesc}，{res.BuildingCount} 件构件，已写入涂色 {res.Compact.Paints.Count} 件。";
            UpdateReferenceComparisonImage();
            SwitchLeftMode(2);
            SetStatus($"已根据参考图生成近似蓝图（{sizeDesc}，涂色 {res.Compact.Paints.Count} 件）。点「② 生成并复制蓝图码」即可去游戏导入。", false);
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("参考图生成蓝图失败：" + ex.Message, true);
            return false;
        }
    }

    private DrawingImage BuildComparisonDrawing(int width = 1500, int height = 520)
    {
        var vis = new DrawingVisual();
        using (var dc = vis.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x1B, 0x26)), null, new Rect(0, 0, width, height));
            var font = new Typeface("Microsoft YaHei UI");
            bool isPlan = _refAnalysis?.ViewMode == "plan" && _refAnalysis.PlanBuilt != null;
            if (isPlan)
            {
                double cw = width / 3.0;
                dc.DrawText(new FormattedText("参考图", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, font, 20, Brushes.White, 1.0), new Point(24, 16));
                dc.DrawText(new FormattedText("重建俯视平面布局", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, font, 20, Brushes.White, 1.0), new Point(cw + 24, 16));
                dc.DrawText(new FormattedText("3D 轴测蓝图预览（已涂色）", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, font, 20, Brushes.White, 1.0), new Point(cw * 2 + 24, 16));
                if (_refBitmap != null)
                {
                    double s = Math.Min((cw - 48) / (double)_refBitmap.PixelWidth, (height - 100) / (double)_refBitmap.PixelHeight);
                    double rw = _refBitmap.PixelWidth * s, rh = _refBitmap.PixelHeight * s;
                    dc.DrawImage(_refBitmap, new Rect((cw - rw) / 2, 56 + (height - 100 - rh) / 2, rw, rh));
                }
                dc.DrawImage(PlanReconstructor.RenderPlanMap(_refAnalysis!, cw - 16, height - 50), new Rect(cw + 8, 50, cw - 16, height - 50));
                if (_currentCompact != null)
                {
                    var gd = PreviewRenderer.RenderDrawing(_currentCompact, _rotation, cw - 24, height - 90, 0, false);
                    dc.DrawImage(gd, new Rect(cw * 2 + 12, 55, cw - 24, height - 90));
                }
            }
            else
            {
                dc.DrawText(new FormattedText("参考图", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, font, 22, Brushes.White, 1.0), new Point(30, 16));
                dc.DrawText(new FormattedText("生成的近似 SBB 蓝图预览（已应用提取涂色）", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, font, 22, Brushes.White, 1.0), new Point(width / 2 + 20, 16));
                if (_refBitmap != null)
                {
                    double s = Math.Min((width / 2 - 60) / (double)_refBitmap.PixelWidth, (height - 90) / (double)_refBitmap.PixelHeight);
                    double rw = _refBitmap.PixelWidth * s, rh = _refBitmap.PixelHeight * s;
                    dc.DrawImage(_refBitmap, new Rect((width / 2 - rw) / 2, 60 + (height - 90 - rh) / 2, rw, rh));
                }
                if (_currentCompact != null)
                {
                    var gd = PreviewRenderer.RenderDrawing(_currentCompact, _rotation, width / 2 - 40, height - 90, 0, false);
                    dc.DrawImage(gd, new Rect(width / 2 + 20, 55, width / 2 - 40, height - 90));
                }
            }
        }
        var di = new DrawingImage(vis.Drawing);
        di.Freeze();
        return di;
    }

    private void UpdateReferenceComparisonImage()
    {
        if (_imgRefCompare == null) return;
        _imgRefCompare.Source = BuildComparisonDrawing(1500, 440);
    }

    private void ExportReferenceComparison()
    {
        if (_currentCompact == null || _refBitmap == null) { SetStatus("请先生成参考图近似蓝图后再导出对比图。", true); return; }
        var dlg = new SaveFileDialog { Title = "保存参考图对比图", Filter = "PNG 图片 (*.png)|*.png", FileName = "参考图与生成蓝图对比.png" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            int w = 1500, h = 520;
            var vis = new DrawingVisual();
            using (var dc = vis.RenderOpen()) dc.DrawImage(BuildComparisonDrawing(w, h), new Rect(0, 0, w, h));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(vis);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(dlg.FileName);
            enc.Save(fs);
            SetStatus("对比图已保存：" + dlg.FileName, false);
        }
        catch (Exception ex) { SetStatus("导出对比图失败：" + ex.Message, true); }
    }

    private void SetStatus(string text, bool isError)
    {
        _lblStatus.Text = text;
        _lblStatus.Foreground = isError ? new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8A)) : new SolidColorBrush(Color.FromRgb(0x7E, 0xE8, 0xB5));
    }
}












