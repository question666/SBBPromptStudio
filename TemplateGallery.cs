using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SBBPromptStudioApp;

public sealed partial class MainWindow
{
    private Button _galleryButton = null!;
    private readonly Dictionary<string, BuildParams> _galleryItems = new();

    private static string GalleryGroup(string key) => key switch
    {
        "shipyard" or "freight" or "prow" or "sea_keep" => "港湾",
        "windmill" or "forge" or "tea" or "hatchery" or "station" => "生产",
        "citadel" or "pagoda" or "lantern" or "arena" => "城堡",
        "observatory" or "butterfly" or "basilica" => "展馆",
        _ => "住宅"
    };

    private void OpenGallery()
    {
        var window = new Window { Title="选择建筑模板", Owner=this, Background=BgDark,
            Width=Math.Min(1040,SystemParameters.WorkArea.Width-30), Height=Math.Min(800,SystemParameters.WorkArea.Height-40),
            WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var root=new DockPanel { Margin=new Thickness(18) };
        window.Content=root;
        var header=new DockPanel();
        DockPanel.SetDock(header,Dock.Top);
        root.Children.Add(header);
        var search=MakeTextBox("");
        search.Width=205;
        search.ToolTip="输入模板名或分类";
        DockPanel.SetDock(search,Dock.Right);
        header.Children.Add(search);
        var searchLabel=MakeLabel("搜索名称或分类  ",false,TextSub);
        DockPanel.SetDock(searchLabel,Dock.Right);
        header.Children.Add(searchLabel);
        var title=MakeLabel("建筑图库",true,TextMain);
        title.FontSize=20;
        header.Children.Add(title);
        var tabs=new WrapPanel { Margin=new Thickness(0,8,0,10) };
        DockPanel.SetDock(tabs,Dock.Top);
        root.Children.Add(tabs);
        var cards=new WrapPanel();
        var scroll=new ScrollViewer {Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        root.Children.Add(scroll);
        string group="全部";
        var filters=new Dictionary<string,Button>();
        var tiles=new Dictionary<string,Button>();
        foreach(var (key,p) in _galleryItems.OrderByDescending(pair=>PlanTemplates.Presets.ContainsKey(pair.Key)))
        {
            var selected=key==_selectedStyle;
            var tile=MakeSizedButton("",selected?AccentBlue:CardBg,()=>
            {
                window.Close();
                _templateButtons[key].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            },226,206);
            var stack=new StackPanel();
            stack.Children.Add(new Image { Source=PlanTemplates.Image("Thumbnails",key),Width=210,Height=145,Stretch=Stretch.Uniform });
            stack.Children.Add(new TextBlock {Text=(selected?"✓  ":"")+p.Name,FontSize=15,Foreground=TextMain,Margin=new Thickness(4,3,0,2)});
            string dimensions=key=="sea_keep"?"八庭主塔":key=="arena"?p.W+"×"+p.D+" 格 · 看台":p.W+"×"+p.D+" 格";
            stack.Children.Add(new TextBlock {Text=$"{GalleryGroup(key)}   ·   {dimensions}   ·   {p.Floors} 层",
                Foreground=selected?TextMain:TextSub,Margin=new Thickness(4,0,0,0),FontSize=12});
            tile.Content=stack;
            tiles[key]=tile;
            cards.Children.Add(tile);
        }
        void Filter()
        {
            int count=0;
            foreach(var (key,tile) in tiles)
            {
                bool match=(group=="全部" || group==GalleryGroup(key) || group=="新八案" && PlanTemplates.Presets.ContainsKey(key))
                    && (_galleryItems[key].Name+GalleryGroup(key)+key).Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase);
                tile.Visibility=match?Visibility.Visible:Visibility.Collapsed;
                if(match) count++;
            }
            title.Text=count==0?"未找到模板，试试其他名称":$"建筑图库   {count} / {_galleryItems.Count}";
            foreach(var pair in filters) pair.Value.Background=pair.Key==group?AccentBlue:CardBg;
            scroll.ScrollToTop();
        }
        foreach(string label in new[]{"全部","新八案","住宅","城堡","港湾","生产","展馆"})
        {
            var tab=MakeSizedButton(label,CardBg,()=>{group=label; Filter();},80,30);
            filters.Add(label,tab);
            tabs.Children.Add(tab);
        }
        search.TextChanged+=(_,_)=>Filter();
        window.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape) window.Close();};
        Filter();
        window.ShowDialog();
    }
}
