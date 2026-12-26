using System.Windows.Media;
using System.Text.RegularExpressions;

namespace SBBPromptStudioApp;

public sealed class HousePaintScheme
{
    public bool Enabled { get; set; }
    public int? WallColor24 { get; set; }
    public int? RoofColor24 { get; set; }
    public int? FoundationColor24 { get; set; }
    public int? StairsColor24 { get; set; }
    public int? FenceColor24 { get; set; }
    public int? StorageColor24 { get; set; }

    public HousePaintScheme Clone() => (HousePaintScheme)MemberwiseClone();
}

public static class PaintHelper
{
    public const string OfficialRuleSummary = "官方 DT_BuildObjectDataTable 标记 bIsPaintable 的共 151 件：收纳类 30 件全部可涂；建造类木材/石材/金属/玻璃/简约(科幻)/古石 6 套组件（共 121 件）可涂。和风套件、大门外门、生产/帕鲁设施等官方不支持涂色。";

    /// <summary>Curated 24-color palette (sRGB hex without #). All values are valid SBB color24 RGB values.</summary>
    public static readonly (string Name, string Hex)[] PaletteSwatches =
    {
        ("纯白", "F5F5F2"), ("米白", "EAE2CE"), ("奶油黄", "F2E3A8"), ("浅灰", "C4CAD2"),
        ("中灰", "8A929C"), ("深灰", "4C525B"), ("炭黑", "23262B"), ("哑光黑", "15171B"),
        ("砖红", "B83B32"), ("鲜红", "E33B35"), ("酒红", "7C2233"), ("珊瑚粉", "F07C7A"),
        ("樱花粉", "F5A6C8"), ("洋红", "D947A8"), ("橙色", "F08A2E"), ("金黄", "E9C42C"),
        ("嫩黄", "F7E46B"), ("橄榄绿", "8E9A46"), ("草绿", "58B957"), ("薄荷绿", "7FE0B8"),
        ("翡翠绿", "1F9D6B"), ("墨绿", "255B45"), ("天蓝", "4EB7E8"), ("湖蓝", "2694C4"),
        ("宝蓝", "2F63D8"), ("藏青", "243B6B"), ("薰衣草紫", "A88BEB"), ("深紫", "6E44B8"),
        ("原木棕", "A87646"), ("巧克力棕", "5E3D26"),
    };

    public static int ColorToColor24(Color c) => (c.R << 16) | (c.G << 8) | c.B;
    public static Color Color24ToColor(int color24) => Color.FromRgb((byte)((color24 >> 16) & 0xFF), (byte)((color24 >> 8) & 0xFF), (byte)(color24 & 0xFF));

    public static string ToHex(int color24) => "#" + color24.ToString("X6");

    public static int ParseHexColor(string hex)
    {
        string s = hex.Trim().TrimStart('#');
        if (s.Length == 3) s = string.Concat(s.Select(ch => new string(ch, 2)));
        if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out int v) || v < 0 || v > 0xFFFFFF)
            throw new FormatException("颜色格式应为 #RRGGBB，例如 #E33B35");
        return v;
    }

    private static readonly Dictionary<string, int> NamedColors = new()
    {
        ["纯白"] = 0xF5F5F2, ["白色"] = 0xF2F2F0, ["白"] = 0xF2F2F0,
        ["米白"] = 0xEAE2CE, ["米色"] = 0xE6D8B8,
        ["浅灰"] = 0xC4CAD2, ["灰色"] = 0x8A929C, ["灰"] = 0x8A929C,
        ["深灰"] = 0x4C525B, ["黑色"] = 0x23262B, ["黑"] = 0x23262B,
        ["砖红"] = 0xB83B32, ["暗红"] = 0x7C2233, ["红色"] = 0xE33B35, ["红"] = 0xE33B35,
        ["粉色"] = 0xF5A6C8, ["粉红"] = 0xF5A6C8, ["粉"] = 0xF5A6C8,
        ["橙色"] = 0xF08A2E, ["橘色"] = 0xF08A2E, ["橙"] = 0xF08A2E,
        ["黄色"] = 0xE9C42C, ["金黄"] = 0xE9C42C, ["黄"] = 0xE9C42C,
        ["薄荷绿"] = 0x7FE0B8, ["绿色"] = 0x58B957, ["草绿"] = 0x58B957, ["绿"] = 0x58B957,
        ["天蓝"] = 0x4EB7E8, ["浅蓝"] = 0x4EB7E8, ["青色"] = 0x4EB7E8, ["青"] = 0x4EB7E8,
        ["深蓝"] = 0x243B6B, ["蓝色"] = 0x2F63D8, ["蓝"] = 0x2F63D8,
        ["紫色"] = 0x6E44B8, ["紫"] = 0x6E44B8,
        ["棕色"] = 0xA87646, ["咖啡色"] = 0x5E3D26, ["巧克力色"] = 0x5E3D26,
    };

    /// <summary>Parse prompt paint hints such as 「红墙蓝顶」「红色外墙 蓝色屋顶」「#FF0000墙」 into color24 values.</summary>
    public static Dictionary<string, object> ParsePrompt(string? text)
    {
        var outp = new Dictionary<string, object>();
        if (string.IsNullOrWhiteSpace(text)) return outp;
        string s = Regex.Replace(text, @"金色?(?=\s*(?:的\s*)?(?:屋顶|房顶|顶|外墙|墙|地基))", "金黄");

        if (s.Contains("无涂色") || s.Contains("不要涂色") || s.Contains("取消涂色") || s.Contains("不涂色"))
        {
            outp["paint_enabled"] = false;
            return outp;
        }

        var hits = new List<(int Start, int Len, int Color24)>();
        // Hex colors first
        foreach (Match m in Regex.Matches(s, @"#[0-9A-Fa-f]{6}\b"))
            hits.Add((m.Index, m.Length, ParseHexColor(m.Value)));
        // Named colors (longest names first at same start to avoid double counting 蓝 inside 天蓝)
        var orderedKeys = NamedColors.Keys.OrderByDescending(k => k.Length).ToList();
        foreach (string key in orderedKeys)
        {
            int pos = 0;
            while (true)
            {
                int idx = s.IndexOf(key, pos, StringComparison.Ordinal);
                if (idx < 0) break;
                if (!hits.Any(h => idx < h.Start + h.Len && idx + key.Length > h.Start))
                    hits.Add((idx, key.Length, NamedColors[key]));
                pos = idx + key.Length;
            }
        }
        if (hits.Count == 0) return outp;

        hits = hits.OrderBy(h => h.Start).ToList();
        int? wall = null, roof = null, found = null;
        for (int i = 0; i < hits.Count; i++)
        {
            var h = hits[i];
            int end = i + 1 < hits.Count ? hits[i + 1].Start : Math.Min(s.Length, h.Start + h.Len + 8);
            string after = s[(h.Start + h.Len)..end];
            string before = s[Math.Max(0, h.Start - 3)..h.Start];

            bool toRoof = Regex.IsMatch(after, @"^\s*(的)?\s*(屋顶|房顶|顶)") || Regex.IsMatch(before, @"(屋顶|房顶)$");
            bool toFound = Regex.IsMatch(after, @"^\s*(的)?\s*地基") || before.EndsWith("地基");
            if (toFound) found = h.Color24;
            else if (toRoof) roof = h.Color24;
            else if (Regex.IsMatch(after, @"^\s*(的)?\s*(外墙|墙面|墙|外墙漆)") || Regex.IsMatch(before, @"(外墙|墙面|墙)$"))
                wall = h.Color24;
            else if (wall == null)
                wall = h.Color24; // single unqualified color (e.g. 粉色小房子) -> wall paint
            else if (roof == null)
                roof = h.Color24; // second unqualified color -> roof paint
        }

        outp["paint_enabled"] = true;
        if (wall.HasValue) outp["wall_color24"] = wall.Value;
        if (roof.HasValue) outp["roof_color24"] = roof.Value;
        if (found.HasValue) outp["foundation_color24"] = found.Value;
        return outp;
    }

    public static bool IsPaintableIndex(CompactData c, int index1)
    {
        if (index1 < 1 || index1 > c.Buildings.Count) return false;
        string bid = c.Types[(int)c.Buildings[index1 - 1][0] - 1];
        return Catalog.Data.Items.TryGetValue(bid, out var it) && it.Paintable;
    }

    public static int? GetPaint24(CompactData c, int index1)
    {
        foreach (var pe in c.Paints)
            if (pe[0] == index1) return pe[1];
        return null;
    }

    public static bool SetPaint(CompactData c, int index1, int? color24, bool onlyOfficialPaintable = true)
    {
        if (index1 < 1 || index1 > c.Buildings.Count) return false;
        if (onlyOfficialPaintable && color24.HasValue && !IsPaintableIndex(c, index1)) return false;
        c.Paints.RemoveAll(pe => pe[0] == index1);
        if (color24.HasValue)
            c.Paints.Add(new[] { index1, color24.Value & 0xFFFFFF });
        c.Paints.Sort((a, b) => a[0].CompareTo(b[0]));
        return true;
    }

    internal static string GroupOf(CatalogItem it)
    {
        return it.Role switch
        {
            "wall" or "triangle_wall" or "diagonal_wall" or "window_wall" or "door_wall" or "wall_gate" => "wall",
            "roof" or "pyramid_roof" or "triangle_roof" or "sloped_roof" => "roof",
            "foundation" or "triangle_foundation" => "foundation",
            "stairs" or "corner_stair" => "stairs",
            "fence" or "diagonal_fence" => "fence",
            _ => "other",
        };
    }

    /// <summary>
    /// Apply house scheme to a compact. Only writes p entries for items with official Paintable=true.
    /// Clears previous paint on all managed group items first so scheme toggles cleanly.
    /// </summary>
    public static (int Painted, int SkippedNonPaintable) ApplyScheme(CompactData c, HousePaintScheme? scheme)
    {
        var managedIndices = new List<int>();
        for (int i = 0; i < c.Buildings.Count; i++)
        {
            string bid = c.Types[(int)c.Buildings[i][0] - 1];
            if (!Catalog.Data.Items.TryGetValue(bid, out var it)) continue;
            string grp = GroupOf(it);
            if (grp != "other" || (it.CatZh is "收纳")) managedIndices.Add(i + 1);
        }
        foreach (int idx1 in managedIndices) SetPaint(c, idx1, null, false);

        int painted = 0, skipped = 0;
        if (scheme == null || !scheme.Enabled) return (0, 0);

        for (int i = 0; i < c.Buildings.Count; i++)
        {
            string bid = c.Types[(int)c.Buildings[i][0] - 1];
            if (!Catalog.Data.Items.TryGetValue(bid, out var it)) continue;
            string grp = GroupOf(it);
            int? col = grp switch
            {
                "wall" => scheme.WallColor24,
                "roof" => scheme.RoofColor24,
                "foundation" => scheme.FoundationColor24,
                "stairs" => scheme.StairsColor24,
                "fence" => scheme.FenceColor24,
                _ => scheme.StorageColor24,
            };
            if (!col.HasValue) continue;
            if (!it.Paintable) { skipped++; continue; }
            SetPaint(c, i + 1, col.Value);
            painted++;
        }
        return (painted, skipped);
    }

    public static (string Label, HousePaintScheme Scheme)[] PresetSchemes => new (string, HousePaintScheme)[]
    {
        ("红白田园", new HousePaintScheme { Enabled = true, WallColor24 = 0xF5F5F2, RoofColor24 = 0xB83B32, FoundationColor24 = 0x8A929C }),
        ("蓝顶白墙", new HousePaintScheme { Enabled = true, WallColor24 = 0xF5F5F2, RoofColor24 = 0x2F63D8, FoundationColor24 = 0x8A929C }),
        ("粉色城堡", new HousePaintScheme { Enabled = true, WallColor24 = 0xF5A6C8, RoofColor24 = 0x6E44B8, StairsColor24 = 0xF5F5F2, FenceColor24 = 0xF5F5F2 }),
        ("薄荷小屋", new HousePaintScheme { Enabled = true, WallColor24 = 0x7FE0B8, RoofColor24 = 0x255B45, FoundationColor24 = 0xEAE2CE }),
        ("黑金现代", new HousePaintScheme { Enabled = true, WallColor24 = 0x23262B, RoofColor24 = 0xE9C42C, StairsColor24 = 0xE9C42C }),
        ("天蓝海岸", new HousePaintScheme { Enabled = true, WallColor24 = 0xEAE2CE, RoofColor24 = 0x4EB7E8, StairsColor24 = 0xF5F5F2, FenceColor24 = 0xF5F5F2 }),
    };
}


