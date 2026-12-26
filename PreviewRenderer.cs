using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace SBBPromptStudioApp;

public static class PreviewRenderer
{
    private static readonly Color BgColor = Color.FromRgb(0x14, 0x1B, 0x26);
    private static readonly Color AnchorGold = Color.FromRgb(0xFF, 0xC8, 0x4A);

    private static Color PropCategoryColor(string cat) => cat switch
    {
        "Product" => Color.FromRgb(0xD9, 0x93, 0x4B),      // warm amber for machines
        "Pal" => Color.FromRgb(0x5B, 0xC8, 0xB0),          // teal for Pal facilities
        "Storage" => Color.FromRgb(0xC7, 0x9A, 0x5B),      // wooden chest
        "Food" => Color.FromRgb(0x7E, 0xC8, 0x62),         // green for farms/food
        "Infrastructure" => Color.FromRgb(0x6E, 0xB8, 0xE8),
        "Light" => Color.FromRgb(0xF2, 0xD4, 0x6E),
        "Defense" => Color.FromRgb(0xC9, 0x67, 0x67),
        "Furniture" => Color.FromRgb(0xC9, 0xA8, 0x8A),    // light warm furniture tone
        _ => Color.FromRgb(0xB0, 0xA8, 0xD8),
    };

    private static Color MaterialColor(string material, string role, string cat = "")
    {
        if (material == "prop") return PropCategoryColor(cat);
        Color baseCol = material switch
        {
            "wood" => Color.FromRgb(0xB9, 0x88, 0x58),
            "stone" => Color.FromRgb(0xA7, 0xB0, 0xBA),
            "metal" => Color.FromRgb(0x96, 0xA8, 0xBE),
            "glass" => Color.FromRgb(0x86, 0xD3, 0xE8),
            "ancient" => Color.FromRgb(0xB5, 0xA6, 0x7C),
            "japanese" => Color.FromRgb(0xC9, 0x5B, 0x4B),
            "sf" => Color.FromRgb(0x78, 0x9D, 0xD6),
            _ => Color.FromRgb(0xA7, 0xB0, 0xBA),
        };
        return role switch
        {
            "foundation" => Scale(baseCol, 0.72f),
            "roof" or "pyramid_roof" => Scale(baseCol, 0.88f),
            "fence" => Scale(baseCol, 0.95f),
            _ => baseCol,
        };
    }

    private static Color Scale(Color c, float f)
        => Color.FromArgb(c.A, (byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f));

    private sealed record Drawable(
        string Role,
        string Material,
        double Cx, double Cy, double Z,
        double Hx, double Hy, double Height,
        double[] Quat,
        bool IsAnchor,
        double Depth,
        string Cat,
        int Index1,
        Color? PaintCol = null, bool Reverse = false);

    private static Point3D Project(double wx, double wy, double wz)
        => new Point3D((wx - wy) * 0.8660254, (wx + wy) * 0.5 - wz, 0);

    private static double CentroidKey(Point3D a, Point3D b, Point3D c)
        => (a.X + b.X + c.X + a.Y + b.Y + c.Y) / 3.0;

    public static DrawingImage RenderDrawing(CompactData compact, int rotationQuarterTurns, double width, double height, int highlightIndex = 0, bool ghostRoof = false,
        IReadOnlySet<int>? selected = null, Dictionary<int, Point>? projected = null, bool thumbnail = false)
    {
        rotationQuarterTurns = ((rotationQuarterTurns % 4) + 4) % 4;
        double angle = rotationQuarterTurns * Math.PI / 2.0;
        double cosA = Math.Cos(angle), sinA = Math.Sin(angle);

        var paintMap = new Dictionary<int, Color>();
        foreach (var pe in compact.Paints)
        {
            if (pe.Length >= 2 && pe[0] >= 1 && pe[0] <= compact.Buildings.Count && pe[1] >= 0 && pe[1] <= 0xFFFFFF)
                paintMap[pe[0]] = Color.FromRgb((byte)((pe[1] >> 16) & 0xFF), (byte)((pe[1] >> 8) & 0xFF), (byte)(pe[1] & 0xFF));
        }

        var list = new List<Drawable>();
        for (int idx = 0; idx < compact.Buildings.Count; idx++)
        {
            var r = compact.Buildings[idx];
            int ti = (int)Math.Round(r[0]);
            string bid = ti >= 1 && ti <= compact.Types.Count ? compact.Types[ti - 1] : "Stone_wall";
            CatalogItem? ci = Catalog.Data.Items.TryGetValue(bid, out var itemTmp) ? itemTmp : null;
            string role = ci != null ? ci.Role : GuessRole(bid);
            string mat = ci != null ? ci.Material : "stone";
            string cat = ci?.Cat ?? "";
            double x = r[1], y = r[2], z = r[3];
            double[] q = { r[4], r[5], r[6], r[7] };

            double hx = 200, hy = 200, h = 300;
            if (ci?.Pv != null && ci.Pv.Length >= 3)
            {
                hx = ci.Pv[0]; hy = ci.Pv[1]; h = Math.Max(4, ci.Pv[2]);
            }
            else switch (role)
            {
                case "foundation":
                case "triangle_foundation":
                    hx = 196; hy = 196; h = 26; break;
                case "wall":
                case "window_wall":
                case "door_wall":
                    hx = 7; hy = 198; h = 305; break;
                case "wall_gate":
                    hx = 7; hy = 198; h = 240; break;
                case "diagonal_wall":
                    hx = 10; hy = 218; h = 305; break;
                case "triangle_wall":
                    hx = 7; hy = 180; h = 200; break;
                case "stairs":
                    hx = 200; hy = 200; h = 325; break;
                case "corner_stair" or "sloped_roof_corner":
                    hx = 120; hy = 120; h = 150; break;
                case "pillar":
                    hx = 14; hy = 14; h = 305; break;
                case "ladder":
                    hx = 35; hy = 8; h = 305; break;
                case "fence" or "diagonal_fence":
                    hx = 5; hy = 198; h = 115; break;
                case "sloped_roof":
                    hx = 196; hy = 198; h = 110; break;
                case "roof":
                case "triangle_roof":
                    hx = 198; hy = 198; h = 14; break;
                case "pyramid_roof":
                    hx = ci != null ? Math.Max(140, ci.Box.X) : 196;
                    hy = ci != null ? Math.Max(140, ci.Box.Y) : 196;
                    h = ci != null ? Math.Max(60, ci.Box.Z * 2) : 150;
                    break;
                case "palbox":
                    hx = 95; hy = 95; h = 210; break;
                default:
                    hx = 100; hy = 100; h = 120; break;
            }

            // Use the full grid diagonal, not the narrow collision proxy.
            if (role == "diagonal_wall") { hx = 8; hy = 200 * Math.Sqrt(2); h = 325; }
            if (role == "triangle_wall") { hx = 7; hy = 200; h = 325; }
            if (role is "triangle_foundation" or "triangle_roof") { hx = hy = 200; h = role == "triangle_roof" ? 14 : 26; }
            double rx = x * cosA - y * sinA;
            double ry = x * sinA + y * cosA;
            double half = angle / 2.0;
            double[] yawQ = { 0, 0, Math.Sin(half), Math.Cos(half) };
            double[] fq = MulQuat(yawQ, q);
            double depth = rx + ry + z;
            Color? pcol = paintMap.TryGetValue(idx + 1, out var pc) ? pc : null;
            list.Add(new Drawable(role, mat, rx, ry, z, hx, hy, h, fq, idx + 1 == compact.Anchor, depth, cat, idx + 1, pcol, bid.EndsWith("Reverse", StringComparison.OrdinalIgnoreCase)));
        }

        var ordered = list.OrderBy(d => d.Depth).ThenBy(d => d.Z).ThenBy(d => d.Role == "foundation" ? 0 : 1).ToList();

        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        var projectedList = new List<(Drawable d, Point3D[] corners)>();
        foreach (var d in ordered)
        {
            Point3D[] c = BoxCorners(d);
            foreach (var p in c)
            {
                Point3D sp = Project(p.X, p.Y, p.Z);
                minX = Math.Min(minX, sp.X); maxX = Math.Max(maxX, sp.X);
                minY = Math.Min(minY, sp.Y); maxY = Math.Max(maxY, sp.Y);
            }
            projectedList.Add((d, c));
        }

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(BgColor), null, new Rect(0, 0, width, height));
            double spanX = Math.Max(1, maxX - minX), spanY = Math.Max(1, maxY - minY);
            double pad = thumbnail ? 12 : 44;
            double scale = Math.Min((width - pad * 2) / spanX, (height - pad * 2 - 20) / spanY);
            scale = Math.Clamp(scale, 0.001, 2.0);
            double offX = (width - spanX * scale) / 2.0 - minX * scale;
            double offY = (height - spanY * scale) / 2.0 - minY * scale + 8;

            Point P(Point3D p) => new Point(p.X * scale + offX, p.Y * scale + offY);

            var anchorPoints = new List<Point>();
            foreach (var (d, c3) in projectedList)
            {
                Point[] p2 = c3.Select(p => P(Project(p.X, p.Y, p.Z))).ToArray();
                Color col = d.PaintCol ?? MaterialColor(d.Material, d.Role, d.Cat);
                if (projected != null) projected[d.Index1] = P(Project(d.Cx, d.Cy, d.Z + d.Height / 2));
                bool hl = d.Index1 == highlightIndex || selected?.Contains(d.Index1) == true;
                var pen = hl ? new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x66)), 3.0) : new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0x10, 0x14, 0x1C)), 1.0);
                pen.Freeze();

                if (d.Role is "triangle_foundation" or "triangle_roof" or "triangle_wall")
                {
                    // Two right triangles joined by three rectangular edges.
                    int[] near = d.Role == "triangle_wall" ? (d.Reverse ? new[] {4,7,3} : new[] {0,3,4}) : new[] {1,2,3};
                    int[] far = near.Select(n => d.Role == "triangle_wall" ? n ^ 1 : n + 4).ToArray();
                    Color tint = ghostRoof && d.Role == "triangle_roof" ? Color.FromArgb(56, col.R, col.G, col.B) : col;
                    DrawPoly(dc, near.Select(n => p2[n]).ToArray(), tint, pen);
                    for (int j = 0; j < 3; j++)
                    {
                        int k = (j + 1) % 3;
                        DrawPoly(dc, new[] {p2[near[j]],p2[near[k]],p2[far[k]],p2[far[j]]}, Scale(tint,.78f),pen);
                    }
                    DrawPoly(dc, far.Select(n => p2[n]).ToArray(), tint, pen);
                    continue;
                }
                if (d.Role == "pyramid_roof")
                {
                    // Visual apex: exaggerate slope height slightly in isometric projection so peak clearly rises above back eaves
                    double drawH = Math.Max(d.Height, 270);
                    Point apex = P(Project(d.Cx, d.Cy, d.Z + drawH));
                    Point[] b = { p2[0], p2[1], p2[2], p2[3] };
                    // Back-face culling: only draw side faces whose outward normal faces the camera (+X+Y direction)
                    var sides = new List<(int i, double depth)>();
                    for (int i = 0; i < 4; i++)
                    {
                        var va = c3[i];
                        var vb = c3[(i + 1) % 4];
                        double mx = (va.X + vb.X) / 2.0 - d.Cx;
                        double my = (va.Y + vb.Y) / 2.0 - d.Cy;
                        // For a pyramid base centered at (Cx,Cy), the midpoint offset direction IS the outward normal direction
                        if (mx + my <= 0.1) continue;
                        sides.Add((i, (va.X + vb.X + d.Cx * 2) * 0.5 + (va.Y + vb.Y + d.Cy * 2) * 0.5));
                    }
                    foreach (var (i, _) in sides.OrderBy(s => s.depth))
                    {
                        Point a = b[i], c = b[(i + 1) % 4];
                        Color pc = Scale(col, i % 2 == 0 ? 1.02f : 0.78f);
                        Brush pb = ghostRoof ? new SolidColorBrush(Color.FromArgb(0x55, pc.R, pc.G, pc.B)) : new SolidColorBrush(pc);
                        DrawPolyBrush(dc, new[] { apex, a, c }, pb, pen);
                    }
                    continue;
                }

                if (d.Role == "stairs")
                {
                    // Wedge ramp: local X in [-200,200], local Y in [-200,200], local -X is uphill (z: 0 -> 325)
                    var localFaces = new (double[][] pts, float shade)[]
                    {
                        (new[] { new double[] { -200, -200, 325 }, new double[] { 200, -200, 0 }, new double[] { 200, 200, 0 }, new double[] { -200, 200, 325 } }, 1.08f),
                        (new[] { new double[] { -200, -200, 0 }, new double[] { -200, -200, 325 }, new double[] { -200, 200, 325 }, new double[] { -200, 200, 0 } }, 0.74f),
                        (new[] { new double[] { 200, -200, 0 }, new double[] { -200, -200, 0 }, new double[] { -200, -200, 325 } }, 0.88f),
                        (new[] { new double[] { -200, 200, 0 }, new double[] { 200, 200, 0 }, new double[] { -200, 200, 325 } }, 0.68f),
                    };
                    var drawnFaces = localFaces.Select(lf =>
                    {
                        var wpts = lf.pts.Select(lp => LocalToWorld(d, lp[0], lp[1], lp[2])).ToArray();
                        double depthKey = wpts.Average(wp => wp.X + wp.Y);
                        return (pts: wpts, lf.shade, depthKey);
                    }).OrderBy(f => f.depthKey).ToList();
                    foreach (var (pts, shade, _) in drawnFaces)
                    {
                        Point[] scr = pts.Select(p => P(Project(p.X, p.Y, p.Z))).ToArray();
                        DrawPolyBrush(dc, scr, new SolidColorBrush(Scale(col, shade)), pen);
                    }
                    // Highlight label for manually selected stair
                    if (hl && (selected?.Count ?? 0) <= 12)
                    {
                        Point topC = P(Project(d.Cx, d.Cy, d.Z + d.Height + 25));
                        var hltS = new FormattedText($"#{d.Index1}", CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 16, new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x66)), 1.0);
                        dc.DrawText(hltS, new Point(topC.X - 14, topC.Y - 20));
                    }
                    continue;
                }

                // Bottom: 0:(-hx,-hy), 1:(hx,-hy), 2:(hx,hy), 3:(-hx,hy); Top: 4..7
                // Painted pieces keep closer to true hue on side faces so light/white paint reads clearly
                float shY = d.PaintCol.HasValue ? 0.89f : 0.80f;
                float shX = d.PaintCol.HasValue ? 0.78f : 0.64f;
                var faces = new[]
                {
                    (idx: new[] { 3, 2, 6, 7 }, shade: shY), // +Y face
                    (idx: new[] { 1, 2, 6, 5 }, shade: shX), // +X face
                    (idx: new[] { 4, 5, 6, 7 }, shade: 1.04f), // top
                };
                bool isRoofish = d.Role is "roof" or "pyramid_roof" or "triangle_roof" or "sloped_roof";
                foreach (var (idxs, shade) in faces)
                {
                    Color fc = Scale(col, shade);
                    Brush brush;
                    if (ghostRoof && isRoofish)
                        brush = new SolidColorBrush(Color.FromArgb(0x38, fc.R, fc.G, fc.B));
                    else if (d.Role == "fence")
                        brush = new SolidColorBrush(Color.FromArgb(0xD0, fc.R, fc.G, fc.B));
                    else
                        brush = new SolidColorBrush(fc);
                    DrawPolyBrush(dc, new[] { p2[idxs[0]], p2[idxs[1]], p2[idxs[2]], p2[idxs[3]] }, brush, pen);
                }

                if (d.Role == "door_wall")
                {
                    DrawLocalQuad(dc, d, P, -1, -0.18, 0.08, 0.18, 0.72, Color.FromRgb(0x4A, 0x33, 0x24));
                    DrawLocalQuad(dc, d, P, 1, -0.18, 0.08, 0.18, 0.72, Color.FromRgb(0x4A, 0x33, 0x24));
                }
                else if (d.Role == "window_wall")
                {
                    DrawLocalQuad(dc, d, P, -1, -0.58, 0.45, -0.18, 0.78, Color.FromRgb(0x4D, 0xB8, 0xEA));
                    DrawLocalQuad(dc, d, P, -1, 0.18, 0.45, 0.58, 0.78, Color.FromRgb(0x4D, 0xB8, 0xEA));
                    DrawLocalQuad(dc, d, P, 1, -0.58, 0.45, -0.18, 0.78, Color.FromRgb(0x43, 0x9F, 0xD0));
                    DrawLocalQuad(dc, d, P, 1, 0.18, 0.45, 0.58, 0.78, Color.FromRgb(0x43, 0x9F, 0xD0));
                }

                if (d.IsAnchor)
                {
                    anchorPoints.Add(P(Project(d.Cx + 200, d.Cy + 200, 0)));
                }

                if (hl && (selected?.Count ?? 0) <= 12)
                {
                    Point topC = P(Project(d.Cx, d.Cy, d.Z + d.Height + 25));
                    var hlt = new FormattedText($"#{d.Index1}", CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 16, new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x66)), 1.0);
                    dc.DrawText(hlt, new Point(topC.X - 14, topC.Y - 20));
                }
            }

            if (!thumbnail)
            foreach (var ap in anchorPoints)
            {
                // p2[7] is top corner of anchor foundation; draw ring on ground front corner and label
                Point gold = new Point(ap.X, ap.Y);
                dc.DrawEllipse(new SolidColorBrush(AnchorGold), new Pen(Brushes.White, 1.8), gold, 6.5, 6.5);
                var ft = new FormattedText("锚点角", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Microsoft YaHei"), 13, new SolidColorBrush(AnchorGold), 1.25);
                dc.DrawText(ft, new Point(gold.X + 10, gold.Y - 8));
            }

            var tb = new FormattedText("SBB Prompt Studio  ·  金色圆点标记锚点角地基位置（点击画面或按钮旋转）",
                CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei UI"), 13, new SolidColorBrush(Color.FromRgb(0xB8, 0xC7, 0xD9)), 1.0);
            if (!thumbnail) dc.DrawText(tb, new Point(16, 12));
        }

        var drawing = new DrawingImage(visual.Drawing);
        drawing.Freeze();
        return drawing;
    }

    private static string GuessRole(string bid)
    {
        string b = bid.ToLowerInvariant();
        if (b.Contains("foundation")) return "foundation";
        if (b.Contains("door")) return "door_wall";
        if (b.Contains("window")) return "window_wall";
        if (b.Contains("fence")) return "fence";
        if (b.Contains("roof")) return "roof";
        if (b.Contains("palbox")) return "palbox";
        return "wall";
    }

    private static Point3D LocalToWorld(Drawable d, double lx, double ly, double lz)
    {
        double[] vq = { lx, ly, lz, 0 };
        double[] qv = d.Quat;
        double[] conj = { -qv[0], -qv[1], -qv[2], qv[3] };
        double[] r = MulQuat(MulQuat(qv, vq), conj);
        return new Point3D(r[0] + d.Cx, r[1] + d.Cy, r[2] + d.Z);
    }

    private static void DrawLocalQuad(DrawingContext dc, Drawable d, Func<Point3D, Point> screen,
        double faceSign, double y0Frac, double z0Frac, double y1Frac, double z1Frac, Color col)
    {
        double lx = faceSign * (d.Hx + 0.5);
        double y0 = y0Frac * d.Hy, y1 = y1Frac * d.Hy;
        double z0 = z0Frac * d.Height, z1 = z1Frac * d.Height;
        Func<double, double, double, Point> W = (wx, wy, wz) => screen(Project(wx, wy, wz));
        Point[] pts =
        {
            W(LocalToWorld(d, lx, y0, z0).X, LocalToWorld(d, lx, y0, z0).Y, LocalToWorld(d, lx, y0, z0).Z),
            W(LocalToWorld(d, lx, y1, z0).X, LocalToWorld(d, lx, y1, z0).Y, LocalToWorld(d, lx, y1, z0).Z),
            W(LocalToWorld(d, lx, y1, z1).X, LocalToWorld(d, lx, y1, z1).Y, LocalToWorld(d, lx, y1, z1).Z),
            W(LocalToWorld(d, lx, y0, z1).X, LocalToWorld(d, lx, y0, z1).Y, LocalToWorld(d, lx, y0, z1).Z),
        };
        DrawPoly(dc, pts, col, null);
    }

    private static Point Lerp(Point a, Point b, double t) => new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static void DrawPoly(DrawingContext dc, Point[] pts, Color col, Pen? pen)
        => DrawPolyBrush(dc, pts, new SolidColorBrush(col), pen);

    private static void DrawPolyBrush(DrawingContext dc, Point[] pts, Brush brush, Pen? pen)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(pts[0], true, true);
            for (int i = 1; i < pts.Length; i++) ctx.LineTo(pts[i], true, false);
        }
        dc.DrawGeometry(brush, pen, geo);
    }

    private static Point3D[] BoxCorners(Drawable d)
    {
        double hTop = d.Role == "pyramid_roof" ? 0.01 : d.Hy;
        double hTx = d.Role == "pyramid_roof" ? 0.01 : d.Hx;
        double[,] local = {
            {-d.Hx, -d.Hy, 0}, {d.Hx, -d.Hy, 0}, {d.Hx, d.Hy, 0}, {-d.Hx, d.Hy, 0},
            {-hTx, -hTop, d.Height}, {hTx, -hTop, d.Height}, {hTx, hTop, d.Height}, {-hTx, hTop, d.Height}
        };
        var full = new Point3D[8];
        double[] qv = d.Quat;
        double[] conj = { -qv[0], -qv[1], -qv[2], qv[3] };
        for (int i = 0; i < 8; i++)
        {
            double[] vq = { local[i, 0], local[i, 1], local[i, 2], 0 };
            double[] r = MulQuat(MulQuat(qv, vq), conj);
            full[i] = new Point3D(r[0] + d.Cx, r[1] + d.Cy, r[2] + d.Z);
        }
        return full;
    }

    private static double[] MulQuat(double[] a, double[] b)
    {
        return new[]
        {
            a[3]*b[0] + a[0]*b[3] + a[1]*b[2] - a[2]*b[1],
            a[3]*b[1] - a[0]*b[2] + a[1]*b[3] + a[2]*b[0],
            a[3]*b[2] + a[0]*b[1] - a[1]*b[0] + a[2]*b[3],
            a[3]*b[3] - a[0]*b[0] - a[1]*b[1] - a[2]*b[2]
        };
    }

    public static void SavePng(CompactData compact, int rotationQuarterTurns, string filePath, int width = 1200, int height = 900, bool ghostRoof = false, bool thumbnail = false)
    {
        var img = RenderDrawing(compact, rotationQuarterTurns, width, height, 0, ghostRoof, thumbnail:thumbnail);
        var vis = new DrawingVisual();
        using (var dc = vis.RenderOpen())
        {
            dc.DrawImage(img, new Rect(0, 0, width, height));
        }
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(vis);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        enc.Save(fs);
    }
}



