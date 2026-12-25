using System.Windows.Media;

namespace SBBPromptStudioApp;

public static partial class ReferenceImageAnalyzer
{
    // Separate monochrome floor plans from rendered maps. Fill rooms only for sparse line art.
    private static bool[]? ExtractInk(Func<int, int, Color> pixel, int w, int h, double background, bool transparent)
    {
        var ink = new bool[w * h];
        int count = 0, chromatic = 0, midtones = 0;
        bool dark = !transparent && background < 100;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            Color c = pixel(x, y);
            if (c.A < 40) continue;
            if (Math.Abs(c.R - c.G) + Math.Abs(c.G - c.B) > 24) chromatic++;
            double l = (c.R + c.G + c.B) / 3.0;
            if (l > 65 && l < 195) midtones++;
            if (transparent || (dark ? l > background + 70 : l < background - 70))
            {
                ink[y * w + x] = true;
                count++;
            }
        }
        if (chromatic > ink.Length * .005 || midtones > ink.Length * .09 || count < 4)
            return null;
        if (count > ink.Length * .16) return ink;

        var outside = new bool[ink.Length];
        var queue = new Queue<int>();
        void Visit(int index)
        {
            if (outside[index] || ink[index]) return;
            outside[index] = true;
            queue.Enqueue(index);
        }
        for (int x = 0; x < w; x++)
        {
            Visit(x);
            Visit((h - 1) * w + x);
        }
        for (int y = 0; y < h; y++)
        {
            Visit(y * w);
            Visit(y * w + w - 1);
        }
        while (queue.TryDequeue(out int k))
        {
            if (k % w > 0) Visit(k - 1);
            if (k % w < w - 1) Visit(k + 1);
            if (k >= w) Visit(k - w);
            if (k + w < ink.Length) Visit(k + w);
        }
        for (int k = 0; k < ink.Length; k++) ink[k] = !outside[k];
        return ink;
    }

    internal static BuildResult BuildElevation(ReferenceAnalysisResult a, BuildParams bp)
    {
        if (a.Skyline == null) return Generator.Build(bp);
        var built = new bool[bp.W, bp.D];
        var extra = new int[bp.W, bp.D];
        var blank = new bool[bp.W, bp.D];
        int courses = bp.Floors * bp.FloorHeightGrids;
        for (int x = 0; x < bp.W; x++)
        {
            int start = x * a.Skyline.Length / bp.W;
            int end = Math.Max(start + 1, (x + 1) * a.Skyline.Length / bp.W);
            var sample = a.Skyline[start..end];
            Array.Sort(sample);
            int height = Math.Max(1, (int)Math.Round(courses * sample[sample.Length / 2]));
            for (int y = 0; y < bp.D; y++)
            {
                built[x, y] = true;
                extra[x, y] = height - courses;
            }
        }
        var result = PlanReconstructor.Build(bp.W, bp.D, built, blank, blank, bp.Material,
            bp.Floors, bp.FloorHeightGrids, bp.Roof, 0, 0, 0, 0, 0, extra);
        result.Compact.Paints.Clear();
        return result;
    }
}

