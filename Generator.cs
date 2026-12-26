using System.Text.RegularExpressions;

namespace SBBPromptStudioApp;

public sealed class BuildParams
{
    public string Name { get; set; } = "AI House";
    public int W { get; set; } = 3;
    public int D { get; set; } = 3;
    public int Floors { get; set; } = 2;
    /// <summary>层高格数：1格 = 1层墙板高(325cm)，默认3格(975cm)，可设置1～6格。</summary>
    public int FloorHeightGrids { get; set; } = 3;
    /// <summary>每层之间自动建双排楼梯（中间层楼板自动留洞，前/侧平台下楼）。</summary>
    public bool Stairs { get; set; } = true;
    public string Material { get; set; } = "stone";
    public string DoorSide { get; set; } = "front";
    public bool Windows { get; set; } = true;
    public string Roof { get; set; } = "flat"; // flat | pyramid
    public bool FenceTerrace { get; set; }
    public bool Palbox { get; set; }
    public string Anchor { get; set; } = "front_left";
    /// <summary>建筑模板风格：classic（经典方正）| modern（现代退台玻璃）| colonnade（门洞连廊外廊）| quad_platform（四联终端平台）。</summary>
    public string Style { get; set; } = "classic";

    public BuildParams Clone() => (BuildParams)MemberwiseClone();

    public static BuildParams Normalize(BuildParams? raw)
    {
        raw ??= new BuildParams();
        string name = string.IsNullOrWhiteSpace(raw.Name) ? "AI House" : raw.Name.Trim();
        if (name.Length > 60) name = name[..60];
        bool fixedPlan = PlanTemplates.Presets.ContainsKey(raw.Style ?? "");
        int minSize = raw.Style is "arena" or "pagoda" or "cloister" or "citadel" or "basilica" or "sea_keep" or "lantern" or "prow" or "butterfly" or "station" or "harbor" ? 7 : 1;
        return new BuildParams
        {
            Name = name,
            W = fixedPlan ? 12 : Math.Clamp(raw.W, minSize, 10),
            D = fixedPlan ? 12 : Math.Clamp(raw.D, minSize, 10),
            Floors = Math.Clamp(raw.Floors, 1, raw.Style == "arena" ? (Math.Clamp(Math.Min(raw.W,raw.D),7,10)-3)/2 : 8),
            FloorHeightGrids = Math.Clamp(raw.FloorHeightGrids, 1, 6),
            Stairs = raw.Stairs,
            Material = new[] { "wood", "stone", "metal", "ancient", "glass", "japanese", "sf" }.Contains(raw.Material) ? raw.Material : "stone",
            DoorSide = new[] { "front", "back", "left", "right" }.Contains(raw.DoorSide) ? raw.DoorSide : "front",
            Windows = raw.Windows,
            Roof = new[] { "flat", "pyramid" }.Contains(raw.Roof) ? raw.Roof : "flat",
            FenceTerrace = raw.FenceTerrace,
            Palbox = raw.Palbox,
            Anchor = new[] { "front_left", "front_right", "back_left", "back_right" }.Contains(raw.Anchor) ? raw.Anchor : "front_left",
            Style = fixedPlan ? raw.Style! : new[] { "classic", "modern", "colonnade", "quad_platform", "cloister", "citadel", "basilica", "sea_keep", "lantern", "prow", "butterfly", "station", "arena", "pagoda", "harbor" }.Contains(raw.Style) ? raw.Style! : "classic",
        };
    }

    public static Dictionary<string, object> ParsePrompt(string? text)
    {
        var outp = new Dictionary<string, object>();
        if (string.IsNullOrEmpty(text)) return outp;
        string lower = text.Normalize(System.Text.NormalizationForm.FormKC).ToLowerInvariant();
        lower = Regex.Replace(lower, @"[一二两三四五六七八九十](?=\s*(?:格|层|楼|乘|×|x))",
            m => "零一二三四五六七八九十".IndexOf(m.Value.Replace("两", "二")).ToString());
        lower = Regex.Replace(lower, @"\d{3,}", "99");
        lower = Regex.Replace(lower, @"宽\s*(\d+)\s*格?[\s,]*(?:进深|深|长)\s*(\d+)", "$1x$2");
        lower = Regex.Replace(lower, @"(?<=\d)\s*格?\s*乘以?\s*", "x");

        var dimMatch = Regex.Match(lower, @"(\d+)\s*x\s*(\d+)");
        if (!dimMatch.Success) dimMatch = Regex.Match(lower, @"(\d+)\s*×\s*(\d+)");
        if (!dimMatch.Success) dimMatch = Regex.Match(lower, @"(\d+)\s*\*\s*(\d+)");
        if (!dimMatch.Success) dimMatch = Regex.Match(lower, @"(\d+)\s*米乘\s*(\d+)");
        if (!dimMatch.Success) dimMatch = Regex.Match(lower, @"(\d+)\s*by\s*(\d+)");
        if (dimMatch.Success)
        {
            outp["w"] = Math.Clamp(int.Parse(dimMatch.Groups[1].Value), 1, 10);
            outp["d"] = Math.Clamp(int.Parse(dimMatch.Groups[2].Value), 1, 10);
        }

        int floors = 0;
        string[] floorPatterns = { @"(\d+)\s*层", @"(\d+)\s*楼", @"(\d+)\s*-?\s*stor", @"(\d+)\s*floor" };
        foreach (var p in floorPatterns)
        {
            var m = Regex.Match(lower, p);
            if (m.Success) { floors = int.Parse(m.Groups[1].Value); break; }
        }
        if (floors > 0)
        {
            outp["floors"] = Math.Clamp(floors, 1, 8);
        }
        else
        {
            var cn = new (string k, int v)[] {
                ("十", 10), ("九", 9), ("八", 8), ("七", 7), ("六", 6),
                ("五", 5), ("四", 4), ("三", 3), ("两", 2), ("二", 2), ("一", 1)
            };
            foreach (var (k, v) in cn)
            {
                if (text.Contains(k + "层") || text.Contains(k + "楼")) { outp["floors"] = Math.Clamp(v, 1, 8); break; }
            }
        }

        if (text.Contains("玻璃") || lower.Contains("glass")) outp["material"] = "glass";
        else if (text.Contains("日式") || text.Contains("和风") || lower.Contains("japanese")) outp["material"] = "japanese";
        else if (text.Contains("科幻") || text.Contains("未来") || Regex.IsMatch(lower, "sci-?fi")) outp["material"] = "sf";
        else if (text.Contains("古石") || text.Contains("古代") || text.Contains("远古") || text.Contains("遗迹") || lower.Contains("ancient")) outp["material"] = "ancient";
        else if (text.Contains("金属") || text.Contains("铁制") || lower.Contains("metal")) outp["material"] = "metal";
        else if (text.Contains("石") || lower.Contains("stone")) outp["material"] = "stone";
        else if (text.Contains("木") || lower.Contains("wood")) outp["material"] = "wood";

        if (text.Contains("后门") || lower.Contains("back door")) outp["door_side"] = "back";
        else if (text.Contains("左门") || lower.Contains("left door")) outp["door_side"] = "left";
        else if (text.Contains("右门") || lower.Contains("right door")) outp["door_side"] = "right";
        else if (text.Contains("前门") || text.Contains("正门") || text.Contains("南门") || lower.Contains("front door")) outp["door_side"] = "front";

        if (text.Contains("无窗") || text.Contains("不要窗") || lower.Contains("no window")) outp["windows"] = false;
        else if (text.Contains("窗") || lower.Contains("window")) outp["windows"] = true;

        if (text.Contains("金字塔") || text.Contains("尖顶") || text.Contains("锥顶") || lower.Contains("pyramid") || lower.Contains("spire")) outp["roof"] = "pyramid";
        else if (text.Contains("平顶") || lower.Contains("flat")) outp["roof"] = "flat";

        if (text.Contains("围栏") || text.Contains("栏杆") || text.Contains("露台") || lower.Contains("fence") || lower.Contains("terrace")) outp["fence_terrace"] = true;
        if (text.Contains("帕鲁终端") || text.Contains("终端") || text.Contains("帕鲁盒") || lower.Contains("palbox") || lower.Contains("terminal")) outp["palbox"] = true;

        // 层高格数（1格 = 325cm 墙高）：支持「层高3格」「挑高4格」「4格层高」「层高4米」
        var fhGrid = Regex.Match(lower, @"(?:层高|挑高)\s*(\d+)\s*格");
        if (!fhGrid.Success) fhGrid = Regex.Match(lower, @"(\d+)\s*格\s*(?:层高|挑高)");
        if (fhGrid.Success)
        {
            outp["floor_height_grids"] = Math.Clamp(int.Parse(fhGrid.Groups[1].Value), 1, 6);
        }
        else
        {
            var fhM = Regex.Match(lower, @"(?:层高|挑高)\s*(\d+(?:\.\d+)?)\s*(?:米|m)");
            if (fhM.Success && double.TryParse(fhM.Groups[1].Value, out double meters))
                outp["floor_height_grids"] = Math.Clamp((int)Math.Round(meters * 100.0 / 325.0), 1, 6);
        }
        if (text.Contains("火柴盒")) outp["style"] = "classic";
        else if (text.Contains("八庭堡") || text.Contains("环海城堡")) outp["style"] = "sea_keep";
        else if (text.Contains("竞技场")) outp["style"] = "arena";
        else if (text.Contains("天守阁")) outp["style"] = "pagoda";
        else if (text.Contains("星环基地") || text.Contains("星际基地")) outp["style"] = "station";
        else if (text.Contains("八角灯楼") || text.Contains("八角楼")) outp["style"] = "lantern";
        else if (text.Contains("舰艏") || text.Contains("船头大厅")) outp["style"] = "prow";
        else if (text.Contains("蝶翼馆")) outp["style"] = "butterfly";
        else if (text.Contains("三湾船坞")) outp["style"] = "harbor";
        else if (text.Contains("回廊庭院")) outp["style"] = "cloister";
        else if (text.Contains("双塔堡")) outp["style"] = "citadel";
        else if (text.Contains("十字殿")) outp["style"] = "basilica";
        else if (text.Contains("退台") || text.Contains("水镜") || text.Contains("玻璃幕墙") || text.Contains("现代别墅") || text.Contains("现代风") || text.Contains("挑檐"))
            outp["style"] = "modern";
        else if (text.Contains("连廊") || text.Contains("门洞") || text.Contains("拱廊") || text.Contains("外廊") || text.Contains("柱廊") || text.Contains("海边别墅"))
            outp["style"] = "colonnade";


        if (text.Contains("无楼梯") || text.Contains("不要楼梯") || text.Contains("不需要楼梯") || text.Contains("不带楼梯") || lower.Contains("no stair"))
            outp["stairs"] = false;
        else if (text.Contains("楼梯") || lower.Contains("stair"))
            outp["stairs"] = true;
        if (!outp.ContainsKey("style"))
        {
            if (Regex.IsMatch(lower, "八个?庭院|八瓣|海上堡垒|八座平台|海上城堡")) outp["style"] = "sea_keep";
            else if (Regex.IsMatch(lower, "斗兽场|角斗场|环形看台")) outp["style"] = "arena";
            else if (Regex.IsMatch(lower, "日式城堡|和风城堡|层层飞檐")) outp["style"] = "pagoda";
            else if (Regex.IsMatch(lower, "空间站|太空站|环形科幻基地")) outp["style"] = "station";
            else if (Regex.IsMatch(lower, "双塔|两座塔")) outp["style"] = "citadel";
            else if (Regex.IsMatch(lower, "四合院|中庭|庭院|天井")) outp["style"] = "cloister";
            else if (Regex.IsMatch(lower, "灯塔|八角塔")) outp["style"] = "lantern";
        }
        if (Regex.IsMatch(lower, "(?:不要|不带|不设|不需要|无)(?:围栏|栏杆|露台)")) outp["fence_terrace"] = false;
        if (Regex.IsMatch(lower, "(?:不要|不带|不设|不需要|无)(?:帕鲁)?(?:终端|盒)")) outp["palbox"] = false;
        if (Regex.IsMatch(lower, "(?:不带|不设|不需要|不开)窗")) outp["windows"] = false;
        foreach (var (key,preset) in PlanTemplates.Presets)
        {
            if (!text.Contains(preset.Name)) continue;
            outp["style"]=key;
            outp.TryAdd("material",preset.Material);
            outp.TryAdd("floors",preset.Floors);
            outp.TryAdd("floor_height_grids",preset.FloorHeightGrids);
            outp.TryAdd("stairs",false);
            break;
        }
        return outp;
    }

    public static BuildParams Merge(BuildParams baseParams, Dictionary<string, object> extra)
    {
        var p = baseParams.Clone();
        if (extra.TryGetValue("w", out var w)) p.W = Convert.ToInt32(w);
        if (extra.TryGetValue("d", out var d)) p.D = Convert.ToInt32(d);
        if (extra.TryGetValue("floors", out var f)) p.Floors = Convert.ToInt32(f);
        if (extra.TryGetValue("floor_height_grids", out var fhg)) p.FloorHeightGrids = Convert.ToInt32(fhg);
        if (extra.TryGetValue("stairs", out var st)) p.Stairs = Convert.ToBoolean(st);
        if (extra.TryGetValue("material", out var m)) p.Material = (string)m;
        if (extra.TryGetValue("door_side", out var ds)) p.DoorSide = (string)ds;
        if (extra.TryGetValue("windows", out var win)) p.Windows = (bool)win;
        if (extra.TryGetValue("roof", out var r)) p.Roof = (string)r;
        if (extra.TryGetValue("fence_terrace", out var ft)) p.FenceTerrace = (bool)ft;
        if (extra.TryGetValue("palbox", out var pb)) p.Palbox = (bool)pb;
        if (extra.TryGetValue("style", out var sty)) p.Style = (string)sty;
        return BuildParams.Normalize(p);
    }
}

public sealed class BuildResult
{
    public CompactData Compact { get; set; } = new();
    public int BuildingCount { get; set; }
    public int TypeCount { get; set; }
    public int ConnectionCount { get; set; }
    public int FootprintW { get; set; }
    public int FootprintD { get; set; }
    public int HeightCm { get; set; }
    public string AnchorCorner { get; set; } = "front_left";
}

public sealed class CompactData
{
    public int V { get; set; } = 9;
    public List<string> Types { get; set; } = new();
    /// <summary>Each record: [ti(1-based), x, y, z, qx, qy, qz, qw]</summary>
    public List<double[]> Buildings { get; set; } = new();
    /// <summary>1-based index into Buildings</summary>
    public int Anchor { get; set; } = 1;
    /// <summary>Each conn: [si(1-based), ti(1-based), prop, sc(string), tc(string)]</summary>
    public List<object[]> Connections { get; set; } = new();
    /// <summary>SBB native paint array: each entry [buildingIndex1Based, color24(0..0xFFFFFF)]. Serialized as "p" only when non-empty.</summary>
    public List<int[]> Paints { get; set; } = new();
    /// <summary>Optional SBB anchor world transform "w": [x, y, z, qx, qy, qz, qw]. Preserved verbatim on round-trip.</summary>
    public List<double>? W { get; set; }
    /// <summary>Optional SBB external support rows "x": [si, targetTypeIdx, prop, sc, tc, tx, ty, tz, qx, qy, qz, qw].</summary>
    public List<object[]> ExternalSupports { get; set; } = new();
    /// <summary>Other unknown top-level fields (e.g. legacy "s") stored as raw JSON strings so re-export never drops them.</summary>
    public Dictionary<string, string> ExtraFields { get; set; } = new();
}

public static partial class Generator
{
    public const int GRID = 400;
    public const int EDGE = 200;
    public const int FLOOR_H = 325;

    private static readonly double[] QIdent = { 0, 0, 0, 1 };
    private static readonly double[] QYaw90 = { 0, 0, 0.7071068, 0.7071068 };

    private sealed record EdgeInfo(int Dx, int Dy, bool Yaw90, int Prop, string FSlot);

    private static readonly Dictionary<string, EdgeInfo> Edges = new()
    {
        ["+X"] = new EdgeInfo(1, 0, false, 2, "5"),
        ["-X"] = new EdgeInfo(-1, 0, false, 3, "4"),
        ["-Y"] = new EdgeInfo(0, -1, true, 4, "2"),
        ["+Y"] = new EdgeInfo(0, 1, true, 5, "3"),
    };

    private static double Round3(double v)
    {
        double r = Math.Floor(v * 1000 + 0.5) / 1000.0;
        return Math.Abs(r) < 0.0005 ? 0 : r;
    }

    public static void SetEdgeAnchor(CompactData data, string corner)
    {
        bool back = corner.StartsWith("back", StringComparison.Ordinal);
        bool right = corner.EndsWith("right", StringComparison.Ordinal);
        var foundations = data.Buildings.Select((row, index) => (row, index))
            .Where(piece => Catalog.Data.Items.TryGetValue(data.Types[(int)piece.row[0] - 1], out var item)
                && item.Role is "foundation" or "triangle_foundation")
            .OrderBy(piece => piece.row[3])
            .ThenBy(piece => back ? -piece.row[2] : piece.row[2])
            .ThenBy(piece => right ? -piece.row[1] : piece.row[1]);
        foreach (var piece in foundations)
        {
            BlueprintEditor.SetAnchorAndRebase(data, piece.index + 1);
            break;
        }
    }
    public static BuildResult Build(BuildParams rawParams)
    {
        var normalized = BuildParams.Normalize(rawParams);
        var res = BuildCore(normalized);
        if (normalized.Style is not ("classic" or "modern" or "colonnade" or "quad_platform"))
            ApplyLandmarkOptions(res, normalized);
        // Rebuild the saved-connection graph to match native Palworld adjacency (see NativeLinks.cs):
        // fixes isolated slabs ("support gate blocked all remaining candidates") and flattens the
        // unlock waves back into physical build order (upper-floor walls were built before their support).
        SetEdgeAnchor(res.Compact, normalized.Anchor);
        NativeLinks.Rebuild(res.Compact);
        res.ConnectionCount = res.Compact.Connections.Count;
        return res;
    }

    private static BuildResult BuildCore(BuildParams rawParams)
    {
        var p = BuildParams.Normalize(rawParams);
        if (PlanTemplates.Presets.ContainsKey(p.Style)) return PlanTemplates.Build(p);
        if (p.Style != "classic")
            return BuildStyledTemplate(p);
        var types = new List<string>();
        var typeIndex = new Dictionary<string, int>();
        var buildings = new List<double[]>();
        var connections = new List<object[]>();
        var connSeen = new HashSet<string>();
        int anchorIndex = 1;

        int ai = 0, aj = 0;
        switch (p.Anchor)
        {
            case "front_right": ai = p.W - 1; aj = 0; break;
            case "back_left": ai = 0; aj = p.D - 1; break;
            case "back_right": ai = p.W - 1; aj = p.D - 1; break;
            default: ai = 0; aj = 0; break;
        }

        int EnsureType(string bid)
        {
            if (!typeIndex.TryGetValue(bid, out int idx))
            {
                types.Add(bid);
                idx = types.Count;
                typeIndex[bid] = idx;
            }
            return idx;
        }

        int AddBuilding(string bid, double lx, double ly, double lz, double[] q)
        {
            int ti = EnsureType(bid);
            buildings.Add(new double[] { ti, Round3(lx), Round3(ly), Round3(lz), q[0], q[1], q[2], q[3] });
            return buildings.Count; // 1-based
        }

        void AddConn(int si, int ti, int prop, string sc, string tc)
        {
            string key = $"{si}|{ti}|{prop}|{sc}|{tc}";
            if (!connSeen.Add(key)) return;
            connections.Add(new object[] { si, ti, prop, sc, tc });
        }

        void AddBoth(int si, int ti, int propF, string scF, string tcF, int propR, string scR, string tcR)
        {
            AddConn(si, ti, propF, scF, tcF);
            AddConn(ti, si, propR, scR, tcR);
        }

        string foundationId = Catalog.Pick(p.Material, "foundation")
            ?? throw new InvalidOperationException("未找到该材质的地基建筑 ID：" + p.Material);
        var cellFound = new Dictionary<(int i, int j), int>();
        for (int i = 0; i < p.W; i++)
            for (int j = 0; j < p.D; j++)
            {
                double lx = (i - ai) * GRID, ly = (j - aj) * GRID;
                int idx = AddBuilding(foundationId, lx, ly, 0, QIdent);
                cellFound[(i, j)] = idx;
                if (i == ai && j == aj) anchorIndex = idx;
            }

        string doorEdgeDir = p.DoorSide switch
        {
            "front" => "-Y", "back" => "+Y", "left" => "-X", "right" => "+X", _ => "-Y"
        };
        int subW = p.FloorHeightGrids;
        double floorH = subW * FLOOR_H;

        // ---- Stairwell plan: N stairs per flight, 2 parallel lanes, slab holes at top of each lane ----
        var holesBySlab = new Dictionary<int, HashSet<(int i, int j)>>();
        var stairChains = new List<(int FloorIdx, List<(int i, int j, double z, double[] q)> Steps)>();

        if (p.Stairs && p.Floors > 1)
        {
            string stairsIdPlan = Catalog.Pick(p.Material, "stairs")
                ?? throw new InvalidOperationException("未找到该材质的楼梯建筑 ID：" + p.Material);
            if (!Catalog.Data.Items.TryGetValue(stairsIdPlan, out var stairItem) || stairItem.Role != "stairs")
                throw new InvalidOperationException($"材质 {p.Material} 的 stairs 角色未指向有效楼梯建筑：{stairsIdPlan}");

            // Candidate axes: (axisX, L along climb, P perpendicular width)
            var axisCandidates = p.W >= p.D
                ? new[] { (true, p.W, p.D), (false, p.D, p.W) }
                : new[] { (false, p.D, p.W), (true, p.W, p.D) };

            bool found = false, planAxisX = true, planForward = true;
            int planL = 0, planP = 0, planS0 = 0, planLaneA = 0, planLaneB = 1;

            foreach (bool wantForward in new[] { true, false })
            {
                if (!wantForward && subW < 2) continue; // side-platform layout needs subW >= 2 for start cells off holes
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
                    found = true;
                    planAxisX = ax; planForward = wantForward; planL = L; planP = P;
                    if (wantForward)
                    {
                        planS0 = 0;
                        // Perpendicular lanes away from door side so entrance row stays clear
                        int perpLanes = Math.Min(2, P);
                        bool avoidLowPerp = (ax && p.DoorSide == "front") || (!ax && p.DoorSide == "left");
                        int lp0 = perpLanes == 1 ? (avoidLowPerp && P >= 2 ? 1 : 0) : (avoidLowPerp ? P - 2 : 0);
                        planLaneA = lp0;
                        planLaneB = perpLanes == 2 ? lp0 + 1 : lp0;
                    }
                    else
                    {
                        planS0 = Math.Max(0, (L - subW) / 2);
                        planLaneA = 1; planLaneB = 2; // platforms at perp 0 and perp 3 (pure flat slab)
                    }
                    break;
                }
                if (found) break;
            }

            if (!found)
            {
                int minLong = subW == 1 ? 3 : subW + 1;
                throw new InvalidOperationException(
                    $"层高 {subW} 格（{floorH:0}cm）的双排楼梯在当前 {p.W}×{p.D} 格房屋内放不下楼梯及下楼平台。" +
                    $"请增大宽或深（建议至少 {minLong} 格长边），或把层高改为更小格数，或取消勾选「层间双排楼梯」。");
            }

            (int i, int j) ToIJ(int along, int perp) => planAxisX ? (along, perp) : (perp, along);
            // Stair local -X is uphill (verified from SM_Stair_Stone bounds & real blueprints)
            double[] qUp = planAxisX
                ? new[] { 0.0, 0.0, 1.0, 0.0 }                    // local -X -> world +X (yaw 180°)
                : new[] { 0.0, 0.0, 0.7071068, -0.7071068 };      // local -X -> world +Y (yaw -90°, matches real builds)

            var laneList = planLaneA == planLaneB ? new[] { planLaneA } : new[] { planLaneA, planLaneB };
            for (int f = 0; f < p.Floors - 1; f++)
            {
                int sStart = planForward ? planS0 + (subW == 1 ? f % 2 : 0) : planS0;
                double zFloor = f * floorH;
                foreach (int lp in laneList)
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
                foreach (int lp in laneList)
                {
                    var (hi, hj) = ToIJ(holeAlong, lp);
                    hs.Add((hi, hj));
                }
            }
        }

        // ---- Walls: subW stacked 325cm wall courses per floor ----
        int wallCoursesTotal = p.Floors * subW;
        var cellWall = new List<Dictionary<string, int>>(wallCoursesTotal);

        for (int s = 0; s < wallCoursesTotal; s++)
        {
            int f = s / subW, kSub = s % subW;
            double z = f * floorH + kSub * FLOOR_H;
            var dict = new Dictionary<string, int>();
            cellWall.Add(dict);
            void PlaceEdgeWall(int i, int j, string edgeKey)
            {
                var ed = Edges[edgeKey];
                double lx = (i - ai) * GRID + ed.Dx * EDGE;
                double ly = (j - aj) * GRID + ed.Dy * EDGE;
                string role = "wall";
                bool isDoor = (f == 0 && kSub == 0 && edgeKey == doorEdgeDir);
                if (isDoor)
                {
                    int doorAt = (edgeKey == "-Y" || edgeKey == "+Y") ? p.W / 2 : p.D / 2;
                    int pos = (edgeKey == "-Y" || edgeKey == "+Y") ? i : j;
                    if (pos == doorAt) role = "door_wall";
                }
                if (role == "wall" && p.Windows && (kSub == 0 && (f >= 1 || edgeKey != doorEdgeDir)))
                    role = "window_wall";

                string? bid = Catalog.Pick(p.Material, role) ?? Catalog.Pick(p.Material, "wall");
                if (bid == null) throw new InvalidOperationException("未找到墙体建筑 ID：" + p.Material);
                double[] q = ed.Yaw90 ? QYaw90 : QIdent;
                int widx = AddBuilding(bid, lx, ly, z, q);
                dict[$"{edgeKey}:{i}:{j}"] = widx;
                int fidx = cellFound[(i, j)];
                AddBoth(fidx, widx, ed.Prop, ed.FSlot, "1", 7, "1", ed.FSlot);
            }

            // Closed rectangular perimeter: 2*w + 2*d exterior edge walls per wall course
            for (int i = 0; i < p.W; i++)
            {
                PlaceEdgeWall(i, 0, "-Y");
                PlaceEdgeWall(i, p.D - 1, "+Y");
            }
            for (int j = 0; j <= p.D - 1; j++)
            {
                PlaceEdgeWall(0, j, "-X");
                PlaceEdgeWall(p.W - 1, j, "+X");
            }
        }

        for (int s = 0; s < wallCoursesTotal - 1; s++)
        {
            foreach (var key in cellWall[s].Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                int lowIdx = cellWall[s][key];
                if (cellWall[s + 1].TryGetValue(key, out int highIdx))
                    AddBoth(lowIdx, highIdx, 6, "0", "1", 7, "1", "0");
            }
        }

        // ---- Floor slabs & top roof: interior slabs leave stairwell holes; roof slab stays closed ----
        int topRoofZ = p.Floors * subW * FLOOR_H;
        var slabIdx = new Dictionary<int, Dictionary<(int i, int j), int>>();
        for (int f = 1; f <= p.Floors; f++)
        {
            double z = f * floorH;
            var mapForSlab = new Dictionary<(int i, int j), int>();
            slabIdx[f] = mapForSlab;
            HashSet<(int i, int j)>? holeSet = holesBySlab.TryGetValue(f, out var hs) ? hs : null;
            for (int i = 0; i < p.W; i++)
                for (int j = 0; j < p.D; j++)
                {
                    if (holeSet != null && holeSet.Contains((i, j))) continue;
                    bool wantPyramid = f == p.Floors && p.Roof == "pyramid";
                    string? bid = wantPyramid
                        ? Catalog.Pick(p.Material, "pyramid_roof")
                        : (Catalog.Pick(p.Material, "roof") ?? throw new InvalidOperationException("未找到平屋顶 ID：" + p.Material));
                    if (wantPyramid && (bid == null || !Catalog.Data.Items.TryGetValue(bid, out var roofItem) || roofItem.Role != "pyramid_roof"))
                        throw new InvalidOperationException($"材质 {p.Material} 未配置方锥尖顶（pyramid_roof），无法生成金字塔尖顶");
                    if (bid != null)
                    {
                        int ridx = AddBuilding(bid, (i - ai) * GRID, (j - aj) * GRID, z, QIdent);
                        mapForSlab[(i, j)] = ridx;
                    }
                }
        }

        if (p.FenceTerrace)
        {
            string fenceId = Catalog.Pick(p.Material, "fence") ?? "Ancient_Fence";
            void AddFenceEdge(int i, int j, string edgeKey)
            {
                var ed = Edges[edgeKey];
                double lx = (i - ai) * GRID + ed.Dx * EDGE;
                double ly = (j - aj) * GRID + ed.Dy * EDGE;
                AddBuilding(fenceId, lx, ly, topRoofZ, ed.Yaw90 ? QYaw90 : QIdent);
            }
            for (int i = 0; i < p.W; i++)
            {
                AddFenceEdge(i, 0, "-Y");
                AddFenceEdge(i, p.D - 1, "+Y");
            }
            for (int j = 0; j <= p.D - 1; j++)
            {
                AddFenceEdge(0, j, "-X");
                AddFenceEdge(p.W - 1, j, "+X");
            }
        }

        if (p.Palbox)
        {
            int pcx = (p.W - 1) / 2, pcy = (p.D - 1) / 2;
            double lx = (pcx - ai) * GRID, ly = (pcy - aj) * GRID;
            if (Math.Abs(lx) < 0.01 && Math.Abs(ly) < 0.01)
            {
                lx = ai == 0 ? 0 : -60;
                ly = aj == 0 ? 60 : -60;
            }
            AddBuilding("PalBoxV2", lx, ly, 0, QIdent);
        }

        // ---- Stairs placed last: chained per lane from underlying floor slab/foundation (native pattern) ----
        if (p.Stairs && p.Floors > 1)
        {
            string stairsId = Catalog.Pick(p.Material, "stairs")!;
            foreach (var (floorIdx, steps) in stairChains)
            {
                int prevIdx = 0;
                foreach (var (ci, cj, sz, sq) in steps)
                {
                    int sidx = AddBuilding(stairsId, (ci - ai) * GRID, (cj - aj) * GRID, sz, sq);
                    int parentIdx;
                    if (prevIdx > 0) parentIdx = prevIdx;
                    else if (floorIdx == 0) parentIdx = cellFound[(ci, cj)];
                    else if (slabIdx.TryGetValue(floorIdx, out var sm) && sm.TryGetValue((ci, cj), out int sPanel)) parentIdx = sPanel;
                    else parentIdx = anchorIndex;
                    AddConn(parentIdx, sidx, 1, "<nil>", "<nil>");
                    prevIdx = sidx;
                }
            }
        }

        var compact = new CompactData
        {
            V = 9,
            Types = types,
            Buildings = buildings,
            Anchor = anchorIndex,
            Connections = connections
        };

        return new BuildResult
        {
            Compact = compact,
            BuildingCount = buildings.Count,
            TypeCount = types.Count,
            ConnectionCount = connections.Count,
            FootprintW = p.W * GRID,
            FootprintD = p.D * GRID,
            HeightCm = (int)(p.Floors * floorH + (p.Roof == "pyramid" ? 150 : 0)),
            AnchorCorner = p.Anchor
        };
    }

    private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

    /// <summary>Schema 9 validation aligned with SBB native BlueprintJsonSchema.validate:
    /// allows co-located/overlapping pieces with different rotations (common in real builds) and non-unit quaternions
    /// (SBB normalizes quaternions during hydration). Checks finite numbers and index/color bounds.</summary>
    public static (bool Ok, string? Error) Validate(CompactData c)
    {
        if (c.V != 9) return (false, "compact.v 必须为 9");
        if (c.Types.Count == 0) return (false, "类型字典为空");
        for (int i = 0; i < c.Types.Count; i++)
            if (string.IsNullOrWhiteSpace(c.Types[i])) return (false, $"第 {i + 1} 个构件类型名为空");
        if (c.Buildings.Count == 0) return (false, "建筑数组为空");
        if (c.Anchor < 1 || c.Anchor > c.Buildings.Count) return (false, "锚点索引越界");
        for (int i = 0; i < c.Buildings.Count; i++)
        {
            var r = c.Buildings[i];
            if (r == null || r.Length < 8) return (false, $"建筑记录 {i + 1} 长度不足");
            double ti = r[0];
            if (ti < 1 || ti > c.Types.Count || ti % 1 != 0) return (false, $"建筑 {i + 1} 类型索引无效");
            for (int k = 1; k < r.Length; k++)
                if (!IsFinite(r[k])) return (false, $"建筑 {i + 1} 坐标/旋转/缩放包含非有限数值");
        }
        foreach (var edge in c.Connections)
        {
            if (edge == null || edge.Length < 5) return (false, "连接记录长度不足");
            int si = Convert.ToInt32(edge[0]), ti = Convert.ToInt32(edge[1]), prop = Convert.ToInt32(edge[2]);
            if (si < 1 || si > c.Buildings.Count || ti < 1 || ti > c.Buildings.Count) return (false, "连接索引越界");
            if (prop < 1 || prop > 17) return (false, "连接属性索引无效");
        }
        var paintedSeen = new HashSet<int>();
        foreach (var p in c.Paints)
        {
            if (p == null || p.Length < 2) return (false, "涂色记录长度不足");
            if (p[0] < 1 || p[0] > c.Buildings.Count) return (false, $"涂色建筑序号越界：{p[0]}");
            if (p[1] < 0 || p[1] > 0xFFFFFF) return (false, $"涂色颜色超出 RGB24 范围：{p[1]}");
            if (!paintedSeen.Add(p[0])) return (false, $"同一建筑存在重复涂色记录：{p[0]}");
        }
        if (c.W != null)
        {
            if (c.W.Count < 7) return (false, "锚点世界坐标 w 长度不足");
            foreach (var v in c.W) if (!IsFinite(v)) return (false, "锚点世界坐标 w 包含非有限数值");
        }
        foreach (var e in c.ExternalSupports)
        {
            if (e == null || e.Length < 12) return (false, "外部支撑 x 记录长度不足（需 12 项）");
            int si = Convert.ToInt32(e[0]), tti = Convert.ToInt32(e[1]), prop = Convert.ToInt32(e[2]);
            if (si < 1 || si > c.Buildings.Count) return (false, "外部支撑源建筑索引越界");
            if (tti < 1 || tti > c.Types.Count) return (false, "外部支撑目标类型索引越界");
            if (prop < 1 || prop > 17) return (false, "外部支撑连接属性索引无效");
            for (int k = 5; k < 12; k++) if (!IsFinite(Convert.ToDouble(e[k]))) return (false, "外部支撑变换包含非有限数值");
        }
        return (true, null);
    }
}





