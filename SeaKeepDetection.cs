using System.Windows.Media;

namespace SBBPromptStudioApp;

public static partial class ReferenceImageAnalyzer
{
    private static ReferenceAnalysisResult? DetectSeaKeep(Func<int,int,Color> pixel, int w, int h,
        bool force, int widthOverride)
    {
        var masonry = new List<Color>();
        // Sample at a fixed maximum resolution to bound color sorting cost.
        int step = Math.Max(1, Math.Max(w,h) / 320);
        int samples = 0;
        var paths = new List<Color>();
        int[] rays = new int[8];
        int sea = 0, border = 0;
        for (int y = 0; y < h; y += step)
        for (int x = 0; x < w; x += step)
        {
            samples++;
            Color c = pixel(x,y);
            double dx = x / (double)w - .5, dy = y / (double)h - .42;
            if (Math.Abs(dx) > .46 || y < h * .04 || y > h * .96)
            {
                border++;
                if (c.B > c.R + 14 && c.R < 105) sea++;
            }
            if (c.R > 80 && c.R > c.G + 32 && c.R > c.B + 22)
            {
                double distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance < .17 || distance > .52) continue;
                double angle = Math.Atan2(dy, dx) * 4 / Math.PI;
                if (Math.Abs(angle - Math.Round(angle)) > .29) continue;
                rays[((int)Math.Round(angle) + 8) % 8]++;
                paths.Add(c);
            }
            else if (c.R > 85 && Math.Abs(c.R-c.G) < 26 && Math.Abs(c.B-c.R) < 42)
                masonry.Add(c);
        }
        int spokes = rays.Count(n => n > samples * .00015);
        if (!force && (sea < border * .5 || masonry.Count < samples*.28 || spokes < 5)) return null;
        masonry.Sort((a,b) => a.G.CompareTo(b.G));
        int Shade(double q, int fallback) => masonry.Count == 0 ? fallback :
            PaintHelper.ColorToColor24(masonry[(int)(masonry.Count*q)]);
        int accent = paths.Count == 0 ? 0xAF423D : PaintHelper.ColorToColor24(Color.FromRgb(
            (byte)paths.Average(c => c.R), (byte)paths.Average(c => c.G), (byte)paths.Average(c => c.B)));
        int width = widthOverride == 0 ? 8 : widthOverride < 8 ? 7 : widthOverride < 10 ? 8 : 10;
        var result = new ReferenceAnalysisResult {
            ViewMode = "sea_keep", WidthPx = w, HeightPx = h, SuggestedW = width, SuggestedD = 8,
            SuggestedFloors = 4, SuggestedFloorHeightGrids = 2, SuggestedRoof = "pyramid",
            WallColor24 = Shade(.22, 0x86839A), FoundationColor24 = Shade(.55, 0x9996A8),
            RoofColor24 = Shade(.78, 0xBBB8C5), AccentColor24 = accent
        };
        result.Notes.Add($"检测到 {spokes} 个红色放射方向。按八院模板估算塔高、桥宽和楼梯，未复原家具。");
        return result;
    }
}

