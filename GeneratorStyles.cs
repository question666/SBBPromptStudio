namespace SBBPromptStudioApp;

/// <summary>
/// Styled building templates derived from real player SBB blueprints:
/// - modern: 退台体量 + 玻璃幕墙带 + 大挑台地基底盘 + 外廊立柱 + 挑檐平屋顶天窗 (from 青花瓷 / 水镜别墅)
/// - colonnade: 叠高门洞外廊柱廊 + 每层高外挑环绕楼板露台 (from 两层海边别墅)
/// - quad_platform: 东南西北四座切角八角地基台 + 十字与斜向连桥 + 玻璃护边 (from 四联终端)
/// All produce native Schema 9 compact data compatible with SBB placement.
/// </summary>
public static partial class Generator
{
    private sealed class StyleCtx
    {
        public readonly List<string> Types = new();
        public readonly Dictionary<string, int> TypeIndex = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<double[]> Buildings = new();
        public readonly List<object[]> Connections = new();
        private readonly HashSet<string> _connSeen = new();
        public int Anchor = 1;
        public int Ai, Aj;

        public int EnsureType(string bid)
        {
            string canon = Catalog.CanonicalKey(bid) ?? bid;
            if (!TypeIndex.TryGetValue(canon, out int idx))
            {
                Types.Add(canon);
                idx = Types.Count;
                TypeIndex[canon] = idx;
            }
            return idx;
        }

        public int Add(string bid, double lx, double ly, double lz, double[] q)
        {
            int ti = EnsureType(bid);
            Buildings.Add(new double[] { ti, Round3(lx), Round3(ly), Round3(lz), q[0], q[1], q[2], q[3] });
            return Buildings.Count;
        }

        public void Conn(int si, int ti, int prop, string sc, string tc)
        {
            string key = $"{si}|{ti}|{prop}|{sc}|{tc}";
            if (!_connSeen.Add(key)) return;
            Connections.Add(new object[] { si, ti, prop, sc, tc });
        }

        public void Both(int si, int ti, int propF, string scF, string tcF, int propR, string scR, string tcR)
        {
            Conn(si, ti, propF, scF, tcF);
            Conn(ti, si, propR, scR, tcR);
        }

        public BuildResult Finish(string name, double heightCm)
        {
            double minX = Buildings.Min(b => b[1]), maxX = Buildings.Max(b => b[1]);
            double minY = Buildings.Min(b => b[2]), maxY = Buildings.Max(b => b[2]);
            var c = new CompactData
            {
                V = 9, Types = Types, Buildings = Buildings, Anchor = Anchor, Connections = Connections,
            };
            return new BuildResult
            {
                Compact = c,
                BuildingCount = Buildings.Count,
                TypeCount = Types.Count,
                ConnectionCount = Connections.Count,
                FootprintW = (int)Math.Round(maxX - minX + GRID),
                FootprintD = (int)Math.Round(maxY - minY + GRID),
                HeightCm = (int)Math.Round(heightCm),
                AnchorCorner = name,
            };
        }
    }

    private static double[] YawQ(double deg) => BlueprintEditor.YawQuat(deg);

    private static BuildResult BuildStyledTemplate(BuildParams p) => p.Style switch
    {
        "cloister" or "citadel" or "basilica" or "lantern" or "prow" or "butterfly" or "station" or "harbor" => BuildLandmark(p),
        "arena" => BuildArena(p),
        "pagoda" => BuildPagoda(p),
        "sea_keep" => BuildSeaKeep(p),
        "modern" => BuildModernTerrace(p),
        "colonnade" => BuildColonnadeVeranda(p),
        "quad_platform" => BuildQuadTerminalPlatform(p),
        _ => throw new InvalidOperationException("未知模板风格：" + p.Style),
    };

    private static void ComputeStyleStairs(
        StyleCtx ctx, int ri0, int ri1, int rj0, int rj1, int floors, int subW, string doorSide, string material,
        Func<int, int, int> groundOrSlabAt, Dictionary<int, HashSet<(int i, int j)>> holesBySlab,
        List<(int FloorIdx, List<(int i, int j, double z, double[] q)> Steps)> stairChains)
    {
        if (floors <= 1 || subW < 1) return;
        int w = ri1 - ri0 + 1, d = rj1 - rj0 + 1;
        double floorH = subW * FLOOR_H;
        string stairsId = Catalog.Pick(material, "stairs") ?? "Stone_stair";

        var axisCandidates = w >= d ? new[] { (true, w, d), (false, d, w) } : new[] { (false, d, w), (true, w, d) };
        bool found = false, planAxisX = true, planForward = true;
        int planS0 = 0, planLaneA = 0, planLaneB = 1, planL = 0;

        foreach (bool wantForward in new[] { true, false })
        {
            if (!wantForward && subW < 2) continue;
            foreach (var (ax, L, P) in axisCandidates)
            {
                if (P < 1) continue;
                if (wantForward)
                {
                    int needL = subW == 1 ? 3 : subW + 1;
                    if (L < needL) continue;
                }
                else
                {
                    if (L < subW || P < 4) continue;
                }
                found = true; planAxisX = ax; planForward = wantForward; planL = L;
                if (wantForward)
                {
                    planS0 = 0;
                    int perpLanes = Math.Min(2, P);
                    bool avoidLowPerp = (ax && doorSide == "front") || (!ax && doorSide == "left");
                    int lp0 = perpLanes == 1 ? (avoidLowPerp && P >= 2 ? 1 : 0) : (avoidLowPerp ? P - 2 : 0);
                    planLaneA = lp0;
                    planLaneB = perpLanes == 2 ? lp0 + 1 : lp0;
                }
                else
                {
                    planS0 = Math.Max(0, (L - subW) / 2);
                    planLaneA = 1; planLaneB = 2;
                }
                break;
            }
            if (found) break;
        }

        if (!found) return; // House too compact for auto stairs: skip stairs cleanly instead of failing whole build

        (int i, int j) ToIJ(int along, int perp) => planAxisX ? (ri0 + along, rj0 + perp) : (ri0 + perp, rj0 + along);
        double[] qUp = planAxisX ? new double[] { 0, 0, 1, 0 } : new double[] { 0, 0, 0.7071068, -0.7071068 };
        var lanes = planLaneA == planLaneB ? new[] { planLaneA } : new[] { planLaneA, planLaneB };
        var firstParent = new Dictionary<(int i, int j), int>();

        for (int f = 0; f < floors - 1; f++)
        {
            int sStart = planForward ? planS0 + (subW == 1 ? f % 2 : 0) : planS0;
            double zFloor = f * floorH;
            foreach (int lp in lanes)
            {
                var steps = new List<(int i, int j, double z, double[] q)>();
                for (int k = 0; k < subW; k++)
                {
                    var (ci, cj) = ToIJ(sStart + k, lp);
                    steps.Add((ci, cj, zFloor + k * FLOOR_H, qUp));
                }
                stairChains.Add((f, steps));
            }
            int holeAlong = sStart + subW - 1;
            if (!holesBySlab.TryGetValue(f + 1, out var hs))
            {
                hs = new HashSet<(int i, int j)>();
                holesBySlab[f + 1] = hs;
            }
            foreach (int lp in lanes)
            {
                var (hi, hj) = ToIJ(holeAlong, lp);
                hs.Add((hi, hj));
            }
        }
    }

    private static void PlaceStyleStairs(
        StyleCtx ctx, string material,
        List<(int FloorIdx, List<(int i, int j, double z, double[] q)> Steps)> stairChains,
        Func<int, int, int> groundOrSlabAt)
    {
        string stairsId = Catalog.Pick(material, "stairs") ?? "Stone_stair";
        foreach (var (floorIdx, steps) in stairChains)
        {
            int prevIdx = 0;
            foreach (var (ci, cj, sz, sq) in steps)
            {
                int sidx = ctx.Add(stairsId, (ci - ctx.Ai) * GRID, (cj - ctx.Aj) * GRID, sz, sq);
                int parentIdx = prevIdx > 0 ? prevIdx : groundOrSlabAt(ci, cj);
                if (parentIdx <= 0) parentIdx = ctx.Anchor;
                ctx.Conn(parentIdx, sidx, 1, "<nil>", "<nil>");
                prevIdx = sidx;
            }
        }
    }

    private static BuildResult BuildModernTerrace(BuildParams p)
    {
        int W = p.W, D = p.D, Floors = p.Floors, subW = p.FloorHeightGrids;
        double floorH = subW * FLOOR_H;
        var ctx = new StyleCtx { Ai = 0, Aj = 0 };
        switch (p.Anchor)
        {
            case "front_right": ctx.Ai = W - 1; break;
            case "back_left": ctx.Aj = D - 1; break;
            case "back_right": ctx.Ai = W - 1; ctx.Aj = D - 1; break;
        }

        string foundationId = Catalog.Pick(p.Material, "foundation") ?? "SF_foundation";
        string borderFoundId = (p.Material is "sf" or "glass")
            ? (Catalog.Pick("ancient", "foundation") ?? foundationId) : foundationId;
        string roofId = Catalog.Pick(p.Material, "roof") ?? "SF_roof";
        string wallId = Catalog.Pick(p.Material, "wall") ?? "SF_wall";
        string glassWallId = Catalog.Pick("glass", "wall") ?? "Glass_wall";
        string glassRoofId = Catalog.Pick("glass", "roof") ?? "Glass_roof";
        string doorId = Catalog.Pick(p.Material, "door_wall") ?? wallId;
        string pillarId = Catalog.Pick(p.Material, "pillar") ?? "SF_Pillars";
        string fenceId = Catalog.Pick(p.Material, "fence") ?? "Ancient_Fence";

        var podiumFound = new Dictionary<(int i, int j), int>();
        for (int i = -1; i <= W; i++)
            for (int j = -1; j <= D; j++)
            {
                bool ring = i == -1 || i == W || j == -1 || j == D;
                int idx = ctx.Add(ring ? borderFoundId : foundationId, (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, 0, QIdent);
                podiumFound[(i, j)] = idx;
                if (i == ctx.Ai && j == ctx.Aj) ctx.Anchor = idx;
            }

        // Ground floor covers [0..W-1]x[0..D-1]; upper floors step back 1 cell on left/right X when W >= 4
        (int i0, int i1, int j0, int j1) RectOf(int f)
            => (f == 0 || W < 4) ? (0, W - 1, 0, D - 1) : (1, W - 2, 0, D - 1);

        string doorEdgeDir = p.DoorSide switch { "front" => "-Y", "back" => "+Y", "left" => "-X", "right" => "+X", _ => "-Y" };

        // Interior stairwell planning inside intersection rectangle of all floor rectangles
        var holesBySlab = new Dictionary<int, HashSet<(int i, int j)>>();
        var stairChains = new List<(int FloorIdx, List<(int i, int j, double z, double[] q)> Steps)>();
        var rLast = RectOf(Floors - 1);
        int ii0 = Math.Max(0, rLast.i0), ii1 = Math.Min(W - 1, rLast.i1);
        int ij0 = Math.Max(0, rLast.j0), ij1 = Math.Min(D - 1, rLast.j1);

        var slabMap = new Dictionary<int, Dictionary<(int i, int j), int>>();
        int GroundOrSlab(int ci, int cj)
        {
            if (slabMap.TryGetValue(0, out var g0) && g0.TryGetValue((ci, cj), out int gf)) return gf;
            for (int f = slabMap.Keys.DefaultIfEmpty(0).Max(); f >= 1; f--)
                if (slabMap.TryGetValue(f, out var sm) && sm.TryGetValue((ci, cj), out int si)) return si;
            return podiumFound.TryGetValue((ci, cj), out int pf) ? pf : ctx.Anchor;
        }

        if (p.Stairs && Floors > 1)
            ComputeStyleStairs(ctx, ii0, ii1, ij0, ij1, Floors, subW, p.DoorSide, p.Material, GroundOrSlab, holesBySlab, stairChains);

        // Perimeter wall courses for all floors
        int wallCoursesTotal = Floors * subW;
        var cellWall = new List<Dictionary<string, int>>(wallCoursesTotal);
        for (int s = 0; s < wallCoursesTotal; s++)
        {
            int f = s / subW, kSub = s % subW;
            double z = f * floorH + kSub * FLOOR_H;
            var (i0, i1, j0, j1) = RectOf(f);
            var dict = new Dictionary<string, int>();
            cellWall.Add(dict);

            void PlaceEdgeWall(int i, int j, string edgeKey)
            {
                var ed = Edges[edgeKey];
                double lx = (i - ctx.Ai) * GRID + ed.Dx * EDGE;
                double ly = (j - ctx.Aj) * GRID + ed.Dy * EDGE;
                int pos = (edgeKey == "-Y" || edgeKey == "+Y") ? i : j;
                bool doorCol = f == 0 && edgeKey == doorEdgeDir && pos == ((edgeKey == "-Y" || edgeKey == "+Y") ? W / 2 : D / 2);
                bool corner = (i == i0 || i == i1) && (j == j0 || j == j1);

                string bid;
                if (doorCol && kSub == 0) bid = doorId;
                else if (doorCol || !p.Windows || corner) bid = wallId;
                else if (f == 0) bid = (pos % 4 is 1 or 2) ? glassWallId : wallId;
                else bid = glassWallId;

                double[] q = ed.Yaw90 ? QYaw90 : QIdent;
                int widx = ctx.Add(bid, lx, ly, z, q);
                dict[$"{edgeKey}:{i}:{j}"] = widx;
                int fidx = podiumFound[(i, j)];
                ctx.Both(fidx, widx, ed.Prop, ed.FSlot, "1", 7, "1", ed.FSlot);
            }

            for (int i = i0; i <= i1; i++) { PlaceEdgeWall(i, j0, "-Y"); PlaceEdgeWall(i, j1, "+Y"); }
            for (int j = j0; j <= j1; j++) { PlaceEdgeWall(i0, j, "-X"); PlaceEdgeWall(i1, j, "+X"); }
        }

        for (int s = 0; s < wallCoursesTotal - 1; s++)
            foreach (var key in cellWall[s].Keys.OrderBy(k => k, StringComparer.Ordinal))
                if (cellWall[s + 1].TryGetValue(key, out int highIdx))
                    ctx.Both(cellWall[s][key], highIdx, 6, "0", "1", 7, "1", "0");

        // Outer apron colonnade pillars + veranda roof ring at Z = floorH over podium outer ring
        int[] ringI = Enumerable.Range(-1, W + 2).ToArray();
        int[] ringJ = Enumerable.Range(-1, D + 2).ToArray();
        foreach (var (edgeKey, cells) in new[]
        {
            ("-Y", ringI.Select(i => (i, j: -1, horizontal: true))),
            ("+Y", ringI.Select(i => (i, j: D, horizontal: true))),
            ("-X", ringJ.Select(j => (i: -1, j, horizontal: false))),
            ("+X", ringJ.Select(j => (i: W, j, horizontal: false))),
        })
        {
            var ed = Edges[edgeKey];
            foreach (var (i, j, _) in cells)
            {
                double lx = (i - ctx.Ai) * GRID + ed.Dx * EDGE;
                double ly = (j - ctx.Aj) * GRID + ed.Dy * EDGE;
                double[] q = ed.Yaw90 ? QYaw90 : QIdent;
                int prev = podiumFound[(i, j)];
                for (int k = 0; k < subW; k++)
                {
                    int pi = ctx.Add(pillarId, lx, ly, k * FLOOR_H, q);
                    ctx.Both(prev, pi, k == 0 ? ed.Prop : 6, k == 0 ? ed.FSlot : "0", "1", 7, "1", k == 0 ? ed.FSlot : "0");
                    prev = pi;
                }
            }
        }
        for (int i = -1; i <= W; i++)
            for (int j = -1; j <= D; j++)
                if (i == -1 || i == W || j == -1 || j == D)
                    ctx.Add(roofId, (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, floorH, QIdent);

        // Intermediate floor slabs on previous floor footprint (creating outdoor setback terraces on X sides)
        for (int f = 1; f <= Floors - 1; f++)
        {
            double z = f * floorH;
            var (i0, i1, j0, j1) = RectOf(f - 1);
            var sm = new Dictionary<(int i, int j), int>();
            slabMap[f] = sm;
            HashSet<(int i, int j)>? holeSet = holesBySlab.TryGetValue(f, out var hs) ? hs : null;
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j1; j++)
                {
                    if (holeSet != null && holeSet.Contains((i, j))) continue;
                    sm[(i, j)] = ctx.Add(roofId, (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, z, QIdent);
                }
            // Side terrace balcony railings on exposed outer X slab lips where upper floor is inset (zero overlap with upper walls)
            if (p.FenceTerrace)
            {
                var rNext = RectOf(f);
                for (int j = j0; j <= j1; j++)
                {
                    if (rNext.i0 > i0) ctx.Add(fenceId, (i0 - ctx.Ai) * GRID - EDGE, (j - ctx.Aj) * GRID, z, QIdent);
                    if (rNext.i1 < i1) ctx.Add(fenceId, (i1 - ctx.Ai) * GRID + EDGE, (j - ctx.Aj) * GRID, z, QIdent);
                }
            }
        }

        // Top roof: 1-cell overhang beyond top wall rectangle + glass skylight strip + parapet fence
        double topRoofZ = Floors * floorH;
        var rTop = RectOf(Floors - 1);
        int ti0 = rTop.i0 - 1, ti1 = rTop.i1 + 1, tj0 = rTop.j0 - 1, tj1 = rTop.j1 + 1;
        if (p.Roof == "pyramid")
        {
            string pyrId = Catalog.Pick(p.Material, "pyramid_roof") ?? roofId;
            for (int i = ti0; i <= ti1; i++)
                for (int j = tj0; j <= tj1; j++)
                {
                    bool inner = i >= rTop.i0 && i <= rTop.i1 && j >= rTop.j0 && j <= rTop.j1;
                    ctx.Add(inner ? pyrId : roofId, (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, topRoofZ, QIdent);
                }
        }
        else
        {
            int skyJ = (rTop.j0 + rTop.j1) / 2;
            for (int i = ti0; i <= ti1; i++)
                for (int j = tj0; j <= tj1; j++)
                {
                    bool sky = j == skyJ && i >= rTop.i0 && i <= rTop.i1 && i >= ti0 + 1 && i <= ti1 - 1;
                    ctx.Add(sky ? glassRoofId : roofId, (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, topRoofZ, QIdent);
                }
        }
        if (p.FenceTerrace)
        {
            for (int i = ti0; i <= ti1; i++)
            {
                ctx.Add(fenceId, (i - ctx.Ai) * GRID, (tj0 - ctx.Aj) * GRID - EDGE, topRoofZ, QYaw90);
                ctx.Add(fenceId, (i - ctx.Ai) * GRID, (tj1 - ctx.Aj) * GRID + EDGE, topRoofZ, QYaw90);
            }
            for (int j = tj0; j <= tj1; j++)
            {
                ctx.Add(fenceId, (ti0 - ctx.Ai) * GRID - EDGE, (j - ctx.Aj) * GRID, topRoofZ, QIdent);
                ctx.Add(fenceId, (ti1 - ctx.Ai) * GRID + EDGE, (j - ctx.Aj) * GRID, topRoofZ, QIdent);
            }
        }

        PlaceStyleStairs(ctx, p.Material, stairChains, GroundOrSlab);
        if (p.Palbox)
        {
            var used = new HashSet<(int i, int j)>();
            foreach (var (f, steps) in stairChains) if (f == 0) foreach (var s in steps) used.Add((s.i, s.j));
            bool placedBox = false;
            for (int radius = 0; radius <= Math.Max(W, D) && !placedBox; radius++)
                for (int i = W / 2 - radius; i <= W / 2 + radius && !placedBox; i++)
                    for (int j = D / 2 - radius; j <= D / 2 + radius && !placedBox; j++)
                        if (i >= 0 && i < W && j >= 0 && j < D && !used.Contains((i, j)))
                        {
                            ctx.Add("PalBoxV2", (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, 0, QIdent);
                            placedBox = true;
                        }
        }

        return ctx.Finish(p.Anchor, Floors * floorH + (p.Roof == "pyramid" ? 150 : 0));
    }

    private static BuildResult BuildColonnadeVeranda(BuildParams p)
    {
        int W = p.W, D = p.D, Floors = p.Floors, subW = p.FloorHeightGrids;
        double floorH = subW * FLOOR_H;
        var ctx = new StyleCtx { Ai = 0, Aj = 0 };
        switch (p.Anchor)
        {
            case "front_right": ctx.Ai = W - 1; break;
            case "back_left": ctx.Aj = D - 1; break;
            case "back_right": ctx.Ai = W - 1; ctx.Aj = D - 1; break;
        }

        string foundationId = Catalog.Pick(p.Material, "foundation") ?? "SF_foundation";
        string roofId = Catalog.Pick(p.Material, "roof") ?? "SF_roof";
        string doorId = Catalog.Pick(p.Material, "door_wall") ?? Catalog.Pick(p.Material, "wall")!;
        string fenceId = Catalog.Pick(p.Material, "fence") ?? "Ancient_Fence";

        var cellFound = new Dictionary<(int i, int j), int>();
        for (int i = 0; i < W; i++)
            for (int j = 0; j < D; j++)
            {
                int idx = ctx.Add(foundationId, (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, 0, QIdent);
                cellFound[(i, j)] = idx;
                if (i == ctx.Ai && j == ctx.Aj) ctx.Anchor = idx;
            }

        // Stacked open DoorWall courses around the whole perimeter on every floor (veranda colonnade)
        int wallCoursesTotal = Floors * subW;
        var cellWall = new List<Dictionary<string, int>>(wallCoursesTotal);
        for (int s = 0; s < wallCoursesTotal; s++)
        {
            int f = s / subW, kSub = s % subW;
            double z = f * floorH + kSub * FLOOR_H;
            var dict = new Dictionary<string, int>();
            cellWall.Add(dict);
            void PlaceDoor(int i, int j, string edgeKey)
            {
                var ed = Edges[edgeKey];
                double lx = (i - ctx.Ai) * GRID + ed.Dx * EDGE;
                double ly = (j - ctx.Aj) * GRID + ed.Dy * EDGE;
                double[] q = ed.Yaw90 ? QYaw90 : QIdent;
                int widx = ctx.Add(doorId, lx, ly, z, q);
                dict[$"{edgeKey}:{i}:{j}"] = widx;
                ctx.Both(cellFound[(i, j)], widx, ed.Prop, ed.FSlot, "1", 7, "1", ed.FSlot);
            }
            for (int i = 0; i < W; i++) { PlaceDoor(i, 0, "-Y"); PlaceDoor(i, D - 1, "+Y"); }
            for (int j = 0; j < D; j++) { PlaceDoor(0, j, "-X"); PlaceDoor(W - 1, j, "+X"); }
        }
        for (int s = 0; s < wallCoursesTotal - 1; s++)
            foreach (var key in cellWall[s].Keys.OrderBy(k => k, StringComparer.Ordinal))
                if (cellWall[s + 1].TryGetValue(key, out int highIdx))
                    ctx.Both(cellWall[s][key], highIdx, 6, "0", "1", 7, "1", "0");

        var holesBySlab = new Dictionary<int, HashSet<(int i, int j)>>();
        var stairChains = new List<(int FloorIdx, List<(int i, int j, double z, double[] q)> Steps)>();
        var slabMap = new Dictionary<int, Dictionary<(int i, int j), int>>();
        int GroundOrSlab(int ci, int cj)
        {
            for (int f = Floors - 1; f >= 1; f--)
                if (slabMap.TryGetValue(f, out var sm) && sm.TryGetValue((ci, cj), out int si)) return si;
            return cellFound.TryGetValue((ci, cj), out int pf) ? pf : ctx.Anchor;
        }
        if (p.Stairs && Floors > 1)
            ComputeStyleStairs(ctx, 0, W - 1, 0, D - 1, Floors, subW, p.DoorSide, p.Material, GroundOrSlab, holesBySlab, stairChains);

        string pyrId = Catalog.Pick(p.Material, "pyramid_roof") ?? roofId;
        // Each floor slab overhangs 1 grid on all 4 sides -> wrap-around balcony terraces with perimeter fences
        for (int f = 1; f <= Floors; f++)
        {
            double z = f * floorH;
            bool isTop = f == Floors;
            var sm = new Dictionary<(int i, int j), int>();
            slabMap[f] = sm;
            HashSet<(int i, int j)>? holeSet = !isTop && holesBySlab.TryGetValue(f, out var hs) ? hs : null;
            for (int i = -1; i <= W; i++)
                for (int j = -1; j <= D; j++)
                {
                    if (holeSet != null && holeSet.Contains((i, j))) continue;
                    bool inner = i >= 0 && i < W && j >= 0 && j < D;
                    string bid = (isTop && p.Roof == "pyramid" && inner) ? pyrId : roofId;
                    sm[(i, j)] = ctx.Add(bid, (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, z, QIdent);
                }
            if (p.FenceTerrace)
            {
                for (int i = -1; i <= W; i++)
                {
                    ctx.Add(fenceId, (i - ctx.Ai) * GRID, (-1 - ctx.Aj) * GRID - EDGE, z, QYaw90);
                    ctx.Add(fenceId, (i - ctx.Ai) * GRID, (D - ctx.Aj) * GRID + EDGE, z, QYaw90);
                }
                for (int j = -1; j <= D; j++)
                {
                    ctx.Add(fenceId, (-1 - ctx.Ai) * GRID - EDGE, (j - ctx.Aj) * GRID, z, QIdent);
                    ctx.Add(fenceId, (W - ctx.Ai) * GRID + EDGE, (j - ctx.Aj) * GRID, z, QIdent);
                }
            }
        }

        PlaceStyleStairs(ctx, p.Material, stairChains, GroundOrSlab);
        if (p.Palbox)
        {
            var used = new HashSet<(int i, int j)>();
            foreach (var (f, steps) in stairChains) if (f == 0) foreach (var s in steps) used.Add((s.i, s.j));
            bool placedBox = false;
            for (int radius = 0; radius <= Math.Max(W, D) && !placedBox; radius++)
                for (int i = W / 2 - radius; i <= W / 2 + radius && !placedBox; i++)
                    for (int j = D / 2 - radius; j <= D / 2 + radius && !placedBox; j++)
                        if (i >= 0 && i < W && j >= 0 && j < D && !used.Contains((i, j)))
                        {
                            ctx.Add("PalBoxV2", (i - ctx.Ai) * GRID, (j - ctx.Aj) * GRID, 0, QIdent);
                            placedBox = true;
                        }
        }

        return ctx.Finish(p.Anchor, Floors * floorH + (p.Roof == "pyramid" ? 150 : 0));
    }

    private static BuildResult BuildQuadTerminalPlatform(BuildParams p)
    {
        // W slider = pad half-radius in grids (3..10, preset 7 => ~15-cell octagon); D slider = bridge width (1..5, preset 3)
        int R = Math.Clamp(p.W, 3, 10);
        int bw = Math.Clamp(p.D, 1, 5);
        int halfA = (bw - 1) / 2, halfB = bw / 2;
        int off = 2 * R + 3; // hub-to-pad-center distance in grid cells (~17 for R=7, matches original)
        var ctx = new StyleCtx { Ai = 0, Aj = 0 };

        string foundationId = Catalog.Pick(p.Material, "foundation") ?? "Ancient_foundation";
        string glassWallId = Catalog.Pick("glass", "wall") ?? "Glass_wall";
        string glassDiagId = "Glass_DiagonalWall";

        int S = 2 * R - Math.Max(1, R / 2); // octagon Manhattan bound: |dx|+|dy| <= S
        var padCenters = new (int cx, int cy)[] { (0, off), (0, -off), (off, 0), (-off, 0) };
        var cells = new HashSet<(int x, int y)>();

        foreach (var (cx, cy) in padCenters)
            for (int dx = -R; dx <= R; dx++)
                for (int dy = -R; dy <= R; dy++)
                    if (Math.Abs(dx) + Math.Abs(dy) <= S)
                        cells.Add((cx + dx, cy + dy));

        int span = off + R; // flush with outer pad far edges
        // Cross bridges (width bw) along X and Y hub axes: terminate flush at W/E and N/S pad outer edges (no stray spikes)
        for (int g = -span; g <= span; g++)
            for (int k = -halfA; k <= halfB; k++)
            {
                cells.Add((g, k));
                cells.Add((k, g));
            }
        // Four diagonal inter-pad bridges along x+y=off and |x|+|y|=off lines connecting adjacent N/S pads to E/W pads
        // (form a closed ring between the 4 octagon pads without crossing the hub or extending past pads)
        for (int u = 2; u <= off - 2; u++)
        {
            foreach (var (sx, sy) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
            {
                // Two adjacent diagonals |gx|+|gy| = off and off+1 form a solid notch-free 2-wide strip
                cells.Add((sx * u, sy * (off - u)));
                cells.Add((sx * u, sy * (off - u - 1)));
            }
        }

        var cellIdx = new Dictionary<(int x, int y), int>();
        foreach (var (gx, gy) in cells.OrderBy(c => c.x).ThenBy(c => c.y))
        {
            int idx = ctx.Add(foundationId, gx * GRID, gy * GRID, 0, QIdent);
            cellIdx[(gx, gy)] = idx;
            if (gx == 0 && gy == 0) ctx.Anchor = idx;
        }
        // Anchor at hub cell (0,0)
        if (cellIdx.TryGetValue((0, 0), out int hubIdx)) ctx.Anchor = hubIdx;

        // Glass wall curb on straight outer octagon edges (skip bridge corridors so walkways stay open)
        int corridorLimitCm = (halfB + 1) * GRID;
        void CurbEdge(int gx, int gy, string edgeKey)
        {
            int nx = gx + Edges[edgeKey].Dx, ny = gy + Edges[edgeKey].Dy;
            if (cells.Contains((nx, ny))) return; // only outer octagon boundary
            double lx = gx * GRID + Edges[edgeKey].Dx * EDGE;
            double ly = gy * GRID + Edges[edgeKey].Dy * EDGE;
            // Keep cross-bridge mouths clear: skip curb segments that cross the X or Y bridge centerlines
            if (edgeKey is "-X" or "+X" && Math.Abs(ly) < corridorLimitCm) return;
            if (edgeKey is "-Y" or "+Y" && Math.Abs(lx) < corridorLimitCm) return;
            double[] q = Edges[edgeKey].Yaw90 ? QYaw90 : QIdent;
            ctx.Add(glassWallId, lx, ly, 0, q);
        }
        foreach (var (cx, cy) in padCenters)
        {
            for (int dx = -R; dx <= R; dx++)
                for (int dy = -R; dy <= R; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > S) continue;
                    int gx = cx + dx, gy = cy + dy;
                    foreach (string ek in new[] { "-X", "+X", "-Y", "+Y" }) CurbEdge(gx, gy, ek);
                }

            // Diagonal glass trim along the 4 chamfer diagonals (positions spaced 400cm along 45° lines)
            // NE and SW chamfers have slope -1; NW and SE chamfers have slope +1.
            int dxMin = S - R, dxMax = R;
            for (int dx = dxMin; dx <= dxMax; dx++)
            {
                int dy = S - dx;
                // NE corner (dx, dy)
                ctx.Add(glassDiagId, (cx + dx) * GRID, (cy + dy) * GRID, 0, YawQ(-45));
                // SW corner (-dx, -dy)
                ctx.Add(glassDiagId, (cx - dx) * GRID, (cy - dy) * GRID, 0, YawQ(-45));
                // SE corner (dx, -dy) slope +1
                ctx.Add(glassDiagId, (cx + dx) * GRID, (cy - dy) * GRID, 0, YawQ(45));
                // NW corner (-dx, dy) slope +1
                ctx.Add(glassDiagId, (cx - dx) * GRID, (cy + dy) * GRID, 0, YawQ(45));
            }
        }

        if (p.Palbox)
        {
            foreach (var (cx, cy) in padCenters)
                ctx.Add("PalBoxV2", cx * GRID, cy * GRID, 0, QIdent);
        }

        return ctx.Finish("front_left", 325);
    }
}




