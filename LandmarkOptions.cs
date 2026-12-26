namespace SBBPromptStudioApp;

public static partial class Generator
{
    internal static void ApplyLandmarkOptions(BuildResult result, BuildParams p)
    {
        var c = result.Compact;
        string Role(double[] row) => Catalog.Data.Items.TryGetValue(c.Types[(int)row[0]-1], out var item) ? item.Role : "";
        if (p.FenceTerrace)
        {
            var roofs = c.Buildings.Where(r => Role(r) is "roof" or "triangle_roof" or "pyramid_roof")
                .GroupBy(r => (x:r[1],y:r[2])).ToDictionary(g=>g.Key,g=>g.MaxBy(r=>r[3])!);
            var rail = Catalog.Pick(p.Material,"fence") ?? "Ancient_Fence";
            var occupied = c.Buildings.Select(r=>(r[1],r[2],r[3])).ToHashSet();
            foreach (var (pos,row) in roofs)
            {
                if (Role(row)!="roof") continue;
                foreach (var edge in Edges.Values)
                {
                    if (roofs.TryGetValue((pos.x+GRID*edge.Dx,pos.y+GRID*edge.Dy),out var other)
                        && other[3]>=row[3]) continue;
                    double x=pos.x+EDGE*edge.Dx, y=pos.y+EDGE*edge.Dy;
                    if (!occupied.Add((x,y,row[3]))) continue;
                    BlueprintEditor.AddItem(c,rail,x,y,row[3],edge.Yaw90?90:0);
                    result.HeightCm=Math.Max(result.HeightCm,(int)row[3]+115);
                }
            }
        }
        if (p.Palbox && !c.Buildings.Any(r=>Role(r)=="palbox"))
        {
            var layout = new BaseLayout(c,35,true,new bool[3],0,0);
            if (layout.Virtual) throw new InvalidOperationException("首层没有可安放终端的完整空地，请扩大模板。");
            var center=layout.Boxes[0];
            BlueprintEditor.AddItem(c,"PalBoxV2",center.X,center.Y,center.Z);
        }
        // Turn the entire entrance assembly including its stairs, bridges and gatehouse.
        int angle=p.DoorSide switch { "right"=>90, "back"=>180, "left"=>-90, _=>0 };
        if (angle!=0)
        {
            for(int i=0;i<c.Buildings.Count;i++)
            {
                var r=c.Buildings[i];
                (r[1],r[2])=angle switch {90=>(-r[2],r[1]), -90=>(r[2],-r[1]), _=>(-r[1],-r[2])};
                if (Role(r) is not ("foundation" or "roof")) BlueprintEditor.RotateItem(c,i+1,angle);
            }
            if (angle!=180) (result.FootprintW,result.FootprintD)=(result.FootprintD,result.FootprintW);
        }
        result.AnchorCorner=p.Anchor;
        result.BuildingCount=c.Buildings.Count;
        result.TypeCount=c.Types.Count;
    }
}
