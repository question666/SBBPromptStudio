namespace SBBPromptStudioApp;

public static partial class Generator
{
    // Arena tiers are measured from the field outwards. Leave two opposing gates at grade.
    private static BuildResult BuildArena(BuildParams p)
    {
        var ctx = new StyleCtx();
        int tiers = Math.Min(p.Floors, (Math.Min(p.W,p.D)-3)/2);
        int outerX = p.W/2, outerY = p.D/2;
        int right = p.W-1-outerX, back = p.D-1-outerY;
        int rx = outerX-tiers, ry = outerY-tiers;
        var levels = new Dictionary<(int x,int y), int>();
        for (int x = -outerX; x <= right; x++)
        for (int y = -outerY; y <= back; y++)
        {
            int dx = Math.Max(-x,x+outerX-right), dy = Math.Max(-y,y+outerY-back);
            if (dx + dy > outerX + outerY - tiers) continue;
            int level = Math.Max(0, Math.Max(dx-rx, dy-ry));
            levels[(x,y)] = dx <= 1 ? 0 : level;
        }
        string Part(string role) => Catalog.Pick(p.Material, role) ?? Catalog.Pick("stone", role)!;
        var lastStair = new Dictionary<int,int>();
        foreach (var ((x,y), level) in levels.OrderBy(pair => pair.Value))
        {
            int ground = ctx.Add(Part("foundation"), x*GRID, y*GRID, 0, QIdent);
            if (x == 0 && y == 0) ctx.Anchor = ground;
            bool aisle = p.Stairs && y == 0 && level > 0 && level < tiers;
            if (p.Stairs && y == 0 && Math.Max(-x,x+outerX-right) >= rx && level < tiers)
            {
                int direction = Math.Sign(x);
                int step = ctx.Add(Part("stairs"), x*GRID, 0, level*FLOOR_H, YawQ(direction > 0 ? 180 : 0));
                ctx.Conn(lastStair.GetValueOrDefault(direction,ground),step,1,"<nil>","<nil>");
                lastStair[direction] = step;
            }
            if (level > 0 && !aisle)
                ctx.Add(Part("roof"),x*GRID,y*GRID,level*FLOOR_H,QIdent);
            foreach (var edge in Edges.Values)
            {
                bool outside = !levels.TryGetValue((x+edge.Dx,y+edge.Dy),out int neighbor);
                if (level == 0 || neighbor >= level || y == 0 && edge.Dx == -Math.Sign(x) && p.Stairs) continue;
                double wx = x*GRID + edge.Dx*EDGE, wy = y*GRID + edge.Dy*EDGE;
                var q = edge.Yaw90 ? QYaw90 : QIdent;
                int lower = ground;
                for (int k = neighbor; k < level; k++)
                {
                    int wall = ctx.Add(Part("wall"),wx,wy,k*FLOOR_H,q);
                    if (k == 0) ctx.Both(ground,wall,edge.Prop,edge.FSlot,"1",7,"1",edge.FSlot);
                    else if (k > neighbor) ctx.Both(lower,wall,6,"0","1",7,"1","0");
                    lower = wall;
                }
                if (outside || neighbor == 0 && Math.Abs(x) == 2)
                    ctx.Add(Part("fence"),wx,wy,level*FLOOR_H,q);
            }
        }
        return ctx.Finish("center",tiers*FLOOR_H+115);
    }

    private static BuildResult BuildPagoda(BuildParams p)
    {
        var ctx = new StyleCtx { Ai = p.W/2, Aj = 0 };
        int rise = p.FloorHeightGrids;
        int height = rise * FLOOR_H;
        int insetMax = Math.Max(0, (Math.Min(p.W,p.D) - Math.Max(3,rise+1))/2);
        string Part(string role) => Catalog.Pick(p.Material,role) ?? Catalog.Pick("stone",role)!;
        var slabs = new Dictionary<(int level,int x,int y),int>();
        var holes = new Dictionary<int,HashSet<(int i,int j)>>();
        var chains = new List<(int FloorIdx,List<(int i,int j,double z,double[] q)> Steps)>();
        int Base(int x,int y) => slabs[(0,x,y)];
        if (p.Stairs)
            ComputeStyleStairs(ctx,insetMax,p.W-1-insetMax,insetMax,p.D-1-insetMax,
                p.Floors,rise,"front",p.Material,Base,holes,chains);
        for (int x=0;x<p.W;x++)
        for (int y=0;y<p.D;y++)
            slabs[(0,x,y)] = ctx.Add(Part("foundation"),(x-ctx.Ai)*GRID,y*GRID,0,QIdent);
        ctx.Anchor = Base(ctx.Ai,0);
        for (int level=0;level<p.Floors;level++)
        {
            int inset = Math.Min(insetMax,level);
            int right = p.W-1-inset, back = p.D-1-inset;
            for (int x=inset;x<=right;x++)
            for (int y=inset;y<=back;y++)
            foreach (var edge in Edges.Values)
            {
                if (x+edge.Dx >= inset && x+edge.Dx <= right && y+edge.Dy >= inset && y+edge.Dy <= back) continue;
                bool front = x==ctx.Ai && edge.Dy==-1;
                // Stairwell openings (holes) have no slab at this level: hang the wall on the
                // anchor instead of throwing; NativeLinks.Rebuild rewrites the real adjacency.
                if (!slabs.TryGetValue((level,x,y), out int parent)) parent = ctx.Anchor;
                for (int k=0;k<rise;k++)
                {
                    string role = front && k==0 && (level==0 || level<=insetMax) ? "door_wall" :
                        p.Windows && k==0 && (x+y)%2==0 ? "window_wall" : "wall";
                    int wall = ctx.Add(Part(role),(x-ctx.Ai)*GRID+edge.Dx*EDGE,y*GRID+edge.Dy*EDGE,
                        level*height+k*FLOOR_H,edge.Yaw90 ? QYaw90 : QIdent);
                    if (k==0 && level==0) ctx.Both(parent,wall,edge.Prop,edge.FSlot,"1",7,"1",edge.FSlot);
                    if (k>0) ctx.Both(parent,wall,6,"0","1",7,"1","0");
                    parent=wall;
                }
            }
            for (int x=inset-1;x<=right+1;x++)
            for (int y=inset-1;y<=back+1;y++)
            {
                if (holes.TryGetValue(level+1,out var openings) && openings.Contains((x,y))) continue;
                bool eave = x<inset || x>right || y<inset || y>back;
                bool peak = level==p.Floors-1 && p.Roof=="pyramid" && !eave;
                string roof = peak ? Catalog.Pick(p.Material,"pyramid_roof") ?? "Stone_PyramidRoof" :
                    eave ? "Ancient_roof" : Part("roof");
                slabs[(level+1,x,y)] = ctx.Add(roof,(x-ctx.Ai)*GRID,y*GRID,(level+1)*height,QIdent);
                if ((x<inset || x>right) && (y<inset || y>back))
                    ctx.Add(Part("pillar"),(x-ctx.Ai)*GRID,y*GRID,(level+1)*height,QIdent);
            }
        }
        foreach (var (level,steps) in chains)
        {
            if (!slabs.TryGetValue((level,steps[0].i,steps[0].j), out int parent)) parent = ctx.Anchor;
            foreach (var step in steps)
            {
                int id = ctx.Add(Part("stairs"),(step.i-ctx.Ai)*GRID,step.j*GRID,step.z,step.q);
                ctx.Conn(parent,id,1,"<nil>","<nil>");
                parent=id;
            }
        }
        return ctx.Finish("front_center",p.Floors*height+FLOOR_H);
    }
}
