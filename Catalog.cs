using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SBBPromptStudioApp;

public sealed class Vec3
{
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("z")] public double Z { get; set; }
}

public sealed class CatalogItem
{
    [JsonPropertyName("zh")] public string Zh { get; set; } = "";
    [JsonPropertyName("en")] public string En { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("material")] public string Material { get; set; } = "";
    [JsonPropertyName("box")] public Vec3 Box { get; set; } = new() { X = 100, Y = 100, Z = 100 };
    [JsonPropertyName("offset")] public Vec3 Offset { get; set; } = new();
    [JsonPropertyName("cat")] public string Cat { get; set; } = "";
    [JsonPropertyName("cat_zh")] public string CatZh { get; set; } = "";
    [JsonPropertyName("sub")] public string Sub { get; set; } = "";
    [JsonPropertyName("sort_id")] public int SortId { get; set; }
    [JsonPropertyName("icon")] public string Icon { get; set; } = "";
    [JsonPropertyName("desc")] public string Desc { get; set; } = "";
    [JsonPropertyName("materials_text")] public string MaterialsText { get; set; } = "";
    [JsonPropertyName("pv")] public double[]? Pv { get; set; }
    /// <summary>Official DT_BuildObjectDataTable.bIsPaintable (151 items in Storage &amp; Foundation sets).</summary>
    [JsonPropertyName("paintable")] public bool Paintable { get; set; }
}

public sealed class CategoryInfo
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("zh")] public string Zh { get; set; } = "";
}

public sealed class PresetInfo
{
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("w")] public int W { get; set; } = 3;
    [JsonPropertyName("d")] public int D { get; set; } = 3;
    [JsonPropertyName("floors")] public int Floors { get; set; } = 1;
    [JsonPropertyName("material")] public string Material { get; set; } = "wood";
    [JsonPropertyName("roof")] public string Roof { get; set; } = "flat";
    [JsonPropertyName("windows")] public bool Windows { get; set; } = true;
    [JsonPropertyName("fence_terrace")] public bool FenceTerrace { get; set; }
    [JsonPropertyName("palbox")] public bool Palbox { get; set; }
}

public sealed class CatalogRoot
{
    [JsonPropertyName("material_roles")] public Dictionary<string, Dictionary<string, string>> MaterialRoles { get; set; } = new();
    [JsonPropertyName("role_fallbacks")] public Dictionary<string, List<string>> RoleFallbacks { get; set; } = new();
    [JsonPropertyName("categories")] public List<CategoryInfo> Categories { get; set; } = new();
    [JsonPropertyName("items")] public Dictionary<string, CatalogItem> Items { get; set; } = new();
    [JsonPropertyName("presets")] public List<PresetInfo> Presets { get; set; } = new();
}

public static class Catalog
{
    private static readonly Lazy<CatalogRoot> LazyRoot = new(LoadRoot);
    public static CatalogRoot Data => LazyRoot.Value;

    private static CatalogRoot LoadRoot()
    {
        var asm = Assembly.GetExecutingAssembly();
        using Stream? s = asm.GetManifestResourceStream("SBBPromptStudioApp.catalog_data.json")
            ?? asm.GetManifestResourceStream("catalog_data.json");
        if (s == null) throw new InvalidOperationException("未找到内置建筑目录 catalog_data.json");
        using var doc = JsonDocument.Parse(s);
        var root = JsonSerializer.Deserialize<CatalogRoot>(doc.RootElement.GetRawText())
            ?? throw new InvalidOperationException("建筑目录解析为空");
        // Rebuild Items with case-insensitive lookup so both official RowName casing and legacy
        // SBB type_template casing resolve to the same canonical key.
        root.Items = new Dictionary<string, CatalogItem>(root.Items, StringComparer.OrdinalIgnoreCase);
        return root;
    }

    public static string? Pick(string material, string role)
    {
        var d = Data;
        List<string> chain = d.RoleFallbacks.TryGetValue(role, out var fb) && fb.Count > 0
            ? fb : new List<string> { role };
        d.MaterialRoles.TryGetValue(material, out var roles);
        foreach (var r in chain)
        {
            if (roles != null && roles.TryGetValue(r, out var id) && !string.IsNullOrEmpty(id)) return id;
        }
        string? defId = role switch
        {
            "fence" => "Ancient_Fence",
            "stairs" => "Stone_Stair",
            "pillar" => "Stone_pillar",
            "foundation" => "Stone_Foundation",
            "window_wall" => "Stone_WindowWall",
            _ => null
        };
        if (defId != null && d.Items.ContainsKey(defId)) return defId;
        return null;
    }

    // SBB compares the displayed FName case-sensitively during preview and dispatch.
    private static readonly Dictionary<string, string> DisplayNames = System.Linq.Enumerable.ToDictionary(
        new[] { "Stone_Foundation", "Stone_Roof", "Stone_Stair", "SF_Pillars", "Metal_Foundation" },
        name => name, StringComparer.OrdinalIgnoreCase);

    private static readonly Lazy<Dictionary<string, string>> BuildNames = new(() =>
        System.Linq.Enumerable.ToDictionary(Data.Items.Keys, key => key, ExportName, StringComparer.OrdinalIgnoreCase));

    public static string? CanonicalKey(string id) =>
        BuildNames.Value.TryGetValue(id, out var name) ? name : null;

    public static string ExportName(string id) =>
        DisplayNames.TryGetValue(id, out var name) ? name : id;
}
