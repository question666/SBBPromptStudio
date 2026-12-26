using System.Windows;
using System.Windows.Media;

namespace SBBPromptStudioApp;

/// <summary>
/// Reconstructs a multi-building courtyard / base layout from a top-down plan segmentation
/// (e.g. palace base layout screenshot, courtyard masterplan). Unlike the elevation house template,
/// it places multiple separate hall blocks with open courtyards, blue water pools, red carpet plazas
/// and a taller central main hall. All placed piece types come from officially paintable sets.
/// </summary>
public static class PlanReconstructor
{
    private const int GRID = 400;
    private const int EDGE = 200;
    private const int FLOOR_H = 325;
    private static readonly double[] QIdent = { 0, 0, 0, 1 };
    private static readonly double[] QYaw90 = { 0, 0, 0.7071068, 0.7071068 };

    private sealed record EDef(int Dx, int Dy, bool Yaw90, int Prop, string FSlot);

    private static readonly Dictionary<string, EDef> Edges = new()
    {
        ["+X"] = new EDef(1, 0, false, 2, "5"),
        ["-X"] = new EDef(-1, 0, false, 3, "4"),
        ["-Y"] = new EDef(0, -1, true, 4, "2"),
        ["+Y"] = new EDef(0, 1, true, 5, "3"),
    };

    /// <summary>
    /// All bool grids are [i, j] in WORLD orientation: i = 0..width-1 left to right,
    /// j = 0..depth-1 front (-Y) to back (+Y). Anchor is the front-center foundation at local (0,0,0).
    /// </summary>
    public static BuildResult Build(
        int width, int depth,
        bool[,] built, bool[,] water, bool[,] accent,
        string material, int floors, int floorHeightGrids, string roofMode,
        int wallColor24, int roofColor24, int foundationColor24, int waterColor24, int accentColor24, int[,]? extraCourses = null, bool windows = true, bool trim = false, bool storeys = false, bool stairs = false,
        Dictionary<(int i, int j), int>? cuts = null, bool lantern = false, string detail = "")
    {
        if (width < 2 || depth < 2) throw new ArgumentException("平面网格尺寸过小");
        int subW = Math.Clamp(floorHeightGrids, 1, 6);
        int wingCourses = Math.Clamp(floors, 1, 8) * subW;
        bool IsCut(int x, int y) => cuts?.ContainsKey((x, y)) == true;
        double[] Rotation(int x, int y) => IsCut(x,y) ? BlueprintEditor.YawQuat(cuts![(x,y)]) : QIdent;
        var cells = (from j in Enumerable.Range(0, depth)
                     from i in Enumerable.Range(0, width)
                     where built[i, j] select (i, j)).ToList();
        if (cells.Count == 0) throw new ArgumentException("没有建筑区域");
        var entrances = new HashSet<(int i, int j)>();
        var remaining = cells.ToHashSet();
        foreach (var seed in cells)
        {
            if (!remaining.Remove(seed)) continue;
            var queue = new Queue<(int i, int j)>();
            queue.Enqueue(seed);
            var door = seed;
            while (queue.TryDequeue(out var pos))
            {
                if (pos.j == seed.j && Math.Abs(pos.i - width / 2) < Math.Abs(door.i - width / 2))
                    door = pos;
                foreach (var edge in Edges.Values)
                {
                    var next = (pos.i + edge.Dx, pos.j + edge.Dy);
                    if (remaining.Remove(next)) queue.Enqueue(next);
                }
            }
            entrances.Add(door);
        }
        if (cuts != null)
        {
            entrances.RemoveWhere(cuts.ContainsKey);
            var front = cells.Where(c => !cuts.ContainsKey(c)).OrderBy(c => c.j).ThenBy(c => Math.Abs(c.i-width/2)).First();
            entrances.Add(front);
        }
        var anchor = cuts == null ? FindAnchor(built, trim) : entrances.First();
        int ai = anchor.i;
        if (extraCourses != null)
        {
            // Give a recessed central hall a direct entrance, even between projecting wings.
            var center = cells.FindIndex(p => p.i == width / 2);
            if (center >= 0) entrances.Add(cells[center]);
        }
        int aj = anchor.j;

        string foundationId = Canon(Catalog.Pick(material, "foundation") ?? "Stone_Foundation");
        string wallId = Canon(Catalog.Pick(material, "wall") ?? "Stone_wall");
        string? windowRaw = Catalog.Pick(material, "window_wall");
        string windowId = string.IsNullOrEmpty(windowRaw) ? wallId : Canon(windowRaw);
        string doorId = Canon(Catalog.Pick(material, "door_wall") ?? wallId);
        string roofId = Canon(Catalog.Pick(material, "roof") ?? "Stone_roof");
        string? pyramidRaw = Catalog.Pick(material, "pyramid_roof");
        string? pyramidId = string.IsNullOrEmpty(pyramidRaw) ? null : Canon(pyramidRaw);

        string TrianglePart(string role)
        {
            string? id = Catalog.Data.Items.FirstOrDefault(kv => kv.Value.Material == material &&
                kv.Value.Role == role && !kv.Key.EndsWith("Reverse", StringComparison.OrdinalIgnoreCase)).Key;
            if (id == null && role == "triangle_roof" && material == "japanese") id = "Wooden_TriangleRoof";
            if (id == null || !Catalog.Data.Items.TryGetValue(id, out var item) || item.Role != role)
                throw new InvalidOperationException($"当前材质缺少 {role}，请选择石材或科幻材质。");
            return Canon(id);
        }
        string triBase = cuts == null ? "" : TrianglePart("triangle_foundation");
        string triRoof = cuts == null ? "" : TrianglePart("triangle_roof");
        string diagonal = cuts == null ? "" : TrianglePart("diagonal_wall");
        string panel = cuts == null ? "" : TrianglePart("triangle_wall");
        string glass = material == "glass" ? "Stone_TriangleWallReverse" : "Glass_TriangleWallReverse";
        var types = new List<string>();
        var typeIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int EnsureType(string bid)
        {
            if (!typeIdx.TryGetValue(bid, out int ti))
            {
                types.Add(bid);
                ti = types.Count;
                typeIdx[bid] = ti;
            }
            return ti;
        }

        var buildings = new List<double[]>();
        var connections = new List<object[]>();
        var connSeen = new HashSet<(int, int, int, string, string)>();
        void Conn(int si, int ti, int prop, string sc, string tc)
        {
            var key = (si, ti, prop, sc, tc);
            if (!connSeen.Add(key)) return;
            connections.Add(new object[] { si, ti, prop, sc, tc });
        }
        void Both(int si, int ti, int pF, string scF, string tcF, int pR, string scR, string tcR)
        {
            Conn(si, ti, pF, scF, tcF);
            Conn(ti, si, pR, scR, tcR);
        }
        int Add(string bid, double lx, double ly, double lz, double[] q)
        {
            buildings.Add(new double[] { EnsureType(bid), Round3(lx), Round3(ly), Round3(lz), q[0], q[1], q[2], q[3] });
            return buildings.Count; // 1-based SBB index
        }

        // Wall courses per built cell: side wings = floors * subW; central main hall = +subW taller
        var coursesOf = new int[width, depth];
        int maxCourses = wingCourses;
        for (int i = 0; i < width; i++)
            for (int j = 0; j < depth; j++)
            {
                if (!built[i, j]) continue;
                int c = wingCourses + (extraCourses?[i, j] ?? 0);
                coursesOf[i, j] = c;
                if (c > maxCourses) maxCourses = c;
            }

        var paintMap = new Dictionary<int, int>();
        var compact = new CompactData { V = 9, Types = types, Buildings = buildings, Connections = connections };

        void PaintPiece(int idx1, int col24)
        {
            int tIdx = (int)buildings[idx1 - 1][0] - 1;
            if (Catalog.Data.Items.TryGetValue(types[tIdx], out var it) && it.Paintable)
                paintMap[idx1] = col24 & 0xFFFFFF;
        }

        // 1. Full terrace foundation platform: lakes blue, red carpet accent, courtyards/buildings stone paving
        var foundAt = new Dictionary<(int i, int j), int>();
        for (int i = 0; i < width; i++)
            for (int j = 0; j < depth; j++)
            {
                double lx = (i - ai) * GRID, ly = (j - aj) * GRID;
                if (trim && !built[i, j] && !water[i, j] && !accent[i, j]) continue;
                int fidx = Add(IsCut(i,j) ? triBase : foundationId, lx, ly, 0, Rotation(i,j));
                foundAt[(i, j)] = fidx;
                int col = water[i, j] ? waterColor24 : (accent[i, j] ? accentColor24 : foundationColor24);
                PaintPiece(fidx, col);
            }
        compact.Anchor = foundAt[(ai, aj)]; // front-center foundation under main entrance axis

        // 2. Perimeter & clerestory walls on built cells (one wall per cell edge per course -> never duplicates)
        var diagonalAt = new Dictionary<(int x, int y, int course), int>();
        var wallAt = new Dictionary<(int s, string ek, int i, int j), int>();
        for (int i = 0; i < width; i++)
            for (int j = 0; j < depth; j++)
            {
                if (!built[i, j]) continue;
                int courses = coursesOf[i, j];
                if (IsCut(i,j))
                {
                    var angle = BlueprintEditor.YawQuat(cuts![(i,j)] + 45);
                    int parent = foundAt[(i,j)];
                    for (int s = 0; s < courses; s++)
                    {
                        int piece = Add(diagonal, (i-ai)*GRID, (j-aj)*GRID, s*FLOOR_H, angle);
                        diagonalAt[(i,j,s)] = piece;
                        if (s == 0) Both(parent, piece, 13, "100", "100", 9, "100", "100");
                        else Both(parent, piece, 8, "101", "100", 9, "100", "101");
                        parent = piece;
                    }
                }
                foreach (var (ek, ed) in Edges)
                {
                    int ni = i + ed.Dx, nj = j + ed.Dy;
                    bool nbBuilt = ni >= 0 && ni < width && nj >= 0 && nj < depth && built[ni, nj];
                    if (IsCut(i,j) && !nbBuilt) continue;
                    int nbCourses = nbBuilt ? coursesOf[ni, nj] : 0;
                    int sStart = Math.Min(courses, nbCourses); // above lower neighbor roof -> clerestory only

                    for (int s = sStart; s < courses; s++)
                    {
                        double lx = (i - ai) * GRID + ed.Dx * EDGE;
                        double ly = (j - aj) * GRID + ed.Dy * EDGE;
                        double z = s * FLOOR_H;
                        string bid = wallId;
                        bool isGroundCourse = (s % subW) == 0;
                        bool isDoor = s == 0 && !nbBuilt && ek == "-Y" && entrances.Contains((i, j));
                        if (isDoor) bid = doorId;
                        else if (windows && isGroundCourse) bid = windowId;

                        double[] q = ed.Yaw90 ? QYaw90 : QIdent;
                        if (detail == "station" && !isDoor && windows && (i == 1 || i == width-2 || j == 1 || j == depth-2))
                            bid = Canon("Glass_wall");
                        if (detail == "cloister" && nbCourses == 0 && s == 0 && (i == 1 || i == width-2) && ed.Dx != 0)
                            bid = doorId;
                        // Split decorative panel (triangle wall + reverse glass pane) goes on the TOP course only.
                        // Both halves are classified support_terminal by SBB's router, so nothing may be stacked on
                        // them: a ground-course split would block the whole wall column above it from unlocking
                        // (SBB then defers the walls, or unlocks them from the slab above, producing inverted waves).
                        bool split = false; // triangle-wall split replaces a structural wall with support_terminal pieces, which blocks the support gate; disabled
                        int widx = Add(split ? panel : bid, lx, ly, z, q);
                        wallAt[(s, ek, i, j)] = widx;
                        PaintPiece(widx, wallColor24);

                        int fidx = foundAt[(i, j)];
                        if (split)
                        {
                            int pane = Add(glass, lx, ly, z, q);
                            Both(fidx, pane, ed.Prop, ed.FSlot, "1", 7, "1", ed.FSlot);
                            Both(widx, pane, 7, "1", "1", 7, "1", "1");
                            wallAt[(s, ek, i, j)] = pane;
                        }
                        Both(fidx, widx, ed.Prop, ed.FSlot, "1", 7, "1", ed.FSlot);
                        if (wallAt.TryGetValue((s - 1, ek, i, j), out int lowIdx))
                            Both(lowIdx, widx, 6, "0", "1", 7, "1", "0");
                    }
                }
            }

        if (storeys && floors > 1)
        {
            // A clear parallel lane lets the player return to the next flight.
            var flight = new List<(int i, int j)>();
            bool alongX = false;
            if (stairs)
            {
                foreach (var start in cells.OrderByDescending(p => p.j).ThenBy(p => p.i))
                {
                    foreach (bool horizontal in new[] { true, false })
                    {
                        (int i, int j) At(int step, int side) => horizontal
                            ? (start.i + step, start.j + side)
                            : (start.i + side, start.j + step);
                        bool Inside((int i, int j) p) => p.i >= 0 && p.i < width &&
                            p.j >= 0 && p.j < depth && built[p.i, p.j] && coursesOf[p.i,p.j] >= wingCourses && !IsCut(p.i,p.j);
                        int length = Math.Max(3, subW + 1);
                        var path = Enumerable.Range(0, length);
                        if (!path.All(k => Inside(At(k, 0)))) continue;
                        if (!new[] { -1, 1 }.Any(side => path.All(k => Inside(At(k, side))))) continue;
                        if (entrances.Contains(start)) continue;
                        flight = path.Select(k => At(k, 0)).ToList();
                        alongX = horizontal;
                        break;
                    }
                    if (flight.Count > 0) break;
                }
                if (flight.Count == 0)
                    throw new InvalidOperationException("楼梯需要更长的连续空间，请降低层高、加大房型或关闭楼梯。");
            }
            double[] rotation = alongX ? new double[] { 0, 0, 1, 0 } : new double[] { 0, 0, 0.7071068, -0.7071068 };
            var support = foundAt;
            string stairId = Canon(Catalog.Pick(material, "stairs") ?? "Stone_stair");
            for (int level = 1; level < floors; level++)
            {
                int offset = subW == 1 ? (level - 1) % 2 : 0;
                double z = level * subW * FLOOR_H;
                var slab = new Dictionary<(int i, int j), int>();
                foreach (var pos in cells)
                {
                    if (coursesOf[pos.i,pos.j] <= level * subW) continue;
                    if (stairs && pos == flight[offset + subW - 1]) continue;
                    slab[pos] = Add(IsCut(pos.i,pos.j) ? triRoof : roofId, (pos.i - ai) * GRID, (pos.j - aj) * GRID, z, Rotation(pos.i,pos.j));
                    if (diagonalAt.TryGetValue((pos.i,pos.j,level * subW - 1), out int lower))
                        Both(lower, slab[pos], 8, "101", "100", 13, "100", "101");
                    PaintPiece(slab[pos], foundationColor24);
                }
                if (stairs)
                {
                    int parent = support[flight[offset]];
                    for (int step = 0; step < subW; step++)
                    {
                        var pos = flight[offset + step];
                        int part = Add(stairId, (pos.i - ai) * GRID, (pos.j - aj) * GRID,
                            z - (subW - step) * FLOOR_H, rotation);
                        Conn(parent, part, 1, "<nil>", "<nil>");
                        parent = part;
                    }
                }
                support = slab;
            }
        }
        // 3. Roof slabs at top of each building block (flat by default, pyramid when forced)
        bool usePyramid = roofMode == "pyramid" && pyramidId != null;
        for (int i = 0; i < width; i++)
            for (int j = 0; j < depth; j++)
            {
                if (!built[i, j]) continue;
                double lx = (i - ai) * GRID, ly = (j - aj) * GRID;
                double z = coursesOf[i, j] * FLOOR_H;
                int ridx = Add(IsCut(i,j) ? triRoof : usePyramid && !lantern ? pyramidId! : roofId, lx, ly, z, Rotation(i,j));
                if (diagonalAt.TryGetValue((i,j,coursesOf[i,j]-1), out int last))
                    Both(last, ridx, 8, "101", "100", 13, "100", "101");
                PaintPiece(ridx, roofColor24);
                if (detail == "citadel" && !usePyramid && j < 3 && (i < 3 || i >= width-3))
                {
                    int localX = i < 3 ? i : i - (width-3);
                    foreach (var edge in Edges.Values)
                    {
                        if (localX+edge.Dx is >= 0 and <= 2 && j+edge.Dy is >= 0 and <= 2) continue;
                        string parapet = (localX+j)%2==0 ? wallId : Canon(Catalog.Pick(material,"fence") ?? "Ancient_Fence");
                        Add(parapet,lx+edge.Dx*EDGE,ly+edge.Dy*EDGE,z,edge.Yaw90 ? QYaw90 : QIdent);
                    }
                }
                if (detail == "basilica" && !usePyramid && coursesOf[i,j] == maxCourses)
                    Add(Canon("Glass_PyramidRoof"),lx,ly,z,QIdent);
            }

        if (lantern)
        {
            // Inset octagonal lantern room on the flat roof. Keep all corners on full slabs.
            int inset = Math.Min(width, depth) >= 9 ? 2 : 1;
            int cut = Math.Min(width - 2 * inset, depth - 2 * inset) / 3;
            int top = wingCourses + 2;
            for (int x = inset; x < width - inset; x++)
            for (int y = inset; y < depth - inset; y++)
            {
                int side = Math.Min(x, width - 1 - x) - inset;
                int end = Math.Min(y, depth - 1 - y) - inset;
                if (side + end < cut - 1) continue;
                double px = (x - ai) * GRID, py = (y - aj) * GRID;
                bool bevel = side + end == cut - 1;
                int angle = x < width / 2 ? (y < depth / 2 ? 0 : 270) : (y < depth / 2 ? 90 : 180);
                if (bevel)
                {
                    int bottom = Add(windows ? "Glass_DiagonalWall" : diagonal, px, py, wingCourses * FLOOR_H, BlueprintEditor.YawQuat(angle + 45));
                    int upper = Add(diagonal, px, py, (top - 1) * FLOOR_H, BlueprintEditor.YawQuat(angle + 45));
                    Both(bottom, upper, 8, "101", "100", 9, "100", "101");
                    int cap = Add(triRoof, px, py, top * FLOOR_H, BlueprintEditor.YawQuat(angle));
                    Both(upper, cap, 8, "101", "100", 13, "100", "101");
                    continue;
                }
                foreach (var edge in Edges.Values)
                {
                    int nx = x + edge.Dx, ny = y + edge.Dy;
                    if (nx >= inset && nx < width - inset && ny >= inset && ny < depth - inset) continue;
                    double wx = px + edge.Dx * EDGE, wy = py + edge.Dy * EDGE;
                    var rot = edge.Yaw90 ? QYaw90 : QIdent;
                    int lower = Add(windows ? Canon("Glass_wall") : wallId, wx, wy, wingCourses * FLOOR_H, rot);
                    int upper = Add(wallId, wx, wy, (top - 1) * FLOOR_H, rot);
                    Both(lower, upper, 6, "0", "1", 7, "1", "0");
                }
                bool crown = side >= 1 && end >= 1;
                Add(crown && usePyramid ? pyramidId! : roofId, px, py, top * FLOOR_H, QIdent);
            }
            maxCourses = top;
        }
        compact.Paints = paintMap.OrderBy(kv => kv.Key).Select(kv => new[] { kv.Key, kv.Value }).ToList();
        // Rewrite saved connections to native connector adjacency (no upper-wall-to-ground shortcuts,
        // real slab/wall/pillar stacking) so SBB's support gate can schedule every wave.
        NativeLinks.Rebuild(compact);
        var (ok, err) = Generator.Validate(compact);
        if (!ok) throw new InvalidOperationException("平面重建蓝图校验未通过：" + err);

        return new BuildResult
        {
            Compact = compact,
            BuildingCount = compact.Buildings.Count,
            TypeCount = compact.Types.Count,
            ConnectionCount = compact.Connections.Count,
            FootprintW = width * GRID,
            FootprintD = depth * GRID,
            HeightCm = maxCourses * FLOOR_H,
            AnchorCorner = "front_center",
        };
    }

    private static (int i, int j) FindAnchor(bool[,] built, bool trim)
    {
        int center = built.GetLength(0) / 2;
        if (trim)
        {
            for (int y = 0; y < built.GetLength(1); y++)
            for (int offset = 0; offset <= center; offset++)
            {
                if (built[center - offset, y]) return (center - offset, y);
                if (center + offset < built.GetLength(0) && built[center + offset, y]) return (center + offset, y);
            }
        }
        return (center, 0);
    }

    /// <summary>Draw top-down reconstruction map (image-top = back/north +Y, bottom = front/-Y with anchor dot).</summary>
    public static DrawingImage RenderPlanMap(ReferenceAnalysisResult a, double width, double height)
    {
        var vis = new DrawingVisual();
        using (var dc = vis.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x16, 0x1E, 0x2B)), null, new Rect(0, 0, width, height));
            if (a.PlanBuilt == null || a.PlanWater == null || a.PlanAccent == null) return new DrawingImage(vis.Drawing);
            int gw = a.PlanWidth, gd = a.PlanDepth;
            double cell = Math.Min((width - 60) / (double)gw, (height - 100) / (double)gd);
            double ox = (width - gw * cell) / 2.0, oy = 64 + (height - 100 - gd * cell) / 2.0;
            var brushWall = new SolidColorBrush(PaintHelper.Color24ToColor(a.WallColor24));
            var brushWater = new SolidColorBrush(a.WaterColor24.HasValue ? PaintHelper.Color24ToColor(a.WaterColor24.Value) : Color.FromRgb(0x9C, 0xC2, 0xD7));
            var brushAccent = new SolidColorBrush(a.AccentColor24.HasValue ? PaintHelper.Color24ToColor(a.AccentColor24.Value) : Color.FromRgb(0xB0, 0x3A, 0x2E));
            var brushCourt = new SolidColorBrush(Color.FromRgb(0x2B, 0x3A, 0x50));
            var gridPen = new Pen(new SolidColorBrush(Color.FromRgb(0x3C, 0x4E, 0x66)), 1);

            for (int i = 0; i < gw; i++)
                for (int jw = 0; jw < gd; jw++)
                {
                    double rx = ox + i * cell, ry = oy + (gd - 1 - jw) * cell;
                    var br = a.PlanWater[i, jw] ? brushWater : (a.PlanAccent[i, jw] ? brushAccent : (a.PlanBuilt[i, jw] ? brushWall : brushCourt));
                    dc.DrawRectangle(br, gridPen, new Rect(rx, ry, cell, cell));
                }
            var anchor = FindAnchor(a.PlanBuilt, a.TrimPlan);
            double ax = ox + (anchor.i + 0.5) * cell, ay = oy + (gd - anchor.j - 0.5) * cell;
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x3D)), new Pen(Brushes.Black, 1.5), new Point(ax, ay), 6, 6);
            var font = new Typeface("Microsoft YaHei UI");
            var tf = new FormattedText("上方为后方 · 黄点为锚点 · 浅色为建筑 · 蓝格为水池 · 红格为红毯",
                System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, font, 15, Brushes.White, 1.0);
            dc.DrawText(tf, new Point(24, height - 28));
        }
        var di = new DrawingImage(vis.Drawing);
        di.Freeze();
        return di;
    }

    private static string Canon(string bid) => Catalog.CanonicalKey(bid) ?? bid;

    private static double Round3(double v)
    {
        double r = Math.Floor(v * 1000 + 0.5) / 1000.0;
        return Math.Abs(r) < 0.0005 ? 0 : r;
    }
}







