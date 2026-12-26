using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SBBPromptStudioApp;

public sealed partial class MainWindow
{
    private ReferenceAnalysisResult? _editedPlan;

    private void EditReferenceGrid()
    {
        if (SelectedTag(_cbRefViewMode) == "heightmap")
        {
            SetStatus("分层高度图请直接修改原图的灰阶后重新加载。", true);
            return;
        }
        if (_refBitmap == null) { SetStatus("请先载入平面图。", true); return; }
        try
        {
            var plan = ReferenceImageAnalyzer.Analyze(_refBitmap, "plan", (int)_sldRefW.Value, allowEmpty: true);
            var previous = _editedPlan ?? plan;
            int w = plan.PlanWidth, d = plan.PlanDepth;
            var dialog = new Window
            {
                Owner = this, Title = $"校正平面 · {w} × {d}", Background = CardBg,
                Width = Math.Min(960, SystemParameters.WorkArea.Width * .9),
                Height = Math.Min(820, SystemParameters.WorkArea.Height * .9),
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var root = new DockPanel { Margin = new Thickness(16) };
            dialog.Content = root;
            var tools = new WrapPanel();
            DockPanel.SetDock(tools, Dock.Top);
            root.Children.Add(tools);
            var brush = MakeComboBox(("建筑", "building"), ("空地", "empty"), ("水池铺色", "water"), ("红毯铺色", "accent"));
            brush.Width = 132;
            tools.Children.Add(brush);
            var trim = MakeCheckBox("省去空地地基", previous.TrimPlan);
            tools.Children.Add(trim);
            var grid = new UniformGrid { Columns = w, Rows = d, Opacity = .63 };
            var layers = new Grid { Width = w * 36, Height = d * 36 };
            layers.Children.Add(new Image { Source = _refBitmap, Stretch = Stretch.Fill });
            layers.Children.Add(grid);
            var colors = new Brush[] { Brushes.Transparent, Brushes.Goldenrod, Brushes.DeepSkyBlue, Brushes.Crimson };
            var state = new int[w, d];
            var cells = new Border[w, d];
            void Set(int x, int y, int value)
            {
                state[x,y] = value;
                cells[x,y].Background = colors[value];
            }
            void Reset(ReferenceAnalysisResult source)
            {
                for (int x = 0; x < w; x++)
                for (int y = 0; y < d; y++)
                    Set(x, y, source.PlanBuilt![x,y] ? 1 : source.PlanWater![x,y] ? 2 : source.PlanAccent![x,y] ? 3 : 0);
            }
            for (int row = 0; row < d; row++)
            for (int col = 0; col < w; col++)
            {
                int x = col, y = d - row - 1;
                var tile = new Border { BorderBrush = Brushes.SlateGray, BorderThickness = new Thickness(.7) };
                cells[x,y] = tile;
                grid.Children.Add(tile);
                void Paint(MouseEventArgs e)
                {
                    if (e.RightButton == MouseButtonState.Pressed) Set(x,y,0);
                    else if (e.LeftButton == MouseButtonState.Pressed)
                        Set(x,y, SelectedTag(brush) switch { "building" => 1, "water" => 2, "accent" => 3, _ => 0 });
                }
                tile.MouseDown += (_, e) => Paint(e);
                tile.MouseEnter += (_, e) => Paint(e);
            }
            Reset(previous);
            tools.Children.Add(MakeSizedButton("恢复识别", CardBg, () => Reset(plan), 100, 34));
            tools.Children.Add(MakeSizedButton("应用并生成", AccentGreen, () =>
            {
                if (!state.Cast<int>().Contains(1))
                {
                    MessageBox.Show(dialog, "请至少保留一格建筑。");
                    return;
                }
                for (int x = 0; x < w; x++)
                for (int y = 0; y < d; y++)
                {
                    plan.PlanBuilt![x,y] = state[x,y] == 1;
                    plan.PlanWater![x,y] = state[x,y] == 2;
                    plan.PlanAccent![x,y] = state[x,y] == 3;
                }
                plan.TrimPlan = trim.IsChecked == true;
                plan.Notes.Clear();
                plan.Notes.Add($"已手动校正，建筑 {state.Cast<int>().Count(v => v == 1)} 格。");
                dialog.DialogResult = true;
            }, 120, 34));
            var help = MakeLabel("左键拖动涂格，右键擦除。金色为建筑。更换图片、视角或面宽后会重新识别。", false, TextSub);
            DockPanel.SetDock(help, Dock.Bottom);
            root.Children.Add(help);
            root.Children.Add(new Viewbox { Child = layers });
            if (dialog.ShowDialog() != true) return;
            SelectTag(_cbRefViewMode, "plan");
            _editedPlan = plan;
            GenerateApproximateFromReference();
        }
        catch (Exception ex) { SetStatus("平面校正失败：" + ex.Message, true); }
    }
}

