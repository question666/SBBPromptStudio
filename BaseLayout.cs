using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SBBPromptStudioApp;

internal sealed class BaseLayout
{
    internal record Site(string Id, double X, double Y, double Z, int Index);
    internal record Placement(Site Site, int Width, int Depth, string Label, Brush Color);
    internal readonly List<Site> Ground = new(), Boxes = new();
    internal readonly List<Placement> Layout = new();
    internal readonly List<string> Summary = new();
    internal readonly double Radius;
    internal readonly bool Virtual;
    internal readonly CompactData Result;
    internal int Added;
    internal static readonly string[] Lines = { "Factory_Hard_02", "SphereFactory_Black_02", "WeaponFactory_Dirty_02" };

    internal bool Covered(double x, double y) =>
        Boxes.Any(b => Math.Pow(x-b.X,2) + Math.Pow(y-b.Y,2) <= Radius*Radius);

    internal static readonly (string Id, string Label, int Size)[] Equipment =
    {
        ("CopperPit", "金属采矿场", 3),
        ("FarmBlockV2_Berries", "野莓园", 2),
        ("Factory_Hard_01", "优质作业台", 1),
        ("BaseCampWorkHard", "监控台", 1),
        ("CoolerPalFoodBox", "低温保鲜饲料箱", 1),
        ("Shelf01_Stone", "书架", 1),
        ("Bench_Wood", "木制长椅", 1),
        ("Plant04_Plant", "盆栽", 1)
    };

    internal BaseLayout(CompactData source, int meters, bool terminal, bool[] lines, int beds, int spas,
        HashSet<string>? equipment = null)
    {
        Radius = meters * 100;
        Result = Pwb9Codec.JsonToCompact(Pwb9Codec.CompactToJson(source));
        // Keep editor catalog IDs until the final export applies game-specific casing.
        for (int i = 0; i < source.Types.Count; i++) Result.Types[i] = source.Types[i];
        var parts = source.Buildings.Select((r,i) => new Site(source.Types[(int)r[0]-1],r[1],r[2],r[3],i+1)).ToList();
        string Role(Site p) => Catalog.Data.Items.TryGetValue(p.Id, out var item) ? item.Role : "";
        var bases = parts.Where(p => Role(p) is "foundation" or "triangle_foundation").ToList();
        if (bases.Count == 0) throw new InvalidOperationException("请先生成含地基的蓝图。");
        double z = bases.Min(p => p.Z);
        Ground.AddRange(bases.Where(p => Math.Abs(p.Z-z)<1));
        double midX = (Ground.Min(p=>p.X)+Ground.Max(p=>p.X))/2;
        double midY = (Ground.Min(p=>p.Y)+Ground.Max(p=>p.Y))/2;
        var grid = Ground.Where(p=>Role(p)=="foundation").DistinctBy(p=>(p.X,p.Y)).ToDictionary(p=>(p.X,p.Y));
        var available = grid.Keys.ToHashSet();
        Boxes.AddRange(parts.Where(p => Role(p)=="palbox"));
        foreach (var p in parts)
        {
            string role = Role(p);
            if (role is "foundation" or "triangle_foundation" || p.Z < z-50 || p.Z >= z+650) continue;
            if (role is "wall" or "window_wall" or "fence" or "pillar") continue;
            var size = BlueprintEditor.Footprint(p.Id);
            var existing = Equipment.FirstOrDefault(item => item.Id == p.Id);
            double margin = role is "stairs" or "door_wall" or "palbox" ? 410 : Math.Max(size.hx,size.hy)+190;
            if (existing.Size > 1) margin = existing.Size * 200 + 190;
            if (Lines.Contains(p.Id,StringComparer.OrdinalIgnoreCase)) margin=590;
            if (p.Id.Equals("Spa",StringComparison.OrdinalIgnoreCase)) margin=390;
            available.RemoveWhere(k => Math.Abs(k.X-p.X)<margin && Math.Abs(k.Y-p.Y)<margin);
            if (role != "palbox") Layout.Add(new(p,1,1,"",Brushes.SlateGray));
        }
        void Add(Site support, string id, double x, double y)
        {
            int index = BlueprintEditor.AddItem(Result,id,x,y,z);
            Result.Connections.Add(new object[]{support.Index,index,1,"254","254"});
            Result.Connections.Add(new object[]{index,support.Index,1,"254","254"});
            Added++;
        }
        if (Boxes.Count == 0)
        {
            var center = grid.Values.Where(p=>available.Contains((p.X,p.Y)))
                .OrderBy(p=>Math.Pow(p.X-midX,2)+Math.Pow(p.Y-midY,2)).FirstOrDefault();
            Virtual = !terminal || center == null;
            if (!Virtual)
            {
                Add(center!, "PalBoxV2",center!.X,center.Y);
                Boxes.Add(center);
                available.RemoveWhere(k=>Math.Abs(k.X-center.X)<=400 && Math.Abs(k.Y-center.Y)<=400);
            }
            else Boxes.Add(new("虚拟中心",midX,midY,z,0));
        }
        var axis = grid.Values.OrderBy(p=>Math.Abs(p.X-midX)).FirstOrDefault();
        available.RemoveWhere(k=> k.X==axis?.X || !Covered(k.X,k.Y));
        var walls = parts.Where(p=>p.Z>=z && p.Z<z+650 &&
            Role(p) is "wall" or "window_wall" or "door_wall" or "wall_gate" or "diagonal_wall" or "pillar" or "fence" or "diagonal_fence").ToList();
        var productionCenters = parts.Where(p=>Lines.Contains(p.Id,StringComparer.OrdinalIgnoreCase)).ToList();
        bool Clear(Site site, int w, int d, bool large)
        {
            double cx=site.X+200*(w-1), cy=site.Y+200*(d-1);
            // One extra foundation of wall clearance, including the outside edges of the footprint.
            if (large && walls.Any(p=>Math.Abs(p.X-cx)<200*w+400 && Math.Abs(p.Y-cy)<200*d+400))
                return false;
            for(int i=0;i<w;i++)
            for(int j=0;j<d;j++)
            {
                double x=site.X+400*i, y=site.Y+400*j;
                if (!available.Contains((x,y))) return false;
                if (walls.Any(p=>Math.Abs(p.X-x)<=201 && Math.Abs(p.Y-y)<=201
                    && Math.Abs(p.X-(site.X+200*(w-1)))<200*w-1
                    && Math.Abs(p.Y-(site.Y+200*(d-1)))<200*d-1)) return false;
            }
            return true;
        }
        void Fill(string id, string label, int target, int w, int d, bool production, Brush color)
        {
            if (target==0) return;
            int have = parts.Count(p=>p.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
            while (have<target)
            {
                var candidates = grid.Values.Where(p=>available.Contains((p.X,p.Y)))
                    .OrderByDescending(p=>production && productionCenters.Count>0
                        ? productionCenters.Min(q=>Math.Pow(p.X+400-q.X,2)+Math.Pow(p.Y+400-q.Y,2)) : 0)
                    .ThenBy(p=>production ? p.X : -p.X).ThenByDescending(p=>p.Y).ToList();
                var origin = candidates.FirstOrDefault(p=>Clear(p,w,d,production || id=="Spa"));
                if (origin == null && production && equipment != null)
                    origin = candidates.FirstOrDefault(p => Clear(p, w, d, false));
                if (origin==null) break;
                double x=origin.X+200*(w-1), y=origin.Y+200*(d-1);
                available.RemoveWhere(k=>Math.Abs(k.X-x)<200*w && Math.Abs(k.Y-y)<200*d);
                var support=grid.GetValueOrDefault((x,y)) ?? origin;
                Add(support,id,x,y);
                if (production) productionCenters.Add(new Site(id,x,y,z,Result.Buildings.Count));
                Layout.Add(new(new(id,x,y,z,Result.Buildings.Count),w,d,label,color));
                have++;
            }
            Summary.Add($"{label} {have}/{target}");
        }
        string[] labels = { "作业", "制球", "武器" };
        for(int i=0;i<Lines.Length;i++)
            if(lines[i]) Fill(Lines[i],labels[i],1,3,3,true,Brushes.Orange);
        if (equipment != null)
        {
            foreach (var item in Equipment)
                if (equipment.Contains(item.Id))
                    Fill(item.Id, item.Label, 1, item.Size, item.Size, false, Brushes.LightGreen);
        }
        Fill("Spa","温泉",spas,2,2,false,Brushes.Turquoise);
        Fill("MedicalPalBed_03","床",beds,1,1,false,Brushes.Plum);
    }
}

public sealed partial class MainWindow
{
    private void OpenLayout()
    {
        var source = _currentCompact;
        if (source == null) return;
        var dialog = new Window { Owner=this, Title="基地规划 · 终端覆盖与首层分区", Background=BgDark,
            Width=940, Height=690, MinWidth=760, MinHeight=540, WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var root = new DockPanel { Margin=new Thickness(16) };
        var panel = new StackPanel { Width=250, Margin=new Thickness(16,0,0,0) };
        DockPanel.SetDock(panel,Dock.Right);
        root.Children.Add(panel);
        var map = new Canvas { Width=600, Height=600, Background=PanelBg };
        root.Children.Add(new Viewbox { Child=map });
        dialog.Content=root;
        TextBlock Label(string text)
        {
            var label=new TextBlock { Text=text, Foreground=TextMain, TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(0,5,0,5), FontSize=14 };
            panel.Children.Add(label);
            return label;
        }
        CheckBox Toggle(string title, bool value)
        {
            var box=new CheckBox { Content=title, IsChecked=value, Foreground=TextMain, Margin=new Thickness(0,4,0,4) };
            panel.Children.Add(box);
            return box;
        }
        Slider Count(string title,int value,int min,int max)
        {
            var caption=Label(title+" "+value);
            var slider=new Slider { Minimum=min, Maximum=max, Value=value, TickFrequency=1, IsSnapToTickEnabled=true };
            slider.ValueChanged+=(_,_)=>caption.Text=title+" "+(int)slider.Value;
            panel.Children.Add(slider);
            return slider;
        }
        var radius=Count("终端覆盖半径（米）",35,5,100);
        var terminal=Toggle("缺少终端时自动添加",false);
        Label("生产区 · 每条 3×3 格，离墙 1 格");
        var lines=new[]{Toggle("作业流水线",true),Toggle("帕鲁球流水线",true),Toggle("武器流水线",true)};
        var beds=Count("松软帕鲁床 · 紫色",8,0,40);
        var spas=Count("温泉 · 青色",1,0,6);
        var status=Label("");
        Label("红色为圈外地基，灰色为已有设施或障碍。按地基中心估算，预留中间一列通道。数量为已有及新增合计 / 目标。");
        BaseLayout? plan=null;
        var apply=MakeButton("应用到当前蓝图",AccentGreen,()=>
        {
            if (plan==null || plan.Added==0) return;
            var validation=Generator.Validate(plan.Result);
            if (!validation.Ok) { status.Text=validation.Error; return; }
            _currentCompact=plan.Result;
            _manualEdited=true;
            RefreshFromCurrentCompact();
            SetStatus($"已加入 {plan.Added} 件设施，可生成并复制蓝图码。",false);
            dialog.Close();
        },14,36);
        panel.Children.Add(apply);
        panel.Children.Add(MakeButton("取消",CardBg,dialog.Close,14,32));
        void Draw()
        {
            map.Children.Clear();
            apply.IsEnabled=false;
            try
            {
                plan=new BaseLayout(source,(int)radius.Value,terminal.IsChecked==true,
                    lines.Select(b=>b.IsChecked==true).ToArray(),(int)beds.Value,(int)spas.Value);
                int covered=plan.Ground.Count(p=>plan.Covered(p.X,p.Y));
                status.Text=(plan.Virtual ? "虚拟中心" : $"终端 {plan.Boxes.Count} 台")+
                    $" · 覆盖 {covered}/{plan.Ground.Count} 格\n"+string.Join("  ",plan.Summary)+
                    $"\n预计新增 {plan.Added} 件";
                double left=Math.Min(plan.Ground.Min(p=>p.X)-200,plan.Boxes.Min(p=>p.X)-plan.Radius);
                double right=Math.Max(plan.Ground.Max(p=>p.X)+200,plan.Boxes.Max(p=>p.X)+plan.Radius);
                double bottom=Math.Min(plan.Ground.Min(p=>p.Y)-200,plan.Boxes.Min(p=>p.Y)-plan.Radius);
                double top=Math.Max(plan.Ground.Max(p=>p.Y)+200,plan.Boxes.Max(p=>p.Y)+plan.Radius);
                double scale=560/Math.Max(right-left,top-bottom);
                void Put(FrameworkElement element,double x,double y)
                {
                    Canvas.SetLeft(element,300+(x-(left+right)/2)*scale-element.Width/2);
                    Canvas.SetTop(element,300-(y-(top+bottom)/2)*scale-element.Height/2);
                    map.Children.Add(element);
                }
                foreach(var p in plan.Ground)
                    Put(new Rectangle { Width=390*scale,Height=390*scale,Fill=plan.Covered(p.X,p.Y)?AccentBlue:Brushes.IndianRed },p.X,p.Y);
                foreach(var item in plan.Layout)
                {
                    var p=item.Site;
                    Put(new Border { Width=(400*item.Width-45)*scale, Height=(400*item.Depth-45)*scale,
                        Background=item.Color, ToolTip=p.Id, Child=new TextBlock { Text=item.Label,
                        FontSize=Math.Min(14,280*scale), HorizontalAlignment=HorizontalAlignment.Center,
                        VerticalAlignment=VerticalAlignment.Center } },p.X,p.Y);
                }
                foreach(var p in plan.Boxes)
                {
                    Put(new Ellipse {Width=2*plan.Radius*scale,Height=2*plan.Radius*scale,Stroke=Brushes.Aquamarine,
                        StrokeThickness=2, IsHitTestVisible=false},p.X,p.Y);
                    Put(new Ellipse {Width=14,Height=14,Fill=plan.Virtual?Brushes.White:Brushes.Gold,
                        ToolTip=plan.Virtual?"虚拟中心":"帕鲁终端"},p.X,p.Y);
                }
                apply.IsEnabled=plan.Added>0;
            }
            catch(Exception ex) { status.Text=ex.Message; }
        }
        foreach(var box in lines.Append(terminal)) box.Click+=(_,_)=>Draw();
        foreach(var slider in new[]{radius,beds,spas}) slider.ValueChanged+=(_,_)=>Draw();
        Draw();
        dialog.ShowDialog();
    }
}
