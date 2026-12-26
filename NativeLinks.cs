using System.Globalization;

namespace SBBPromptStudioApp;

/// <summary>
/// Rebuilds the saved-connection graph of a generated blueprint so that it mirrors the native
/// Palworld connector adjacency produced when a player builds the same structure by hand.
///
/// Why this exists: SBB's wave planner (BlueprintWavePlanner.lua) and support gate
/// (BlueprintSupportGate.lua) walk the saved connections. Two rules decide whether a blueprint
/// can be placed at all and whether the server accepts every piece:
///   1. every piece must be reachable from the foundation roots through saved connections
///      (isolated slabs made preflight fail with "support gate blocked all remaining candidates");
///   2. the unlock waves follow shortest-path distance from the roots, and every piece must be
///      physically placeable once the previous waves exist. Linking every wall course straight
///      to its z=0 foundation (what the templates used to do) unlocked upper-floor walls in
///      wave 1, long before the wall/slab under them existed, so the server timed out on them.
///
/// Standard pieces (foundations, walls, slabs, fences, pillars) get the exact prop / slot pairs
/// observed in real in-game blueprints; anything else falls back to the native generic
/// proximity link (prop 1, slots "254"/"254") that the stock game itself writes for props.
/// </summary>
public static class NativeLinks
{
    private const int GRID = 400;
    private const long FH = 325;

    private readonly record struct Edge(char Kind, int A, int B);

    private sealed class Piece
    {
        public int Idx;
        public string Type = "";
        public string Cat = "other";
        public double X, Y, Z;
        public int I, J;                 // grid cell for centre pieces
        public Edge Edge;                // edge line for wall-like / fence pieces
        public bool HasEdge;
    }

    private static readonly int[] Dx = { 1, -1, 0, 0 };
    private static readonly int[] Dy = { 0, 0, -1, 1 };
    private static readonly int[] DProp = { 2, 3, 4, 5 };
    private static readonly string[] DSlot = { "5", "4", "2", "3" };
    // Slot of the neighbour cell facing back toward this cell, indexed by direction (+X,-X,-Y,+Y).
    private static readonly string[] OppSlot = { "4", "5", "3", "2" };
    private static readonly int[] OppDir = { 1, 0, 3, 2 };

    private static bool Near(double a, double b, double eps = 0.51) => Math.Abs(a - b) <= eps;

    private static string CategoryOf(string type, string role)
    {
        string r = role.ToLowerInvariant();
        switch (r)
        {
            case "foundation": return "found";
            case "triangle_foundation": return "foundtri";
            case "wall":
            case "window_wall":
            case "door_wall":
            case "wall_gate": return "wall";
            case "triangle_wall": return "triwall";
            case "diagonal_wall": return "diag";
            case "roof":
            case "pyramid_roof": return "slab";
            case "triangle_roof": return "trislab";
            case "stairs":
            case "corner_stair": return "stair";
            case "pillar": return "pillar";
            case "fence":
            case "diagonal_fence": return "fence";
        }
        // Fallback for types missing from the catalog: classify by name.
        string t = type.ToLowerInvariant();
        if (t.Contains("trianglefoundation")) return "foundtri";
        if (t.Contains("foundation")) return "found";
        if (t.Contains("trianglewall")) return "triwall";
        if (t.Contains("diagonalwall")) return "diag";
        if (t.Contains("doorwall") || t.Contains("windowwall") || t.Contains("wallgate") || t.Contains("wall")) return "wall";
        if (t.Contains("triangleroof")) return "trislab";
        if (t.Contains("roof")) return "slab";
        if (t.Contains("stair")) return "stair";
        if (t.Contains("pillar")) return "pillar";
        if (t.Contains("fence")) return "fence";
        return "other";
    }

    private static Edge? EdgeOf(double x, double y)
    {
        // Wall lines sit on half-cell coordinates of one axis and whole-cell coordinates of the other.
        double ix = x / GRID, iy = y / GRID;
        bool xInt = Near(ix, Math.Round(ix), 0.01), yInt = Near(iy, Math.Round(iy), 0.01);
        bool xHalf = Near(ix * 2, Math.Round(ix * 2), 0.02), yHalf = Near(iy * 2, Math.Round(iy * 2), 0.02);
        if (xInt && yHalf && !yInt) return new Edge('H', (int)Math.Round(ix), (int)Math.Round(iy - 0.5));
        if (yInt && xHalf && !xInt) return new Edge('V', (int)Math.Round(ix - 0.5), (int)Math.Round(iy));
        return null;
    }

    private static Edge EdgeOfCell(int i, int j, int d) => d switch
    {
        0 => new Edge('V', i, j),       // +X edge of cell
        1 => new Edge('V', i - 1, j),   // -X edge
        2 => new Edge('H', i, j - 1),   // -Y edge
        _ => new Edge('H', i, j),       // +Y edge
    };

    private static (int i, int j) CellOfEdgeSide(Edge e, int side) => e.Kind == 'V'
        ? (e.A + side, e.B)
        : (e.A, e.B + side);

    // Direction from the cell on the given side of the edge toward the edge line.
    private static int DirTowardEdge(Edge e, int side) => e.Kind == 'V' ? (side == 0 ? 0 : 1) : (side == 0 ? 3 : 2);

    public static void Rebuild(CompactData c)
    {
        if (c.Types.Count == 0 || c.Buildings.Count == 0) return;
        int n = c.Buildings.Count;

        // ---------- parse pieces ----------
        var pieces = new Piece[n + 1];
        for (int i = 1; i <= n; i++)
        {
            var b = c.Buildings[i - 1];
            int ti = (int)Math.Round(b[0]);
            if (ti < 1 || ti > c.Types.Count) continue;
            string type = c.Types[ti - 1];
            string role = Catalog.Data.Items.TryGetValue(type, out var item) ? item.Role : "";
            var p = new Piece { Idx = i, Type = type, Cat = CategoryOf(type, role ?? ""), X = b[1], Y = b[2], Z = b[3] };
            var e = EdgeOf(p.X, p.Y);
            if (e != null && (p.Cat == "wall" || p.Cat == "triwall" || p.Cat == "fence"))
            {
                p.Edge = e.Value;
                p.HasEdge = true;
            }
            if (p.Cat is "found" or "foundtri" or "slab" or "trislab" or "stair" or "pillar" or "diag")
            {
                p.I = (int)Math.Round(p.X / GRID);
                p.J = (int)Math.Round(p.Y / GRID);
            }
            pieces[i] = p;
        }

        // ---------- indexes ----------
        var foundByCell = new Dictionary<(int, int), List<Piece>>();
        var slabByCellZ = new Dictionary<(int, int, long), List<Piece>>();
        var wallsByEdge = new Dictionary<Edge, List<Piece>>();
        var fencesByEdge = new Dictionary<Edge, List<Piece>>();
        var pillarsByCell = new Dictionary<(int, int), List<Piece>>();
        var stairsByCell = new Dictionary<(int, int), List<Piece>>();
        var diagByCellZ = new Dictionary<(int, int, long), List<Piece>>();
        void AddTo<TK>(Dictionary<TK, List<Piece>> map, TK key, Piece p) where TK : notnull
        {
            if (!map.TryGetValue(key, out var list)) map[key] = list = new List<Piece>();
            list.Add(p);
        }
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null) continue;
            switch (p.Cat)
            {
                case "found":
                case "foundtri": AddTo(foundByCell, (p.I, p.J), p); break;
                case "slab":
                case "trislab": AddTo(slabByCellZ, (p.I, p.J, ZKey(p.Z)), p); break;
                case "diag": AddTo(diagByCellZ, (p.I, p.J, ZKey(p.Z)), p); break;
                case "wall":
                case "triwall": if (p.HasEdge) AddTo(wallsByEdge, p.Edge, p); break;
                case "fence": if (p.HasEdge) AddTo(fencesByEdge, p.Edge, p); break;
                case "pillar": AddTo(pillarsByCell, (p.I, p.J), p); break;
                case "stair": AddTo(stairsByCell, (p.I, p.J), p); break;
            }
        }

        // ---------- 1. drop template shortcut edges: upper wall course <-> z=0 foundation ----------
        static bool UpperWall(Piece? p) => p != null && (p.Cat is "wall" or "triwall" or "diag") && p.Z > FH - 0.5;
        static bool GroundFound(Piece? p) => p != null && (p.Cat is "found" or "foundtri") && p.Z < 0.5;
        var kept = new List<object[]>(c.Connections.Count);
        foreach (var e in c.Connections)
        {
            int si = Convert.ToInt32(e[0]), ti2 = Convert.ToInt32(e[1]);
            var ps = si >= 1 && si <= n ? pieces[si] : null;
            var pt = ti2 >= 1 && ti2 <= n ? pieces[ti2] : null;
            // Ground-course split glass panes are linked to their foundation directly by the template;
            // that is legitimate ground-floor behaviour and stays. Only upper courses are shortcuts.
            bool bad = (UpperWall(ps) && GroundFound(pt)) || (UpperWall(pt) && GroundFound(ps));
            if (!bad) kept.Add(e);
        }
        c.Connections.Clear();
        c.Connections.AddRange(kept);

        var seen = new HashSet<string>();
        foreach (var e in c.Connections)
            seen.Add($"{Convert.ToInt32(e[0])}|{Convert.ToInt32(e[1])}|{Convert.ToInt32(e[2])}|{e[3]}|{e[4]}");
        void Conn(int si, int ti2, int prop, string sc, string tc)
        {
            if (si <= 0 || ti2 <= 0 || si == ti2) return;
            string key = $"{si}|{ti2}|{prop}|{sc}|{tc}";
            if (!seen.Add(key)) return;
            c.Connections.Add(new object[] { si, ti2, prop, sc, tc });
        }

        // ---------- 2. foundation <-> foundation ----------
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null || p.Cat != "found") continue;
            for (int d = 0; d < 4; d++)
            {
                if (!foundByCell.TryGetValue((p.I + Dx[d], p.J + Dy[d]), out var list)) continue;
                foreach (var q in list)
                {
                    if (q.Cat != "found") continue;
                    Conn(p.Idx, q.Idx, DProp[d], DSlot[d], OppSlot[d]);
                    Conn(q.Idx, p.Idx, DProp[OppDir[d]], DSlot[OppDir[d]], OppSlot[OppDir[d]]);
                }
            }
        }
        // Triangle foundations: native builds use corner props 14-17 next to the straight edge links.
        // All foundations are support roots in wave 0, so the generic native proximity link is enough
        // to keep the base slab one connected component without inventing corner-slot geometry.
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null || p.Cat != "foundtri") continue;
            for (int d = 0; d < 4; d++)
            {
                if (!foundByCell.TryGetValue((p.I + Dx[d], p.J + Dy[d]), out var list)) continue;
                foreach (var q in list)
                {
                    if (q.Idx == p.Idx) continue;
                    Conn(p.Idx, q.Idx, 1, "254", "254");
                    Conn(q.Idx, p.Idx, 1, "254", "254");
                }
            }
        }

        // ---------- 2b. diagonal walls standing on a square slab (lantern bevels) ----------
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null || p.Cat != "diag") continue;
            if (slabByCellZ.TryGetValue((p.I, p.J, ZKey(p.Z)), out var ds))
                foreach (var s in ds)
                {
                    if (s.Cat != "slab") continue;
                    Conn(s.Idx, p.Idx, 1, "254", "254");
                    Conn(p.Idx, s.Idx, 1, "254", "254");
                }
        }

        // ---------- 3. square slabs: slab <-> slab, slab <-> edge walls ----------
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null || p.Cat is not ("slab" or "trislab")) continue;
            long zKey = ZKey(p.Z);
            for (int d = 0; d < 4; d++)
            {
                // slab <-> adjacent slab (same level)
                if (p.Cat == "slab" && slabByCellZ.TryGetValue((p.I + Dx[d], p.J + Dy[d], zKey), out var nbs))
                    foreach (var q in nbs)
                    {
                        if (q.Cat != "slab") continue;
                        Conn(p.Idx, q.Idx, DProp[d], DSlot[d], OppSlot[d]);
                        Conn(q.Idx, p.Idx, DProp[OppDir[d]], DSlot[OppDir[d]], OppSlot[OppDir[d]]);
                    }
                // slab <-> walls standing on its edge (wall base at slab z) and walls carrying it (wall top at slab z)
                var edge = EdgeOfCell(p.I, p.J, d);
                if (!wallsByEdge.TryGetValue(edge, out var walls)) continue;
                foreach (var w in walls)
                {
                    if (Near(w.Z, p.Z))
                    {
                        Conn(p.Idx, w.Idx, DProp[d], DSlot[d], "1");
                        Conn(w.Idx, p.Idx, 7, "1", DSlot[d]);
                    }
                    else if (Near(w.Z, p.Z - FH))
                    {
                        Conn(p.Idx, w.Idx, DProp[d], DSlot[d], "0");
                        Conn(w.Idx, p.Idx, 6, "0", DSlot[d]);
                    }
                }
            }
        }

        // ---------- 3b. walls stacked vertically on the same edge line ----------
        // Native blueprints link two consecutive wall courses directly (low -> high prop 6 "0"->"1",
        // high -> low prop 7 "1"->"0"), in addition to the slab-to-wall links around them.
        foreach (var kv in wallsByEdge)
        {
            var list = kv.Value;
            if (list.Count < 2) continue;
            foreach (var low in list)
            {
                foreach (var high in list)
                {
                    if (high.Idx == low.Idx) continue;
                    if (!Near(high.Z, low.Z + FH)) continue;
                    Conn(low.Idx, high.Idx, 6, "0", "1");
                    Conn(high.Idx, low.Idx, 7, "1", "0");
                }
            }
        }

        // ---------- 4. ground-course walls / triangle panels on foundations, fences on slabs/walls/foundations ----------
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null || !p.HasEdge) continue;
            if (p.Cat is "wall" or "triwall" && p.Z < 0.5)
            {
                for (int side = 0; side < 2; side++)
                {
                    var cell = CellOfEdgeSide(p.Edge, side);
                    if (!foundByCell.TryGetValue(cell, out var list)) continue;
                    int d = DirTowardEdge(p.Edge, side);
                    foreach (var f in list)
                    {
                        if (f.Cat is not ("found" or "foundtri")) continue;
                        Conn(f.Idx, p.Idx, DProp[d], DSlot[d], "1");
                        Conn(p.Idx, f.Idx, 7, "1", DSlot[d]);
                    }
                }
            }
            if (p.Cat == "fence")
            {
                bool linked = false;
                for (int side = 0; side < 2; side++)
                {
                    var cell = CellOfEdgeSide(p.Edge, side);
                    int d = DirTowardEdge(p.Edge, side);
                    if (slabByCellZ.TryGetValue((cell.Item1, cell.Item2, ZKey(p.Z)), out var slabs))
                        foreach (var s in slabs)
                            if (s.Cat == "slab")
                            {
                                Conn(s.Idx, p.Idx, DProp[d], DSlot[d], "1");
                                Conn(p.Idx, s.Idx, 7, "1", DSlot[d]);
                                linked = true;
                            }
                }
                if (!linked && wallsByEdge.TryGetValue(p.Edge, out var walls))
                    foreach (var w in walls)
                        if (Near(w.Z, p.Z - FH))
                        {
                            Conn(w.Idx, p.Idx, 6, "0", "1");
                            Conn(p.Idx, w.Idx, 7, "1", "0");
                            linked = true;
                        }
                if (!linked && p.Z < 0.5)
                    for (int side = 0; side < 2; side++)
                    {
                        var cell = CellOfEdgeSide(p.Edge, side);
                        if (!foundByCell.TryGetValue(cell, out var list)) continue;
                        int d = DirTowardEdge(p.Edge, side);
                        foreach (var f in list)
                        {
                            Conn(f.Idx, p.Idx, DProp[d], DSlot[d], "1");
                            Conn(p.Idx, f.Idx, 7, "1", DSlot[d]);
                            linked = true;
                        }
                    }
            }
        }

        // ---------- 5. pillars: make sure every pillar hangs off the pillar below or the slab it stands on ----------
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null || p.Cat != "pillar") continue;
            if (!pillarsByCell.TryGetValue((p.I, p.J), out var col)) continue;
            Piece? below = null;
            foreach (var q in col)
                if (q.Idx != p.Idx && Near(q.Z, p.Z - FH) && (below == null || q.Idx < below.Idx)) below = q;
            if (below != null)
            {
                Conn(below.Idx, p.Idx, 6, "0", "1");
                Conn(p.Idx, below.Idx, 7, "1", "0");
                continue;
            }
            if (slabByCellZ.TryGetValue((p.I, p.J, ZKey(p.Z)), out var slabs))
                foreach (var s in slabs)
                {
                    Conn(s.Idx, p.Idx, 1, "254", "254");
                    Conn(p.Idx, s.Idx, 1, "254", "254");
                }
        }

        // ---------- 5b. clerestory walls standing on a lower roof slab ----------
        // An interior edge only gets walls above the neighbour's roof height, so such a wall has
        // no wall course directly beneath it: it rests on the lower roof slab at its own z and
        // carries the higher roof slab at z+FH. Since the wave planner unlocks a piece from ANY
        // built neighbour, linking it to the higher roof lets the roof unlock the wall while the
        // slab it stands on is still in the same wave (wall priority 200 runs before roof 300,
        // so the server gets a floating wall and times out). Drop that upward shortcut, but only
        // while the upper roof remains reachable from the foundations through other supports;
        // otherwise restore it (e.g. pagoda tiers whose roofs only sit on such walls).
        {
            var dropPairs = new HashSet<(int a, int b)>();
            (int, int) Pair(int a, int b) => a < b ? (a, b) : (b, a);
            foreach (var kv in wallsByEdge)
            {
                var list = kv.Value;
                foreach (var w in list)
                {
                    if (w.Z < 0.5) continue;
                    if (list.Any(o => o.Idx != w.Idx && Near(o.Z, w.Z - FH))) continue; // stacked on wall below
                    bool restsOnSlab = false;
                    for (int side = 0; side < 2 && !restsOnSlab; side++)
                    {
                        var cell = CellOfEdgeSide(kv.Key, side);
                        if (slabByCellZ.TryGetValue((cell.i, cell.j, ZKey(w.Z)), out var sl) && sl.Count > 0)
                            restsOnSlab = true;
                    }
                    if (!restsOnSlab) continue;
                    long upperKey = ZKey(w.Z + FH);
                    var upperSlabs = new HashSet<int>();
                    for (int side = 0; side < 2; side++)
                    {
                        var cell = CellOfEdgeSide(kv.Key, side);
                        if (slabByCellZ.TryGetValue((cell.i, cell.j, upperKey), out var sl))
                            foreach (var s in sl) if (s.Cat == "slab") upperSlabs.Add(s.Idx);
                    }
                    if (upperSlabs.Count == 0) continue;
                    foreach (var e in c.Connections)
                    {
                        int si = Convert.ToInt32(e[0]), ti2 = Convert.ToInt32(e[1]);
                        if (si == w.Idx && upperSlabs.Contains(ti2)) dropPairs.Add(Pair(si, ti2));
                        if (ti2 == w.Idx && upperSlabs.Contains(si)) dropPairs.Add(Pair(si, ti2));
                    }
                }
            }
            if (dropPairs.Count > 0)
            {
                var keptRows = new List<object[]>(c.Connections.Count);
                var removedByPair = new Dictionary<(int a, int b), List<object[]>>();
                foreach (var e in c.Connections)
                {
                    int si = Convert.ToInt32(e[0]), ti2 = Convert.ToInt32(e[1]);
                    var key = Pair(si, ti2);
                    if (dropPairs.Contains(key))
                    {
                        if (!removedByPair.TryGetValue(key, out var rows)) removedByPair[key] = rows = new List<object[]>();
                        rows.Add(e);
                    }
                    else keptRows.Add(e);
                }
                c.Connections.Clear();
                c.Connections.AddRange(keptRows);

                // Restore any dropped link that is the only way to keep a piece rooted.
                var parent = new int[n + 1];
                for (int i = 0; i <= n; i++) parent[i] = i;
                int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                var rooted = new bool[n + 1];
                for (int i = 1; i <= n; i++)
                    if (pieces[i] != null && pieces[i].Cat is "found" or "foundtri") rooted[Find(i)] = true;
                void Union(int a, int b)
                {
                    int ra = Find(a), rb = Find(b);
                    if (ra == rb) return;
                    bool r = rooted[ra] || rooted[rb];
                    parent[rb] = ra;
                    rooted[ra] = r;
                }
                foreach (var e in keptRows)
                    Union(Convert.ToInt32(e[0]), Convert.ToInt32(e[1]));
                bool progress = true;
                while (progress)
                {
                    progress = false;
                    foreach (var key in removedByPair.Keys.ToList())
                    {
                        int ra = Find(key.a), rb = Find(key.b);
                        if (ra == rb) continue; // still connected through other pieces
                        if (rooted[ra] && rooted[rb]) continue; // both sides already have foundations
                        foreach (var row in removedByPair[key]) c.Connections.Add(row);
                        removedByPair.Remove(key);
                        Union(key.a, key.b);
                        progress = true;
                    }
                }
            }
        }

        // ---------- 6. orphan fallback: attach anything still isolated to the piece it stands on ----------
        var degree = new int[n + 1];
        foreach (var e in c.Connections)
        {
            int si = Convert.ToInt32(e[0]), ti2 = Convert.ToInt32(e[1]);
            if (si >= 1 && si <= n) degree[si]++;
            if (ti2 >= 1 && ti2 <= n) degree[ti2]++;
        }
        for (int i = 1; i <= n; i++)
        {
            var p = pieces[i];
            if (p == null || degree[i] > 0) continue;
            Piece? support = null;
            long zKey = ZKey(p.Z);
            // 1) slab directly under / at this cell
            foreach (long dz in new[] { zKey, zKey - FH, zKey - 2 * FH })
                if (slabByCellZ.TryGetValue((p.I, p.J, dz), out var sl) && sl.Count > 0) { support = sl[0]; break; }
            // 2) foundation at this cell
            if (support == null && foundByCell.TryGetValue((p.I, p.J), out var fl) && fl.Count > 0) support = fl[0];
            // 3) wall on an edge of this cell at this level or one below
            if (support == null)
                for (int d = 0; d < 4 && support == null; d++)
                {
                    if (!wallsByEdge.TryGetValue(EdgeOfCell(p.I, p.J, d), out var wl)) continue;
                    foreach (var w in wl)
                        if (Near(w.Z, p.Z) || Near(w.Z, p.Z - FH)) { support = w; break; }
                }
            // 4) any neighbouring slab
            if (support == null)
                for (int d = 0; d < 4 && support == null; d++)
                    foreach (long dz in new[] { zKey, zKey - FH })
                        if (slabByCellZ.TryGetValue((p.I + Dx[d], p.J + Dy[d], dz), out var nl) && nl.Count > 0) { support = nl[0]; break; }
            if (support == null)
            {
                int anchor = Math.Clamp(c.Anchor, 1, n);
                if (anchor != i) support = pieces[anchor];
            }
            if (support != null && support.Idx != i)
            {
                Conn(support.Idx, i, 1, "254", "254");
                Conn(i, support.Idx, 1, "254", "254");
            }
        }
    }

    private static long ZKey(double z) => (long)Math.Round(z / 5.0, MidpointRounding.AwayFromZero) * 5;
}
