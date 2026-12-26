namespace SBBPromptStudioApp;

public static partial class Generator
{
    private static BuildResult BuildLandmark(BuildParams p)
    {
        int w = Math.Max(7, p.W), d = Math.Max(7, p.D);
        var footprint = new bool[w, d];
        var cuts = new Dictionary<(int i, int j), int>();
        var extra = new int[w, d];
        var empty = new bool[w, d];
        for (int x = 0; x < w; x++)
        for (int y = 0; y < d; y++)
        {
            int side = Math.Min(x, w - 1 - x);
            int end = Math.Min(y, d - 1 - y);
            bool axis = Math.Abs(x - (w - 1) / 2.0) <= 1;
            switch (p.Style)
            {
                case "lantern":
                case "prow":
                    // A cut of n spans n cells along each outside edge.
                    int cut = p.Style == "lantern" ? Math.Min(w,d) / 3 :
                        y < d / 2 ? Math.Min((w - 1) / 2, d / 2) : 1;
                    int distance = side + end;
                    footprint[x,y] = distance >= cut - 1;
                    if (distance == cut - 1)
                        cuts[(x,y)] = x < w / 2 ? (y < d / 2 ? 0 : 270) : (y < d / 2 ? 90 : 180);
                    if (p.Style == "prow" && y >= d - 4 && side >= 2)
                        extra[x,y] = y >= d - 3 && axis ? 4 : 2;
                    break;
                case "butterfly":
                    int taper = Math.Min((w - 3) / 2, (d - 2) / 2);
                    footprint[x,y] = side == 0 || end >= Math.Min(taper, side - 1);
                    if (side > 0 && side <= taper && end == side - 1)
                        cuts[(x,y)] = x < w / 2 ? (y < d / 2 ? 90 : 180) : (y < d / 2 ? 0 : 270);
                    if (side > taper && end < taper) footprint[x,y] = false;
                    extra[x,y] = side < 2 ? 1 : 0;
                    break;
                case "station":
                    // Four clipped docking modules and a central control room.
                    bool pod = side < 3 && end < 3;
                    bool cross = axis || Math.Abs(y - (d-1)/2.0) <= 1;
                    footprint[x,y] = pod || cross || side == 1 || end == 1;
                    if (side == 0 && end == 0)
                        cuts[(x,y)] = x < w/2 ? (y < d/2 ? 0 : 270) : (y < d/2 ? 90 : 180);
                    extra[x,y] = pod ? 1 : axis && Math.Abs(y-(d-1)/2.0)<=1 ? 3 : 0;
                    break;
                case "harbor":
                    bool pier = side < 2 || axis;
                    footprint[x, y] = y >= d - 3 || pier && (side < 2 || y >= 2);
                    extra[x, y] = y >= d - 2 ? 2 : side < 2 && y < 2 ? 4 : 0;
                    break;
                case "cloister":
                    // Deep rear hall and a recessed gate facing the courtyard.
                    footprint[x, y] = side < 2 || y >= d - 3 || y < 2 && !axis;
                    extra[x, y] = y >= d - 3 && axis ? 3 : y >= d - 2 ? 1 : side < 2 && y < 2 ? 2 : 0;
                    break;
                case "citadel":
                    bool tower = side <= 2 && y < 3;
                    footprint[x, y] = tower || y >= 2 && side >= 1 && (y < d - 2 || axis);
                    extra[x, y] = tower ? 3 : axis && y >= d - 3 ? 2 : 0;
                    break;
                case "basilica":
                    bool transept = Math.Abs(y - d * 0.6) <= 1.25;
                    footprint[x, y] = axis || transept || (side >= 2 && end >= 2);
                    extra[x, y] = axis ? (transept ? 5 : 2) : transept ? 1 : 0;
                    break;
            }
        }
        var result = PlanReconstructor.Build(w, d, footprint, empty, empty, p.Material,
            p.Floors, p.FloorHeightGrids, p.Roof, 0, 0, 0, 0, 0, extra, p.Windows, trim: true, storeys: true, stairs: p.Stairs, cuts: cuts.Count > 0 ? cuts : null,
            lantern: p.Style == "lantern", detail: p.Style);
        result.Compact.Paints.Clear();
        return result;
    }
}





