namespace SBBPromptStudioApp;

public static partial class Generator
{
    // Eight octagonal courts separated by axial and diagonal promenades.
    internal static BuildResult BuildSeaKeep(BuildParams p, ReferenceAnalysisResult? palette = null)
    {
        int r = Math.Clamp(p.W / 2, 3, 5);
        int near = r + 1, far = near + r + r / 2 + 1;
        int span = far + r;
        int hub = Math.Clamp(p.D - 2, 5, far - r - 1);
        int rise = p.FloorHeightGrids;
        var ctx = new StyleCtx();
        var parts = new Dictionary<string, string>();
        string Part(string role)
        {
            if (!parts.TryGetValue(role, out var part))
                parts[role] = part = Catalog.Pick(p.Material, role) ?? Catalog.Pick("stone", role)
                    ?? throw new InvalidOperationException("缺少构件 " + role);
            return part;
        }
        var paints = new List<int[]>();
        int Add(string role, double x, double y, double z, double[] rotation, int color)
        {
            int index = ctx.Add(Part(role), x * GRID, y * GRID, z * FLOOR_H, rotation);
            if (Catalog.Data.Items[ctx.Types[(int)ctx.Buildings[index - 1][0] - 1]].Paintable)
                paints.Add(new[] { index, color });
            return index;
        }
        int pavement = palette?.FoundationColor24 ?? 0x9996A8;
        int stone = palette?.WallColor24 ?? 0x86839A;
        int roof = palette?.RoofColor24 ?? 0xBBB8C5;
        int path = palette?.AccentColor24 ?? 0xB3443F;
        static bool Octagon(int x, int y, int radius) =>
            Math.Max(Math.Abs(x), Math.Abs(y)) <= radius &&
            Math.Abs(x) + Math.Abs(y) <= radius + radius / 2;
        var deck = new Dictionary<(int x, int y), int>();
        for (int x = -span; x <= span; x++)
        for (int y = -span; y <= span; y++)
        {
            int a = Math.Min(Math.Abs(x), Math.Abs(y)), b = Math.Max(Math.Abs(x), Math.Abs(y));
            bool court = Octagon(a - near, b - far, r);
            bool avenue = a == 0 && b <= far + r / 2 ||
                b - a <= 1 && a + b <= near + far + r;
            if (!court && !avenue && !Octagon(x, y, hub + 1)) continue;
            deck[(x, y)] = Add("foundation", x, y, 0, QIdent,
                avenue && b >= hub ? path : pavement);
        }
        ctx.Anchor = deck[(0, 0)];
        void Wall(int x, int y, EdgeInfo e, int baseZ, int height, int support, bool door, bool outer)
        {
            for (int k = 0; k < height; k++)
            {
                string role = k == 0 && door ? "door_wall" :
                    k == 0 && !outer && p.Windows && (x + y) % 2 == 0 ? "window_wall" : "wall";
                int piece = Add(role, x + .5 * e.Dx, y + .5 * e.Dy, baseZ + k,
                    e.Yaw90 ? QYaw90 : QIdent, stone);
                if (k > 0 || baseZ == 0)
                    ctx.Both(support, piece, k == 0 ? e.Prop : 6, k == 0 ? e.FSlot : "0", "1",
                        7, "1", k == 0 ? e.FSlot : "0");
                support = piece;
            }
        }
        foreach (var ((x,y), id) in deck)
        foreach (var e in Edges.Values)
        {
            if (deck.ContainsKey((x + e.Dx, y + e.Dy))) continue;
            if (x == 0 && y == -span && e.Dy == -1) continue;
            int distance = Math.Max(Math.Abs(x), Math.Abs(y));
            if (distance < far) continue;
            bool turret = distance == span && Math.Abs(Math.Min(Math.Abs(x), Math.Abs(y)) - near) == r / 2;
            Wall(x, y, e, 0, turret ? 3 : 1, id, false, true);
        }
        // Low inner court rails have four gates per court. All bridge lanes stay open.
        foreach (int sx in new[] { -1, 1 })
        foreach (int sy in new[] { -1, 1 })
        foreach (var (cx,cy) in new[] { (sx * near, sy * far), (sx * far, sy * near) })
        for (int u = 1 - r; u < r; u++)
        for (int v = 1 - r; v < r; v++)
        {
            if (u == 0 || v == 0 || !Octagon(u,v,r-1)) continue;
            foreach (var e in Edges.Values)
            {
                if (Octagon(u + e.Dx, v + e.Dy, r-1)) continue;
                Add("fence", cx + u + .5 * e.Dx, cy + v + .5 * e.Dy, 0, e.Yaw90 ? QYaw90 : QIdent, roof);
            }
        }
        var slab = deck;
        for (int level = 0; level < p.Floors; level++)
        {
            int radius = Math.Max(2, hub - 1 - level);
            int z = level * rise;
            bool stairs = p.Stairs && level < p.Floors - 1;
            int start = rise == 1 ? level % 2 - 1 : -rise / 2;
            if (stairs && (start + rise > radius || start < -radius))
                throw new InvalidOperationException("高层塔楼空间不足，请将层高调到 4 格以内。");
            var next = new Dictionary<(int,int), int>();
            for (int x = -radius; x <= radius; x++)
            for (int y = -radius; y <= radius; y++)
            {
                if (!Octagon(x, y, radius)) continue;
                foreach (var e in Edges.Values)
                {
                    if (Octagon(x + e.Dx, y + e.Dy, radius)) continue;
                    bool opening = x == 0 || y == 0;
                    Wall(x, y, e, z, rise, slab.GetValueOrDefault((x,y)), opening, false);
                }
                if (stairs && y == 0 && x == start + rise - 1) continue;

                next[(x,y)] = Add("roof", x, y, z + rise, QIdent, roof);
            }
            if (stairs)
            {
                int parent = slab[(start,0)];
                for (int k = 0; k < rise; k++)
                {
                    int id = Add("stairs", start+k, 0, z+k, new double[] {0,0,1,0}, pavement);
                    ctx.Conn(parent, id, 1, "<nil>", "<nil>");
                    parent = id;
                }
            }
            slab = next;
        }
        int top = p.Floors * rise;
        if (p.Roof == "pyramid")
        {
            foreach (var (x,y) in new[] { (0,0), (1,1), (-1,1), (1,-1), (-1,-1) })
            {
                int height = x == 0 ? 3 : 1;
                foreach (var e in Edges.Values)
                    Wall(x,y,e,top,height,slab[(x,y)],false,true);
                Add("pyramid_roof", x,y,top + height, QIdent, roof);
            }
            top += 3;
        }
        var result = ctx.Finish("center", Math.Max(3, top) * FLOOR_H);
        result.FootprintW = result.FootprintD = (2 * span + 1) * GRID;
        result.Compact.Paints = paints;
        var (ok, error) = Validate(result.Compact);
        if (!ok) throw new InvalidOperationException(error);
        return result;
    }
}

