using System.Windows.Media.Imaging;

namespace SBBPromptStudioApp;

internal static class PlanTemplates
{
    internal static readonly Dictionary<string,BuildParams> Presets = new();
    static PlanTemplates()
    {
        void Add(string key,string name,int floors)
        {
            Presets[key] = new BuildParams { Name=name, Style=key, W=12, D=12, Floors=floors,
                FloorHeightGrids=2, Material=key switch { "observatory" or "freight"=>"sf", "tea" or "forge"=>"ancient", "onsen"=>"glass", _=>"stone" }, Stairs=false };
        }
        Add("shipyard","潮汐船厂",4);
        Add("tea","云脊茶园",4);
        Add("windmill","风车工坊",5);
        Add("observatory","月蚀天文台",4);
        Add("forge","熔炉峡谷",5);
        Add("onsen","白鹭温泉旅馆",4);
        Add("freight","星锚货运港",4);
        Add("hatchery","蜂巢育种院",4);
    }

    internal static BitmapImage? Image(string folder,string key)
    {
        using var stream=typeof(PlanTemplates).Assembly.GetManifestResourceStream($"SBBPromptStudioApp.{folder}.{key}.png");
        if (stream==null) return null;
        var bitmap=new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption=BitmapCacheOption.OnLoad;
        bitmap.StreamSource=stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    internal static BuildResult Build(BuildParams p)
    {
        var image=Image("Plans",p.Style) ?? throw new InvalidOperationException("缺少内置高度图 "+p.Style);
        var options=new Dictionary<string,object>
        {
            ["material"]=p.Material, ["floor_height_grids"]=p.FloorHeightGrids,
            ["windows"]=p.Windows, ["stairs"]=p.Stairs
        };
        return ReferenceImageAnalyzer.GenerateApproximate(image,p.Name,"heightmap",p.Floors,
            roofSel:p.Roof,paint:false,overrides:options).Result;
    }
}
