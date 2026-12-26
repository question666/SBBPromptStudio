using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SBBPromptStudioApp;

public sealed class ReferenceAnalysisResult
{
    public int WidthPx { get; set; }
    public int HeightPx { get; set; }
    public double FillRatio { get; set; }
    public double PeakRiseRatio { get; set; }
    public double BodyAspect { get; set; }

    public int WallColor24 { get; set; }
    public int RoofColor24 { get; set; }
    public int FoundationColor24 { get; set; }

    public string SuggestedMaterial { get; set; } = "stone";
    public string SuggestedRoof { get; set; } = "flat";
    public int SuggestedW { get; set; } = 4;
    public int SuggestedD { get; set; } = 3;
    public int SuggestedFloors { get; set; } = 1;
    public int SuggestedFloorHeightGrids { get; set; } = 1;
    public List<string> Notes { get; set; } = new();

    /// <summary>"elevation" (single-house front view) or "plan" (top-down plan / base layout).</summary>
    public string ViewMode { get; set; } = "elevation";
    public int? AccentColor24 { get; set; }
    public int? WaterColor24 { get; set; }
    internal string? SuggestedStyle { get; set; }
    internal double[]? Skyline { get; set; }
    internal int[,]? Levels { get; set; }
    internal Dictionary<(int,int),int>? Cuts { get; set; }
    public bool TrimPlan { get; set; }
    public int PlanWidth { get; set; }
    public int PlanDepth { get; set; }
    /// <summary>World-oriented grids [i, j] where j=0 is front (-Y) and j=depth-1 is back (+Y).</summary>
    public bool[,]? PlanBuilt { get; set; }
    public bool[,]? PlanWater { get; set; }
    public bool[,]? PlanAccent { get; set; }

    public string SummaryText()
    {
        if (ViewMode == "sea_keep")
            return "环海八庭堡 · 截图配色与模板拟合\n" + string.Join("\n", Notes);
        string matZh = SuggestedMaterial switch
        {
            "wood" => "木材", "metal" => "金属", "glass" => "玻璃", "ancient" => "古石", "sf" => "简约/科幻", _ => "石材"
        };
        if (ViewMode == "plan")
        {
            string extra = "";
            if (WaterColor24.HasValue) extra += $"  ·  水池 {PaintHelper.ToHex(WaterColor24.Value)}";
            if (AccentColor24.HasValue) extra += $"  ·  红毯 {PaintHelper.ToHex(AccentColor24.Value)}";
            return string.Join("\n", new[]
            {
                "视角识别：俯视平面 / 基地布局图（重建多殿宇体块 + 内庭院 + 水池 + 中轴红毯）",
                $"提取配色：墙面 {PaintHelper.ToHex(WallColor24)}  ·  屋顶 {PaintHelper.ToHex(RoofColor24)}  ·  铺装 {PaintHelper.ToHex(FoundationColor24)}{extra}",
                $"平面网格：{PlanWidth} 宽 × {PlanDepth} 深 格（约 {PlanWidth * 4}m × {PlanDepth * 4}m）；层高 {SuggestedFloorHeightGrids} 格墙",
                $"材质套件：{matZh}（构件全部官方可涂色；面宽覆盖可调平面总宽，层数覆盖调墙体高度）",
            }) + (Notes.Count > 0 ? "\n" + string.Join("\n", Notes) : "");
        }
        string roofZh = SuggestedRoof == "pyramid" ? "尖顶（顶部轮廓中间高两边低）" : "平顶（顶部轮廓较平缓）";
        return string.Join("\n", new[]
        {
            $"提取配色：墙面 {PaintHelper.ToHex(WallColor24)}  ·  屋顶 {PaintHelper.ToHex(RoofColor24)}  ·  地基 {PaintHelper.ToHex(FoundationColor24)}",
            $"轮廓判断：{roofZh}（顶部隆起比 {PeakRiseRatio:F2}）",
            $"尺寸建议：{SuggestedW} 宽 × {SuggestedD} 深 × {SuggestedFloors} 层（默认层高 {SuggestedFloorHeightGrids} 格={SuggestedFloorHeightGrids * 3.25:0.##}m，与房屋模板默认层高一致）",
            $"材质套件：{matZh}（官方支持涂色材质，墙面/屋顶颜色可 100% 写入蓝图涂色字段）",
        }) + (Notes.Count > 0 ? "\n" + string.Join("\n", Notes) : "");
    }

    public BuildParams ToBuildParams(string name, int overrideFloors = 0, int overrideW = 0, bool forcePyramid = false, bool forceFlat = false)
    {
        if (ViewMode == "plan")
        {
            return BuildParams.Normalize(new BuildParams
            {
                Name = name,
                W = PlanWidth,
                D = PlanDepth,
                Floors = overrideFloors > 0 ? overrideFloors : SuggestedFloors,
                FloorHeightGrids = SuggestedFloorHeightGrids,
                Stairs = false,
                Material = SuggestedMaterial,
                Roof = forcePyramid ? "pyramid" : "flat",
                Windows = true,
                FenceTerrace = false,
                Palbox = false,
                Anchor = "front_left",
            });
        }
        return BuildParams.Normalize(new BuildParams
        {
            Name = name,
            W = overrideW > 0 ? overrideW : SuggestedW,
            D = overrideW > 0 ? Math.Max(2, SuggestedD) : SuggestedD,
            Floors = overrideFloors > 0 ? overrideFloors : SuggestedFloors,
            FloorHeightGrids = SuggestedFloorHeightGrids,
            Stairs = true,
            Material = SuggestedMaterial,
            Roof = forcePyramid ? "pyramid" : (forceFlat ? "flat" : SuggestedRoof),
            Windows = true,
            FenceTerrace = false,
            Palbox = false,
            Anchor = "front_left",
        });
    }

    internal ReferenceAnalysisResult CopyForGeneration() => (ReferenceAnalysisResult)MemberwiseClone();

    public HousePaintScheme ToPaintScheme()
    {
        return new HousePaintScheme
        {
            Enabled = true,
            WallColor24 = WallColor24,
            RoofColor24 = RoofColor24,
            FoundationColor24 = FoundationColor24,
        };
    }
}

public static partial class ReferenceImageAnalyzer
{
    public static BitmapSource LoadBitmapSource(string path, int maxDim = 256)
    {
        var decoder = BitmapDecoder.Create(new Uri(Path.GetFullPath(path)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource frame = decoder.Frames[0];
        return ResizeSource(frame, maxDim);
    }

    public static BitmapSource ResizeSource(BitmapSource src, int maxDim = 256)
    {
        if (maxDim >= 120 && src.PixelWidth == src.PixelHeight && src.PixelWidth % 12 == 0)
            maxDim -= maxDim % 12;
        double scale = Math.Min(1.0, maxDim / (double)Math.Max(src.PixelWidth, src.PixelHeight));
        BitmapSource resized = scale < 1.0
            ? new TransformedBitmap(src, new ScaleTransform(scale, scale))
            : src;
        if (resized.Format != PixelFormats.Bgra32)
            resized = new FormatConvertedBitmap(resized, PixelFormats.Bgra32, null, 0);
        resized.Freeze();
        return resized;
    }

    /// <summary>
    /// Unified pipeline shared by the UI, selftest and --refbatch so results cannot diverge.
    /// </summary>
    public static (ReferenceAnalysisResult Analysis, BuildResult Result, BuildParams Params) GenerateApproximate(
        BitmapSource image, string name, string viewMode = "auto", int overrideFloors = 0, int overrideW = 0,
        string roofSel = "auto", bool paint = true, ReferenceAnalysisResult? editedPlan = null, string? prompt = null, Dictionary<string, object>? overrides = null)
    {
        var a = editedPlan?.CopyForGeneration() ?? Analyze(image, viewMode, overrideW);
        var colors = PaintHelper.ParsePrompt(prompt);
        if (colors.TryGetValue("wall_color24", out var wall)) a.WallColor24 = Convert.ToInt32(wall);
        if (colors.TryGetValue("roof_color24", out var roof)) a.RoofColor24 = Convert.ToInt32(roof);
        if (colors.TryGetValue("foundation_color24", out var foundation)) a.FoundationColor24 = Convert.ToInt32(foundation);
        var bp = a.ToBuildParams(name, overrideFloors, overrideW, roofSel == "pyramid", roofSel == "flat");
        BuildResult res;
        var hints = BuildParams.ParsePrompt(prompt);
        if (overrides != null)
            foreach (var pair in overrides) hints[pair.Key] = pair.Value;
        if (a.SuggestedStyle != null) hints.TryAdd("style",a.SuggestedStyle);
        bool useTemplate = hints.ContainsKey("style");
        if (hints.Count > 0) bp = BuildParams.Merge(bp, hints);
        if (useTemplate && bp.Style != "sea_keep")
        {
            res = Generator.Build(bp);
            if (paint) PaintHelper.ApplyScheme(res.Compact, a.ToPaintScheme());
        }
        else if (a.ViewMode == "sea_keep" || bp.Style == "sea_keep")
        {
            bp.Style = "sea_keep";
            if (!hints.ContainsKey("w")) bp.W = a.SuggestedW;
            if (!hints.ContainsKey("d")) bp.D = a.SuggestedD;
            res = Generator.BuildSeaKeep(bp, a);
            Generator.ApplyLandmarkOptions(res,bp);
            if (!paint) res.Compact.Paints.Clear();
        }
        else if (a.ViewMode == "plan")
        {
            int[,]? extra = null;
            if (a.Levels != null)
            {
                extra = new int[a.PlanWidth, a.PlanDepth];
                for (int x = 0; x < a.PlanWidth; x++)
                for (int y = 0; y < a.PlanDepth; y++)
                {
                    int floors = Math.Max(1, (int)Math.Round(a.Levels[x,y] * bp.Floors / (double)a.SuggestedFloors));
                    extra[x,y] = (floors - bp.Floors) * bp.FloorHeightGrids;
                }
            }
            res = PlanReconstructor.Build(
                a.PlanWidth, a.PlanDepth, a.PlanBuilt!, a.PlanWater!, a.PlanAccent!,
                bp.Material, bp.Floors, bp.FloorHeightGrids, bp.Roof,
                a.WallColor24, a.RoofColor24, a.FoundationColor24,
                a.WaterColor24 ?? 0x9CC2D7, a.AccentColor24 ?? 0xB03A2E, extraCourses: extra, windows: bp.Windows, trim: a.TrimPlan, storeys: extra != null, stairs: extra != null && bp.Stairs, cuts: a.Cuts?.Count > 0 ? a.Cuts : null);
            if (!paint) res.Compact.Paints.Clear();
        }
        else
        {
            res = BuildElevation(a, bp);
            PaintHelper.ApplyScheme(res.Compact, paint ? a.ToPaintScheme() : new HousePaintScheme { Enabled = false });
        }
        Generator.SetEdgeAnchor(res.Compact, bp.Anchor);
        NativeLinks.Rebuild(res.Compact);
        res.ConnectionCount = res.Compact.Connections.Count;
        if (a.ViewMode == "plan" && !useTemplate)
        {
            bp.W = a.PlanWidth;
            bp.D = a.PlanDepth;
        }
        var validation = Generator.Validate(res.Compact);
        if (!validation.Ok) throw new InvalidOperationException(validation.Error);
        return (a, res, bp);
    }

    public static ReferenceAnalysisResult Analyze(BitmapSource image, string viewMode = "auto", int planWidthOverride = 0, bool allowEmpty = false)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        BitmapSource bgra = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight;
        if (w < 4 || h < 4) throw new ArgumentException("图片尺寸过小");
        int stride = w * 4;
        var px = new byte[h * stride];
        bgra.CopyPixels(px, stride, 0);

        Color Pix(int x, int y)
        {
            int o = y * stride + x * 4;
            return Color.FromArgb(px[o + 3], px[o + 2], px[o + 1], px[o]);
        }

        if (viewMode == "heightmap") return ReadHeightPlan(Pix, w, h);
        // 1. Estimate background from 4 corners (6% square patches)
        int patch = Math.Max(2, Math.Min(w, h) / 16);
        var bgSamples = new List<Color>();
        void SamplePatch(int x0, int y0)
        {
            for (int y = y0; y < Math.Min(h, y0 + patch); y++)
                for (int x = x0; x < Math.Min(w, x0 + patch); x++)
                    bgSamples.Add(Pix(x, y));
        }
        SamplePatch(0, 0); SamplePatch(w - patch, 0); SamplePatch(0, h - patch); SamplePatch(w - patch, h - patch);
        double bgR = bgSamples.Average(c => c.R), bgG = bgSamples.Average(c => c.G), bgB = bgSamples.Average(c => c.B), bgA = bgSamples.Average(c => c.A);
        bool transparentBg = bgA < 20;
        double bgLum = bgR * 0.299 + bgG * 0.587 + bgB * 0.114;

        // Viewpoint classification: top-down white-on-white architectural/base plans vs single-house front elevations.
        // Proven on real plan sample (local std 14.4, dark 0.077, corner lum 232.6) vs 7 elevation references (std 5~10.3, dark >=0.16, corner <=216).
        double stdMean = 0, darkFrac = 0;
        int poolPixels = 0, brightWindows = 0;
        {
            var ps = new double[(h + 1) * (w + 1)];
            var ps2 = new double[(h + 1) * (w + 1)];
            int darkCnt = 0;
            for (int y = 0; y < h; y++)
            {
                double rs = 0, rs2 = 0;
                for (int x = 0; x < w; x++)
                {
                    Color c = Pix(x, y);
                    double l = c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                    if (l < 165) darkCnt++;
                    if (c.B > 180 && c.B-c.R > 25 && c.G > c.R && c.G < c.B) poolPixels++;
                    if (c.B > 170 && c.B-c.R > 80 && c.G > 120) brightWindows++;
                    rs += l; rs2 += l * l;
                    ps[(y + 1) * (w + 1) + (x + 1)] = ps[y * (w + 1) + (x + 1)] + rs;
                    ps2[(y + 1) * (w + 1) + (x + 1)] = ps2[y * (w + 1) + (x + 1)] + rs2;
                }
            }
            double BoxSum(double[] p, int x0, int y0, int x1, int y1)
            {
                x0 = Math.Clamp(x0, 0, w); y0 = Math.Clamp(y0, 0, h);
                x1 = Math.Clamp(x1, 0, w); y1 = Math.Clamp(y1, 0, h);
                return p[y1 * (w + 1) + x1] - p[y0 * (w + 1) + x1] - p[y1 * (w + 1) + x0] + p[y0 * (w + 1) + x0];
            }
            const int rad = 5;
            double sumStd = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int n = (Math.Min(w, x + rad + 1) - Math.Max(0, x - rad)) * (Math.Min(h, y + rad + 1) - Math.Max(0, y - rad));
                    double s = BoxSum(ps, x - rad, y - rad, x + rad + 1, y + rad + 1);
                    double s2 = BoxSum(ps2, x - rad, y - rad, x + rad + 1, y + rad + 1);
                    double m = s / n;
                    sumStd += Math.Sqrt(Math.Max(0, s2 / n - m * m));
                }
            stdMean = sumStd / Math.Max(1, w * h);
            darkFrac = darkCnt / (double)Math.Max(1, w * h);
        }
        if (viewMode is "auto" or "sea_keep")
        {
            var keep = DetectSeaKeep(Pix, w, h, viewMode == "sea_keep", planWidthOverride);
            if (keep != null) return keep;
        }
        var ink = viewMode == "elevation" ? null : ExtractInk(Pix, w, h, bgLum, transparentBg);
        bool isPlan = viewMode == "plan" || (viewMode != "elevation" &&
            (ink != null || bgLum >= 220 && darkFrac <= 0.13 && (stdMean >= 11.0 || poolPixels > w*h*0.035)));
        if (isPlan)
            return AnalyzePlan(Pix, w, h, planWidthOverride, stdMean, ink, allowEmpty);

        bool IsFg(int x, int y)
        {
            Color c = Pix(x, y);
            if (transparentBg) return c.A > 40;
            double dr = c.R - bgR, dg = c.G - bgG, db = c.B - bgB;
            // Threshold 24 keeps light cream/ivory walls distinct from light-gray studio backgrounds (their delta is often ~20).
            return dr * dr + dg * dg + db * db > 24 * 24;
        }

        // 2. Foreground bounding box
        int minX = w, minY = h, maxX = -1, maxY = -1, fgCount = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (IsFg(x, y))
                {
                    fgCount++;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
        if (maxX < minX || fgCount < w * h * 0.01)
        {
            minX = 0; minY = 0; maxX = w - 1; maxY = h - 1;
        }
        int bw = maxX - minX + 1, bh = maxY - minY + 1;

        // 3. Column top profile & eaves height (outer 22% bins vs center 20% bin)
        var colTop = new int[bw];
        for (int i = 0; i < bw; i++)
        {
            colTop[i] = maxY;
            int x = minX + i;
            for (int y = minY; y <= maxY; y++)
            {
                if (IsFg(x, y)) { colTop[i] = y; break; }
            }
        }
        double MedianBin(int from, int to)
        {
            var vals = colTop[from..to].OrderBy(v => v).ToList();
            return vals.Count > 0 ? vals[vals.Count / 2] : minY;
        }
        int sideBinW = Math.Max(1, bw / 5);
        double outerTopY = (MedianBin(0, sideBinW) + MedianBin(bw - sideBinW, bw)) / 2.0;
        double centerTopY = MedianBin(bw * 2 / 5, bw * 3 / 5);
        double peakRise = Math.Clamp((outerTopY - centerTopY) / bh, -0.5, 1.0);
        string roof = peakRise > 0.12 ? "pyramid" : "flat";

        // A sustained vertical step distinguishes towers from a continuous roof slope.
        int span = Math.Max(2, bw / 16);
        bool stepped = false;
        for (int x = span; x < bw - span; x++)
        {
            if (Math.Abs(colTop[x] - colTop[x - 1]) < bh * .19) continue;
            if (Math.Abs(MedianBin(x - span, x) - MedianBin(x, x + span)) >= bh * .20)
            {
                stepped = true;
                roof = "flat";
                break;
            }
        }
        double bodyTopY = stepped ? minY : roof == "pyramid" ? outerTopY : Math.Min(outerTopY, centerTopY);
        double bodyHeightPx = Math.Max(10, maxY - bodyTopY + 1);
        double bodyAspect = bodyHeightPx / Math.Max(10, bw);

        // 4. Palette extraction inside bounding box (k-means, k=8, chromaticity-aware deterministic seeding)
        var samples = new List<(double r, double g, double b, double ny, double wy)>();
        int step = Math.Max(1, Math.Min(bw, bh) / 90);
        for (int y = minY; y <= maxY; y += step)
            for (int x = minX; x <= maxX; x += step)
                if (IsFg(x, y))
                {
                    Color c = Pix(x, y);
                    double wy = (y - bodyTopY) / bodyHeightPx;
                    samples.Add((c.R, c.G, c.B, (y - minY) / (double)bh, wy));
                }

        var centers = new List<(double r, double g, double b)>();
        // Deterministic k-means++ style seeds in full RGB space: median-luminance start + cumulative min-distance quantile picks.
        // Avoids merging same-brightness colors (e.g. blue wall vs brown wood trim vs gray stone).
        var sortedByLum = samples.OrderBy(s => s.r * 0.299 + s.g * 0.587 + s.b * 0.114).ToList();
        var firstSeed = sortedByLum[sortedByLum.Count / 2];
        centers.Add((firstSeed.r, firstSeed.g, firstSeed.b));
        var minD = new double[samples.Count];
        for (int k = 1; k < 8 && samples.Count > 0; k++)
        {
            double total = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                double d = Dist2((samples[i].r, samples[i].g, samples[i].b), centers[k - 1]);
                for (int j = 0; j < centers.Count - 1; j++)
                    d = Math.Min(d, Dist2((samples[i].r, samples[i].g, samples[i].b), centers[j]));
                minD[i] = d;
                total += d;
            }
            if (total <= 1e-6) break;
            double target = total * 0.38, acc = 0;
            int pick = samples.Count - 1;
            for (int i = 0; i < samples.Count; i++) { acc += minD[i]; if (acc >= target) { pick = i; break; } }
            var ps = samples[pick];
            centers.Add((ps.r, ps.g, ps.b));
        }

        var assign = new int[samples.Count];
        for (int iter = 0; iter < 12; iter++)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                var s = samples[i];
                int best = 0; double bestD = double.MaxValue;
                for (int k = 0; k < centers.Count; k++)
                {
                    double dr = s.r - centers[k].r, dg = s.g - centers[k].g, db = s.b - centers[k].b;
                    double d = dr * dr + dg * dg + db * db;
                    if (d < bestD) { bestD = d; best = k; }
                }
                assign[i] = best;
            }
            for (int k = 0; k < centers.Count; k++)
            {
                double sr = 0, sg = 0, sb = 0, n = 0;
                for (int i = 0; i < samples.Count; i++)
                    if (assign[i] == k) { sr += samples[i].r; sg += samples[i].g; sb += samples[i].b; n++; }
                if (n > 0) centers[k] = (sr / n, sg / n, sb / n);
            }
        }

        // Cluster stats: roof band uses bbox ny; wall band uses body-relative wy below the eaves line (bodyTopY)
        // so triangular roof gables / sloped roof edges never pollute the wall color vote.
        int[] cnt = new int[centers.Count];
        int[] topCnt = new int[centers.Count];
        int[] roofZoneCnt = new int[centers.Count];
        int[] midCnt = new int[centers.Count];
        int[] lowCnt = new int[centers.Count];
        int[] wallBandCnt = new int[centers.Count];
        double roofZoneSpan = Math.Max(8.0, bodyTopY - minY);
        for (int i = 0; i < samples.Count; i++)
        {
            cnt[assign[i]]++;
            if (samples[i].ny < 0.22) topCnt[assign[i]]++;
            double ry = (minY + samples[i].ny * bh - minY) / roofZoneSpan;
            if (roof == "pyramid" ? (ry >= 0.16 && ry <= 0.88) : samples[i].ny < 0.16) roofZoneCnt[assign[i]]++;
            if (samples[i].ny >= 0.35 && samples[i].ny <= 0.72) midCnt[assign[i]]++;
            if (samples[i].wy >= 0.12 && samples[i].wy <= 0.68) wallBandCnt[assign[i]]++;
            if (samples[i].ny >= 0.80) lowCnt[assign[i]]++;
        }

        // Wall color = largest cluster inside eaves-to-wall body band; merge shading neighbors within RGB 38 for final average.
        int wallK = BestCluster(wallBandCnt, midCnt);
        var wCenter = centers[wallK];
        double wallBandTotal = wallBandCnt.Sum();
        // Merge votes from other clusters whose centers are very close (shading split of the same wall paint)
        double wr = 0, wg = 0, wb = 0, wn = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            if (samples[i].wy < 0.12 || samples[i].wy > 0.68) continue;
            var s = samples[i];
            double dSeed = (s.r - wCenter.r) * (s.r - wCenter.r) + (s.g - wCenter.g) * (s.g - wCenter.g) + (s.b - wCenter.b) * (s.b - wCenter.b);
            if (dSeed <= 38 * 38) { wr += s.r; wg += s.g; wb += s.b; wn++; }
        }
        Color wallColor = wn >= Math.Max(3, wallBandTotal * 0.05)
            ? Color.FromRgb((byte)Math.Clamp((int)Math.Round(wr / wn), 0, 255), (byte)Math.Clamp((int)Math.Round(wg / wn), 0, 255), (byte)Math.Clamp((int)Math.Round(wb / wn), 0, 255))
            : ToColor(centers[wallK]);

        // Roof color = dominant cluster inside the actual roof band (pyramid: eaves-apex zone 16%~88%, NOT fixed top 22% which leaks wall top).
        int roofK = -1;
        var primaryRoofCnt = roof == "pyramid" ? roofZoneCnt : topCnt;
        if (roof == "pyramid" && roofZoneCnt.Max() > 0)
        {
            int bestDistinct = -1, bestDistinctCnt = 0;
            for (int k = 0; k < centers.Count; k++)
                if (roofZoneCnt[k] >= 3 && Dist2(centers[k], ToColorTuple(wallColor)) >= 25 * 25 && roofZoneCnt[k] > bestDistinctCnt)
                { bestDistinct = k; bestDistinctCnt = roofZoneCnt[k]; }
            roofK = bestDistinct >= 0 ? bestDistinct : BestCluster(roofZoneCnt, cnt);
        }
        else if (topCnt.Max() > 0)
        {
            roofK = BestCluster(topCnt, cnt);
        }
        if (roofK < 0 || (roof == "flat" && Dist2(centers[roofK], centers[wallK]) < 18 * 18 && topCnt[roofK] < cnt[wallK] * 0.4))
        {
            int bestSecondary = -1; double bestScore = -1;
            for (int k = 0; k < centers.Count; k++)
            {
                if (k == wallK) continue;
                double score = cnt[k] * (1.0 + Math.Min(2.0, Math.Sqrt(Dist2(centers[k], centers[wallK])) / 60.0));
                if (score > bestScore) { bestScore = score; bestSecondary = k; }
            }
            if (bestSecondary >= 0 && topCnt[bestSecondary] >= topCnt[wallK] * 0.15) roofK = bestSecondary;
            else roofK = wallK;
        }
        Color roofColor = ToColor(centers[roofK]);

        int foundK = BestCluster(lowCnt, cnt);
        Color foundColor = ToColor(centers[foundK]);

        // 5. Floor estimation from horizontal slab/window-band luminance transitions + body aspect
        int bodyY0 = (int)Math.Round(bodyTopY), bodyY1 = maxY;
        var lum = new double[h];
        var rowWidth = new double[h];
        for (int y = bodyY0; y <= bodyY1; y++)
        {
            double s = 0; int n = 0;
            for (int x = minX; x <= maxX; x++)
                if (IsFg(x, y))
                {
                    Color c = Pix(x, y);
                    s += c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                    n++;
                }
            lum[y] = n > 0 ? s / n : 0;
            rowWidth[y] = n;
        }
        double meanLum = lum.Skip(bodyY0).Take(Math.Max(1, bodyY1 - bodyY0 + 1)).Where(v => v > 0).DefaultIfEmpty(128).Average();
        int bandHits = 0;
        bool prevBand = false;
        int win = Math.Max(1, (int)(bodyHeightPx * 0.06));
        for (int y = bodyY0 + win; y < bodyY1 - win; y++)
        {
            if (rowWidth[y] < bw * 0.4) { prevBand = false; continue; }
            double diff = Math.Abs(lum[Math.Min(bodyY1, y + win)] - lum[Math.Max(bodyY0, y - win)]);
            bool isBand = diff > Math.Max(18, meanLum * 0.16);
            if (isBand && !prevBand) bandHits++;
            prevBand = isBand;
        }

        // Count window rows via dark horizontal clusters in the inner wall band (robust vs decorative slab noise)
        var winScore = new double[h];
        for (int y = bodyY0; y <= bodyY1; y++)
        {
            int dc = 0;
            for (int x = minX + bw / 6; x < minX + 5 * bw / 6; x++)
            {
                if (!IsFg(x, y)) continue;
                Color c = Pix(x, y);
                double l = c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                if (l < Math.Min(205, meanLum - 30)) dc++;
            }
            winScore[y] = dc;
        }
        var winRowPeaks = new List<int>();
        foreach (int y in Enumerable.Range(bodyY0, Math.Max(1, bodyY1 - bodyY0 + 1)).OrderByDescending(y => winScore[y]))
        {
            double wy = (y - bodyTopY) / bodyHeightPx;
            if (wy < 0.14 || wy > 0.80 || winScore[y] < bw * 0.09) continue;
            if (winRowPeaks.All(p => Math.Abs(p - y) > bodyHeightPx * 0.22)) winRowPeaks.Add(y);
        }
        int floorsFromWin = winRowPeaks.Count;

        // Palworld house stories use 2-course wall height (6.5m) for reference villas (avoiding 1-course dwarf boxes)
        int subWDefault = 2;
        int floorsFromRatio = Math.Clamp((int)Math.Round(bodyAspect / 0.62), 1, 4);
        int floors = (floorsFromWin >= 1 && floorsFromWin <= 4 && Math.Abs(floorsFromWin - floorsFromRatio) <= 1)
            ? floorsFromWin : floorsFromRatio;
        floors = Math.Clamp(floors, 1, 5);

        // Story height = subWDefault * 3.25m; 1 grid = 4m horizontally -> aspect per story ≈ (subWDefault*3.25/4) / W
        double storyWidthRatio = subWDefault * 3.25 / 4.0; // 1.625
        int suggestedW = Math.Clamp((int)Math.Round(storyWidthRatio * floors / Math.Max(0.2, bodyAspect)), 4, 10);
        int suggestedD = Math.Clamp((int)Math.Round(suggestedW * 0.8), 3, 8);
        // Ensure auto stairs fit cleanly on multi-floor houses
        if (floors > 1) { suggestedW = Math.Max(suggestedW, 4); suggestedD = Math.Max(suggestedD, 4); }

        // 6. Choose closest PAINTABLE material set so wall & roof paint colors render faithfully in game
        var matColors = new (string key, Color c)[]
        {
            ("stone", Color.FromRgb(0xA7, 0xB0, 0xBA)),
            ("wood", Color.FromRgb(0xB9, 0x88, 0x58)),
            ("metal", Color.FromRgb(0x96, 0xA8, 0xBE)),
            ("glass", Color.FromRgb(0x86, 0xD3, 0xE8)),
            ("ancient", Color.FromRgb(0xB5, 0xA6, 0x7C)),
            ("sf", Color.FromRgb(0x78, 0x9D, 0xD6)),
        };
        string bestMat = "stone"; double bestMatD = double.MaxValue;
        foreach (var (k, c) in matColors)
        {
            double d = (c.R - wallColor.R) * (c.R - wallColor.R) + (c.G - wallColor.G) * (c.G - wallColor.G) + (c.B - wallColor.B) * (c.B - wallColor.B);
            if (d < bestMatD) { bestMatD = d; bestMat = k; }
        }

        var res = new ReferenceAnalysisResult
        {
            Skyline = stepped ? colTop.Select(y => (maxY - y + 1.0) / bh).ToArray() : null,
            WidthPx = bw,
            HeightPx = bh,
            FillRatio = fgCount / (double)Math.Max(1, w * h),
            PeakRiseRatio = peakRise,
            BodyAspect = bodyAspect,
            WallColor24 = PaintHelper.ColorToColor24(wallColor),
            RoofColor24 = PaintHelper.ColorToColor24(roofColor),
            FoundationColor24 = PaintHelper.ColorToColor24(foundColor),
            SuggestedMaterial = bestMat,
            SuggestedRoof = roof,
            SuggestedW = suggestedW,
            SuggestedD = suggestedD,
            SuggestedFloors = floors,
            SuggestedFloorHeightGrids = subWDefault,
            ViewMode = "elevation",
        };
        if (viewMode == "auto" && bgLum < 55 && brightWindows > w*h*0.002 && w >= 120)
        {
            // Ignore preview captions and look for two raised wings with a lower connecting roof.
            int[] profile = new int[24];
            for (int k=0; k<profile.Length; k++)
            {
                int x=(2*k+1)*w/48;
                int y=h/16;
                while (y<h && !IsFg(x,y)) y++;
                profile[k]=y;
            }
            int left=Array.IndexOf(profile,profile[4..12].Min(),4,8);
            int right=Array.IndexOf(profile,profile[12..20].Min(),12,8);
            if (right-left>=4 && profile[right]<h*0.45 && profile[left]<h*0.45 &&
                profile[left..right].Max() > Math.Max(profile[left],profile[right])+h*0.065)
            {
                res.SuggestedStyle="citadel";
                res.SuggestedW=9;
                res.SuggestedD=8;
                res.SuggestedFloors=2;
                res.SuggestedMaterial="stone";
                res.Notes.Add("检测到双峰立面与亮窗，按双塔堡近似生成。可选正面外观取消模板拟合。");
                return res;
            }
        }
        if (stepped) res.Notes.Add("已按立面轮廓分段重建挑高空间，进深为估算值，无内部楼梯。");
        else res.Notes.Add($"参考图默认层高按 {subWDefault} 格墙（{subWDefault * 3.25:0.##}m，与房屋模板默认一致）生成，多层间自动建双排楼梯；可在生成后切回「房屋模板生成」改层高或尺寸。");
        if (Math.Sqrt(bestMatD) > 45)
            res.Notes.Add("参考图墙面颜色与 6 种可涂色材质的原色差异较大，已选用最接近的可涂色套件并以涂色颜色还原；和风材质因官方不支持涂色未自动选用。");
        return res;
    }

    private static ReferenceAnalysisResult AnalyzePlan(Func<int, int, Color> Pix, int w, int h, int planWidthOverride, double stdMean, bool[]? ink, bool allowEmpty)
    {
        int gw = planWidthOverride > 0
            ? Math.Clamp(planWidthOverride, 6, 26)
            : Math.Clamp((int)Math.Round(18 * Math.Sqrt((w / (double)h) / 1.47)), 14, 22);
        double cellPx = w / (double)gw;
        int gd = Math.Clamp((int)Math.Round(h / cellPx), 6, 24);

        double cellHeight = h / (double)gd;
        var builtW = new bool[gw, gd];   // world j: 0 = front (-Y, image bottom)
        var waterW = new bool[gw, gd];
        var accentW = new bool[gw, gd];
        var cellOf = new int[w * h];

        for (int gjImg = 0; gjImg < gd; gjImg++)
        {
            int jw = gd - 1 - gjImg;
            int y0 = Math.Clamp((int)Math.Floor(gjImg * cellHeight), 0, h - 1);
            int y1 = Math.Clamp(Math.Max(y0 + 1, (int)Math.Floor((gjImg + 1) * cellHeight)), y0 + 1, h);
            for (int gi = 0; gi < gw; gi++)
            {
                int x0 = Math.Clamp((int)Math.Floor(gi * cellPx), 0, w - 1);
                int x1 = Math.Clamp(Math.Max(x0 + 1, (int)Math.Floor((gi + 1) * cellPx)), x0 + 1, w);
                int area = (x1 - x0) * (y1 - y0);
                int wc = 0, mc = 0, rc = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        cellOf[y * w + x] = jw * gw + gi;
                        Color c = Pix(x, y);
                        double l = c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                        bool isWaterPix = c.B - c.R >= 12 && c.B > 165;
                        if (isWaterPix) wc++;
                        else if (c.R - c.G >= 20 && c.R >= 100) rc++;
                        if (ink != null ? ink[y * w + x] : !isWaterPix && c.A >= 40 && l < 222) mc++;
                    }
                bool isWater = ink == null && wc >= area * 0.35;
                bool isAccent = ink == null && !isWater && rc >= area * 0.06;
                waterW[gi, jw] = isWater;
                accentW[gi, jw] = isAccent;
                builtW[gi, jw] = !isWater && !isAccent && mc >= area * 0.42;
            }
        }

        // Remove isolated single-cell noise with zero orthogonal built neighbors (2 passes)
        for (int pass = 0; pass < 2; pass++)
        {
            var copy = (bool[,])builtW.Clone();
            for (int i = 0; i < gw; i++)
                for (int j = 0; j < gd; j++)
                {
                    if (!copy[i, j]) continue;
                    int nb = 0;
                    if (i > 0 && copy[i - 1, j]) nb++;
                    if (i + 1 < gw && copy[i + 1, j]) nb++;
                    if (j > 0 && copy[i, j - 1]) nb++;
                    if (j + 1 < gd && copy[i, j + 1]) nb++;
                    if (nb == 0) builtW[i, j] = false;
                }
        }

        double wr = 0, wg = 0, wb = 0, wn = 0;
        double rr = 0, rg = 0, rb = 0, rn = 0;
        double pr = 0, pg = 0, pb = 0, pn = 0;
        double lr = 0, lg = 0, lb = 0, ln = 0;
        double ar = 0, ag = 0, ab = 0, an = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int cellId = cellOf[y * w + x];
                if (cellId < 0) continue;
                int gi = cellId % gw, jw = cellId / gw;
                Color c = Pix(x, y);
                double l = c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                bool isWaterPix = c.B - c.R >= 12 && c.B > 165;
                if (waterW[gi, jw]) { if (isWaterPix) { lr += c.R; lg += c.G; lb += c.B; ln++; } continue; }
                if (isWaterPix) continue;
                if (accentW[gi, jw]) { ar += c.R; ag += c.G; ab += c.B; an++; continue; }
                if (builtW[gi, jw])
                {
                    if (l >= 218) { wr += c.R; wg += c.G; wb += c.B; wn++; }
                    if (l >= 150 && l <= 214 && c.B - c.R < 10) { rr += c.R; rg += c.G; rb += c.B; rn++; }
                }
                else if (l >= 180 && l <= 231) { pr += c.R; pg += c.G; pb += c.B; pn++; }
            }

        Color wallColor = wn >= 20 ? Avg(wr, wg, wb, wn) : Color.FromRgb(0xEC, 0xEA, 0xE5);
        Color roofColor = rn >= 20 ? Avg(rr, rg, rb, rn) : Color.FromRgb(0xAA, 0xA7, 0xA3);
        // Never allow pool blue to leak into the roof paint color
        if (roofColor.B - roofColor.R > 18) roofColor = Color.FromRgb(0xAA, 0xA7, 0xA3);
        Color paveColor = pn >= 20 ? Avg(pr, pg, pb, pn) : Color.FromRgb(0xD8, 0xD5, 0xD0);
        paveColor = ClampColor(paveColor, 175, 232);
        double wallL = wallColor.R * 0.299 + wallColor.G * 0.587 + wallColor.B * 0.114;
        double paveL = paveColor.R * 0.299 + paveColor.G * 0.587 + paveColor.B * 0.114;
        if (wallL - paveL < 8)
            paveColor = Color.FromRgb((byte)(paveColor.R * 0.92), (byte)(paveColor.G * 0.92), (byte)(paveColor.B * 0.92));
        Color waterColor = ln >= 20 ? Avg(lr, lg, lb, ln) : Color.FromRgb(0x9C, 0xC2, 0xD7);
        Color? accentColor = an >= 20 ? Avg(ar, ag, ab, an) : (Color?)null;

        int builtCount = 0, waterCells = 0, accentCells = 0;
        for (int i = 0; i < gw; i++)
            for (int j = 0; j < gd; j++)
            {
                if (builtW[i, j]) builtCount++;
                if (waterW[i, j]) waterCells++;
                if (accentW[i, j]) accentCells++;
            }
        if (!allowEmpty && builtCount < 4) throw new InvalidOperationException("未能从该图中分割出足够的建筑体块；若是正面房屋照片，请把「视角类型」切到正面外观图。");

        var res = new ReferenceAnalysisResult
        {
            ViewMode = "plan",
            WidthPx = w,
            HeightPx = h,
            FillRatio = builtCount / (double)(gw * gd),
            PeakRiseRatio = 0,
            BodyAspect = h / (double)w,
            WallColor24 = PaintHelper.ColorToColor24(wallColor),
            RoofColor24 = PaintHelper.ColorToColor24(roofColor),
            FoundationColor24 = PaintHelper.ColorToColor24(paveColor),
            WaterColor24 = PaintHelper.ColorToColor24(waterColor),
            AccentColor24 = accentColor.HasValue ? PaintHelper.ColorToColor24(accentColor.Value) : null,
            SuggestedMaterial = "stone",
            SuggestedRoof = "flat",
            SuggestedW = gw,
            SuggestedD = gd,
            SuggestedFloors = 1,
            SuggestedFloorHeightGrids = 2,
            PlanWidth = gw,
            PlanDepth = gd,
            TrimPlan = true,
            PlanBuilt = builtW,
            PlanWater = waterW,
            PlanAccent = accentW,
        };
        res.Notes.Add($"网格统计：建筑体块 {builtCount} 格、庭院/空地 {gw * gd - builtCount - waterCells - accentCells} 格、水池 {waterCells} 格、红毯点缀 {accentCells} 格（局部纹理度 {stdMean:F1}）。");
        res.Notes.Add("已按平面轮廓重建外墙并为各独立建筑设置入口；可用「面宽覆盖」调整网格总宽（6～26 格）、「层数覆盖」调墙体高度、屋顶下拉改尖顶瓦面。");
        return res;
    }

    private static Color Avg(double r, double g, double b, double n)
        => Color.FromRgb((byte)Math.Clamp((int)Math.Round(r / n), 0, 255), (byte)Math.Clamp((int)Math.Round(g / n), 0, 255), (byte)Math.Clamp((int)Math.Round(b / n), 0, 255));

    private static Color ClampColor(Color c, int lo, int hi)
        => Color.FromRgb((byte)Math.Clamp((int)c.R, lo, hi), (byte)Math.Clamp((int)c.G, lo, hi), (byte)Math.Clamp((int)c.B, lo, hi));

    /// <summary>Synthetic top-down palace courtyard plan (used by selftest to exercise plan segmentation & reconstruction).</summary>
    public static BitmapSource RenderSyntheticPlanReference(int widthPx = 480, int heightPx = 360)
    {
        var vis = new DrawingVisual();
        using (var dc = vis.RenderOpen())
        {
            Color ground = Color.FromRgb(234, 232, 228);
            dc.DrawRectangle(new SolidColorBrush(ground), null, new Rect(0, 0, widthPx, heightPx));
            var waterBrush = new SolidColorBrush(Color.FromRgb(168, 198, 218));
            dc.DrawRectangle(waterBrush, null, new Rect(40, 30, 150, 75));
            dc.DrawRectangle(waterBrush, null, new Rect(290, 30, 150, 75));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(192, 190, 186)), null, new Rect(45, 118, 390, 47));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(196, 194, 190)), null, new Rect(45, 168, 115, 137));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(196, 194, 190)), null, new Rect(320, 168, 115, 137));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(176, 173, 169)), null, new Rect(192, 135, 96, 105));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(168, 58, 46)), null, new Rect(226, 240, 28, 110));
            // Roof ridge texture lines
            var linePen = new Pen(new SolidColorBrush(Color.FromRgb(152, 150, 147)), 1);
            for (int x = 50; x < 430; x += 9)
            {
                dc.DrawLine(linePen, new Point(x, 120), new Point(x, 163));
                if (x < 160) dc.DrawLine(linePen, new Point(x, 170), new Point(x, 303));
                if (x > 320) dc.DrawLine(linePen, new Point(x, 170), new Point(x, 303));
            }
            // Redraw open courtyards so they remain unbuilt ground
            dc.DrawRectangle(new SolidColorBrush(ground), null, new Rect(78, 198, 50, 70));
            dc.DrawRectangle(new SolidColorBrush(ground), null, new Rect(352, 198, 50, 70));
            var mainLinePen = new Pen(new SolidColorBrush(Color.FromRgb(142, 140, 137)), 1);
            for (int x = 196; x < 286; x += 8)
                dc.DrawLine(mainLinePen, new Point(x, 137), new Point(x, 238));
        }
        var rtb = new RenderTargetBitmap(widthPx, heightPx, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(vis);
        return ResizeSource(rtb, 512);
    }

    private static int BestCluster(int[] primary, int[] fallback)
    {
        int best = 0, bestVal = -1;
        for (int i = 0; i < primary.Length; i++)
            if (primary[i] > bestVal) { bestVal = primary[i]; best = i; }
        if (bestVal <= 0)
        {
            bestVal = -1;
            for (int i = 0; i < fallback.Length; i++)
                if (fallback[i] > bestVal) { bestVal = fallback[i]; best = i; }
        }
        return best;
    }

    private static double Dist2((double r, double g, double b) a, (double r, double g, double b) b)
        => (a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b);

    private static Color ToColor((double r, double g, double b) c)
        => Color.FromRgb((byte)Math.Clamp((int)Math.Round(c.r), 0, 255), (byte)Math.Clamp((int)Math.Round(c.g), 0, 255), (byte)Math.Clamp((int)Math.Round(c.b), 0, 255));

    private static (double r, double g, double b) ToColorTuple(Color c) => (c.R, c.G, c.B);

    /// <summary>Render a synthetic house reference image (used by selftest and by users as a drawing template example).</summary>
    public static BitmapSource RenderSyntheticReference(Color wall, Color roof, Color ground, bool pyramidRoof, int visualFloors, int widthPx = 480, int heightPx = 480)
    {
        var vis = new DrawingVisual();
        using (var dc = vis.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(ground), null, new Rect(0, 0, widthPx, heightPx));
            double left = 90, right = widthPx - 90, bodyTop = pyramidRoof ? 170 : 120, bottom = heightPx - 70;
            double bodyW = right - left;
            double bodyH = (bottom - bodyTop);
            dc.DrawRectangle(new SolidColorBrush(wall), new Pen(new SolidColorBrush(Color.FromRgb(60, 50, 40)), 2), new Rect(left, bodyTop, bodyW, bodyH));
            if (pyramidRoof)
            {
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(new Point(left - 20, bodyTop + 2), true, true);
                    ctx.LineTo(new Point((left + right) / 2, 36), true, false);
                    ctx.LineTo(new Point(right + 20, bodyTop + 2), true, false);
                }
                dc.DrawGeometry(new SolidColorBrush(roof), new Pen(new SolidColorBrush(Color.FromRgb(50, 30, 30)), 2), geo);
            }
            else
            {
                dc.DrawRectangle(new SolidColorBrush(roof), null, new Rect(left - 12, bodyTop - 24, bodyW + 24, 26));
            }
            double winW = 34, winH = 40;
            for (int f = 0; f < visualFloors; f++)
            {
                double wy = bodyTop + (f + 0.5) * (bodyH / visualFloors) - winH / 2;
                foreach (double wx in new[] { left + bodyW * 0.22, left + bodyW * 0.5, left + bodyW * 0.78 })
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x6C, 0xB4, 0xDC)), null, new Rect(wx - winW / 2, wy, winW, winH));
            }
        }
        var rtb = new RenderTargetBitmap(widthPx, heightPx, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(vis);
        return ResizeSource(rtb, 256);
    }
}




