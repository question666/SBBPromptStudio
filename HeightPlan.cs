using System.Windows.Media;

namespace SBBPromptStudioApp;

public static partial class ReferenceImageAnalyzer
{
    // Explicit 12x12 height plans. Sample inside the cells to avoid grid-edge antialiasing.
    private static ReferenceAnalysisResult ReadHeightPlan(Func<int,int,Color> pixel, int w, int h)
    {
        const int size = 12;
        if (w != h || w < 120 || w % size != 0)
            throw new ArgumentException("层高图需为正方形，边长为 12 的倍数，建议 768×768。");
        int step = w / size;
        var built = new bool[size,size];
        var levels = new int[size,size];
        var cuts = new Dictionary<(int,int),int>();
        int peak = 0, count = 0;
        for (int x = 0; x < size; x++)
        for (int y = 0; y < size; y++)
        {
            int Sample(int dx, int dy)
            {
                var c = pixel(x*step + dx*step/4, (size-1-y)*step + dy*step/4);
                if (c.A < 40 || Math.Min(c.R, Math.Min(c.G,c.B)) > 237) return 0;
                int level = (int)Math.Round((256-c.R)/48.0);
                if (level < 1 || level > 5 || Math.Abs(c.R-(256-level*48)) > 10 ||
                    Math.Abs(c.R-c.G)>10 || Math.Abs(c.R-c.B)>10)
                    throw new ArgumentException($"第 {size-y} 行第 {x+1} 列颜色不符合层高图规范。");
                return level;
            }
            int[] corners = { Sample(1,2), Sample(2,1), Sample(3,2), Sample(2,3) };
            int level = corners.Max();
            if (level == 0) continue;
            if (corners.Count(v => v > 0) < 4)
            {
                // The two diagonal samples can land on either side of the rasterized line.
                var tips = corners;
                bool adjacent = (tips[0] > 0) != (tips[2] > 0);
                if (!adjacent || tips.Count(v => v > 0) != 2)
                    throw new ArgumentException("斜切格必须沿对角线分成两半。");
                cuts[(x,y)] = tips[0]>0 ? (tips[1]>0 ? 90 : 180) : (tips[1]>0 ? 0 : 270);
            }
            built[x,y] = true;
            levels[x,y] = level;
            peak = Math.Max(peak,level);
            count++;
        }
        if (count == cuts.Count) throw new ArgumentException("层高图至少需要一块完整地基。");
        return new ReferenceAnalysisResult
        {
            WidthPx=w, HeightPx=h, ViewMode="plan", TrimPlan=true, PlanBuilt=built,
            PlanWater=new bool[size,size], PlanAccent=new bool[size,size], PlanWidth=size, PlanDepth=size,
            SuggestedW=size, SuggestedD=size, SuggestedFloors=peak, SuggestedFloorHeightGrids=2,
            WallColor24=0xAEB7C4, FoundationColor24=0x767F88, RoofColor24=0x425970,
            Levels=levels, Cuts=cuts, FillRatio=count/144.0,
            Notes=new() { $"层高图 · {count} 格，含 {cuts.Count} 个斜切角，最高 {peak} 层" }
        };
    }
}
