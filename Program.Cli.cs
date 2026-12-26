using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SBBPromptStudioApp;

/// <summary>
/// Headless CLI entry points added in v1.4.4 so external tools (e.g. the WorkBuddy
/// sbb-blueprint-studio skill) drive the exact same desktop Generator / PaintHelper /
/// Pwb9Codec / LibraryWriter engine without opening a window and without any UE4SS Lua mod.
/// All commands print a single UTF-8 JSON object to stdout (ok=true/false).
/// </summary>
public static partial class Program
{
    private sealed class CliArgs
    {
        private readonly Dictionary<string, string> _kv = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _flags = new(StringComparer.OrdinalIgnoreCase);

        public CliArgs(string[] args)
        {
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if (!a.StartsWith("--", StringComparison.Ordinal)) continue;
                string key = a[2..];
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    _kv[key] = args[i + 1];
                    i++;
                }
                else
                {
                    _flags.Add(key);
                }
            }
        }

        public string? Get(string key) => _kv.TryGetValue(key, out var v) ? v : null;
        public bool HasFlag(string key) => _flags.Contains(key) || _kv.ContainsKey(key);
    }

    private static readonly JsonSerializerOptions CliJsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    private static void WriteCliJson(object result)
    {
        // WinExe without attached console throws IOException("句柄无效") on Console.OutputEncoding;
        // write UTF-8 bytes straight to the standard output stream handle instead.
        using var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        writer.WriteLine(JsonSerializer.Serialize(result, CliJsonOpts));
    }

    public static int RunHeadlessCli(string[] args)
    {
        var ca = new CliArgs(args);
        string cmd = args[0];
        try
        {
            object result = cmd.ToLowerInvariant() switch
            {
                "--cli-build" => CliBuild(ca),
                "--cli-code" => CliCode(ca),
                "--cli-encode" => CliEncodeCompact(ca),
                "--cli-capabilities" => CliCapabilities(),
                "--cli-selftest" => CliSelfTest(ca.Get("out-dir")),
                _ => throw new InvalidOperationException("未知命令行参数: " + cmd),
            };
            WriteCliJson(result);
            bool ok = result is Dictionary<string, object?> d && d.TryGetValue("ok", out var v) && v is true;
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            WriteCliJson(new Dictionary<string, object?>
            {
                ["ok"] = false,
                ["error"] = ex.Message,
            });
            return 1;
        }
    }

    private static JsonElement CompactAsElement(CompactData c)
        => JsonDocument.Parse(Pwb9Codec.CompactToJson(c)).RootElement.Clone();

    private static Dictionary<string, object> ParseParamsDict(string? jsonOrFile)
    {
        string json = jsonOrFile ?? "";
        if (json.TrimStart().StartsWith("{") == false && File.Exists(json))
            json = File.ReadAllText(json, Encoding.UTF8);
        using var doc = JsonDocument.Parse(json);
        var raw = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        string? anchor = null;
        string? name = null;
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            string k = prop.Name.Trim().ToLowerInvariant().Replace("__", "_");
            // normalize camelCase / PascalCase aliases to snake_case expected by BuildParams.Merge
            k = k switch
            {
                "w" or "width" => "w",
                "d" or "depth" => "d",
                "floors" or "floor" => "floors",
                "floor_height_grids" or "floorheightgrids" => "floor_height_grids",
                "stairs" => "stairs",
                "material" => "material",
                "door_side" or "doorside" => "door_side",
                "windows" => "windows",
                "roof" => "roof",
                "fence_terrace" or "fenceterrace" => "fence_terrace",
                "palbox" => "palbox",
                "style" => "style",
                "anchor" => "anchor",
                "name" => "name",
                _ => k,
            };
            switch (prop.Value.ValueKind)
            {
                case JsonValueKind.Number:
                    raw[k] = prop.Value.GetDouble();
                    break;
                case JsonValueKind.True:
                    raw[k] = true;
                    break;
                case JsonValueKind.False:
                    raw[k] = false;
                    break;
                case JsonValueKind.String:
                    raw[k] = prop.Value.GetString() ?? "";
                    break;
            }
        }
        // Merge only recognizes snake_case keys; handle anchor/name separately
        var clean = new Dictionary<string, object>();
        foreach (var kv in raw)
        {
            if (kv.Key == "anchor" && kv.Value is string asStr) anchor = asStr;
            else if (kv.Key == "name" && kv.Value is string nmStr) name = nmStr;
            else clean[kv.Key] = kv.Value;
        }
        if (anchor != null) clean["__anchor"] = anchor;
        if (name != null) clean["__name"] = name;
        return clean;
    }

    private static HousePaintScheme BuildPaintScheme(string? paintSpec)
    {
        var scheme = new HousePaintScheme();
        if (!string.IsNullOrWhiteSpace(paintSpec))
        {
            foreach (var part in paintSpec.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length != 2) continue;
                string key = kv[0].Trim().ToLowerInvariant();
                int col = PaintHelper.ParseHexColor(kv[1].Trim());
                scheme.Enabled = true;
                switch (key)
                {
                    case "wall": scheme.WallColor24 = col; break;
                    case "roof": scheme.RoofColor24 = col; break;
                    case "foundation": scheme.FoundationColor24 = col; break;
                    case "stairs": scheme.StairsColor24 = col; break;
                    case "fence": scheme.FenceColor24 = col; break;
                    case "storage": scheme.StorageColor24 = col; break;
                    default: throw new InvalidOperationException("未知涂色分组: " + key + "（支持 wall/roof/foundation/stairs/fence/storage）");
                }
            }
        }
        if (paintSpec != null && paintSpec.Contains("none", StringComparison.OrdinalIgnoreCase))
            scheme.Enabled = false;
        return scheme;
    }

    private static Dictionary<string, object?> CliBuild(CliArgs ca)
    {
        if (ca.Get("prompt") != null) throw new InvalidOperationException("请使用 --params 或 --image");
        string? paramsSpec = ca.Get("params");
        string? imagePath = ca.Get("image");
        if (imagePath == null && string.IsNullOrWhiteSpace(paramsSpec))
            throw new InvalidOperationException("--cli-build 需要提供 --image 或 --params");

        var extraParams = string.IsNullOrWhiteSpace(paramsSpec)
            ? new Dictionary<string, object>()
            : ParseParamsDict(paramsSpec);
        var p = new BuildParams();
        var mergeDict = extraParams.Where(kv => !kv.Key.StartsWith("__", StringComparison.Ordinal)).ToDictionary(kv => kv.Key, kv => kv.Value);
        if (mergeDict.Count > 0)
            p = BuildParams.Merge(p, mergeDict);
        if (extraParams.TryGetValue("__anchor", out var anObj) && anObj is string anStr)
            p.Anchor = anStr;
        if (extraParams.TryGetValue("__name", out var nmObj) && nmObj is string nmStr)
            p.Name = nmStr;
        string? cliName = ca.Get("name");
        if (!string.IsNullOrWhiteSpace(cliName)) p.Name = cliName;
        p = BuildParams.Normalize(p);

        var scheme = BuildPaintScheme(ca.Get("paint"));
        BuildResult res;
        if (imagePath != null)
        {
            var image = new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.GetFullPath(imagePath)));
            var generated = ReferenceImageAnalyzer.GenerateApproximate(image, p.Name,
                viewMode: ca.Get("view") ?? "auto", overrides: mergeDict);
            p = generated.Params;
            res = generated.Result;
            if (anObj is string corner) Generator.SetEdgeAnchor(res.Compact, corner);
        }
        else res = Generator.Build(p);
        var compact = res.Compact;
        if ((imagePath == null && (p.Style != "sea_keep" || scheme.Enabled)) || ca.Get("paint") != null) PaintHelper.ApplyScheme(compact, scheme);
        var (ok, err) = Generator.Validate(compact);
        if (!ok) throw new InvalidOperationException("Generator.Validate 未通过: " + err);

        string code = Pwb9Codec.EncodeCompact(compact);
        string? libraryRecord = null;
        if (ca.HasFlag("save-library") && !ca.HasFlag("no-library"))
            libraryRecord = LibraryWriter.SaveToSbbLibrary(p.Name, code, ca.Get("category"), ca.Get("library-dir"));

        string? txtPath = null;
        if (ca.Get("out-dir") is string outDir && !string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
            string safe = string.Concat(p.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || char.IsControl(ch) ? '_' : ch)).Trim('.', ' ');
            if (safe.Length == 0) safe = "blueprint";
            if (safe.Length > 40) safe = safe[..40];
            if (ca.HasFlag("preview")) PreviewRenderer.SavePng(compact, 0, Path.Combine(outDir, safe + ".png"));
            txtPath = Path.Combine(outDir, safe + ".blueprint.txt");
            File.WriteAllText(txtPath, code + "\n", new UTF8Encoding(false));
        }

        return new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["name"] = p.Name,
            ["code"] = code,
            ["code_length"] = code.Length,
            ["compact"] = CompactAsElement(compact),
            ["buildings"] = res.BuildingCount,
            ["base_review"] = BaseReview.Inspect(res.Compact),
            ["types"] = res.TypeCount,
            ["connections"] = res.ConnectionCount,
            ["paints"] = compact.Paints.Count,
            ["params"] = new Dictionary<string, object?>
            {
                ["w"] = p.W, ["d"] = p.D, ["floors"] = p.Floors, ["floor_height_grids"] = p.FloorHeightGrids,
                ["stairs"] = p.Stairs, ["material"] = p.Material, ["door_side"] = p.DoorSide,
                ["windows"] = p.Windows, ["roof"] = p.Roof, ["fence_terrace"] = p.FenceTerrace,
                ["palbox"] = p.Palbox, ["anchor"] = p.Anchor, ["style"] = p.Style,
            },
            ["library_saved"] = libraryRecord != null,
            ["library_record_path"] = libraryRecord,
            ["code_txt_path"] = txtPath != null ? Path.GetFullPath(txtPath) : null,
        };
    }

    private static CompactData ReadCodeInput(CliArgs ca, out string rawCode)
    {
        string? codeFile = ca.Get("code-file");
        string? codeArg = ca.Get("code");
        if (!string.IsNullOrWhiteSpace(codeFile))
            rawCode = File.ReadAllText(codeFile, Encoding.UTF8).Trim();
        else if (!string.IsNullOrWhiteSpace(codeArg))
            rawCode = codeArg.Trim();
        else
            throw new InvalidOperationException("需要提供 --code 或 --code-file");

        // Accept txt file content or metadata wrapper by extracting the PWB9D. token if needed
        if (!rawCode.StartsWith(Pwb9Codec.Prefix, StringComparison.Ordinal))
        {
            int idx = rawCode.IndexOf(Pwb9Codec.Prefix, StringComparison.Ordinal);
            if (idx >= 0)
            {
                rawCode = rawCode[idx..];
                int end = rawCode.IndexOfAny(new[] { '\r', '\n', ' ', '\t' });
                if (end > 0) rawCode = rawCode[..end];
            }
        }
        return Pwb9Codec.DecodeToCompact(rawCode);
    }

    private static Dictionary<string, object?> CliCode(CliArgs ca)
    {
        var compact = ReadCodeInput(ca, out string rawCode);
        if (compact.V != 9) throw new InvalidOperationException("仅支持 Schema v9 蓝图码（当前 v=" + compact.V + "）");
        var (ok, err) = Generator.Validate(compact);
        if (!ok) throw new InvalidOperationException("Generator.Validate 未通过: " + err);

        string name = ca.Get("name") ?? "SBB Blueprint";
        string? libraryRecord = null;
        if (ca.HasFlag("save-library") && !ca.HasFlag("no-library"))
            libraryRecord = LibraryWriter.SaveToSbbLibrary(name, rawCode, ca.Get("category"), ca.Get("library-dir"));

        string? txtPath = null;
        if (ca.Get("out-dir") is string outDir && !string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
            string safe = string.Concat(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || char.IsControl(ch) ? '_' : ch)).Trim('.', ' ');
            if (safe.Length == 0) safe = "blueprint";
            if (safe.Length > 40) safe = safe[..40];
            if (ca.HasFlag("preview")) PreviewRenderer.SavePng(compact, 0, Path.Combine(outDir, safe + ".png"));
            txtPath = Path.Combine(outDir, safe + ".blueprint.txt");
            File.WriteAllText(txtPath, rawCode + "\n", new UTF8Encoding(false));
        }

        return new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["name"] = name,
            ["code"] = rawCode,
            ["code_length"] = rawCode.Length,
            ["compact"] = CompactAsElement(compact),
            ["buildings"] = compact.Buildings.Count,
            ["types"] = compact.Types.Count,
            ["connections"] = compact.Connections.Count,
            ["paints"] = compact.Paints.Count,
            ["library_saved"] = libraryRecord != null,
            ["library_record_path"] = libraryRecord,
            ["code_txt_path"] = txtPath != null ? Path.GetFullPath(txtPath) : null,
        };
    }

    private static Dictionary<string, object?> CliEncodeCompact(CliArgs ca)
    {
        string? compactFile = ca.Get("compact-file");
        if (string.IsNullOrWhiteSpace(compactFile) || !File.Exists(compactFile))
            throw new InvalidOperationException("--cli-encode 需要提供有效的 --compact-file");
        var compact = Pwb9Codec.JsonToCompact(File.ReadAllText(compactFile, Encoding.UTF8));
        var (ok, err) = Generator.Validate(compact);
        if (!ok) throw new InvalidOperationException("Generator.Validate 未通过: " + err);
        string code = Pwb9Codec.EncodeCompact(compact);

        string name = ca.Get("name") ?? "SBB Blueprint";
        string? libraryRecord = null;
        if (ca.HasFlag("save-library") && !ca.HasFlag("no-library"))
            libraryRecord = LibraryWriter.SaveToSbbLibrary(name, code, ca.Get("category"), ca.Get("library-dir"));

        string? txtPath = null;
        if (ca.Get("out-dir") is string outDir && !string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
            string safe = string.Concat(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || char.IsControl(ch) ? '_' : ch)).Trim('.', ' ');
            if (safe.Length == 0) safe = "blueprint";
            if (safe.Length > 40) safe = safe[..40];
            if (ca.HasFlag("preview")) PreviewRenderer.SavePng(compact, 0, Path.Combine(outDir, safe + ".png"));
            txtPath = Path.Combine(outDir, safe + ".blueprint.txt");
            File.WriteAllText(txtPath, code + "\n", new UTF8Encoding(false));
        }

        return new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["name"] = name,
            ["code"] = code,
            ["code_length"] = code.Length,
            ["compact"] = CompactAsElement(compact),
            ["buildings"] = compact.Buildings.Count,
            ["types"] = compact.Types.Count,
            ["connections"] = compact.Connections.Count,
            ["paints"] = compact.Paints.Count,
            ["library_saved"] = libraryRecord != null,
            ["library_record_path"] = libraryRecord,
            ["code_txt_path"] = txtPath != null ? Path.GetFullPath(txtPath) : null,
        };
    }

    private static object CliCapabilities()
    {
        var items = Catalog.Data.Items;
        return new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["version"] = "2.0.8",
            ["engine"] = "SBBPromptStudio desktop headless CLI (Generator + PaintHelper + Pwb9Codec + LibraryWriter)",
            ["commands"] = new[] { "--cli-build", "--cli-code", "--cli-encode", "--cli-capabilities", "--cli-selftest" },
            ["styles"] = new[] { "classic", "modern", "colonnade", "sea_keep", "lantern", "prow", "butterfly", "station", "arena", "pagoda", "cloister", "citadel", "basilica" }.Concat(PlanTemplates.Presets.Keys).ToArray(),
            ["materials"] = new[] { "wood", "stone", "metal", "ancient", "glass", "japanese", "sf" },
            ["catalog_item_count"] = items.Count,
            ["official_paintable_count"] = items.Values.Count(x => x.Paintable),
        };
    }

    public static Dictionary<string, object?> CliSelfTest(string? outDirArg)
    {
        string dir = string.IsNullOrWhiteSpace(outDirArg)
            ? Path.Combine(Path.GetTempPath(), "sbbps_clitest_" + Guid.NewGuid().ToString("N")[..8])
            : outDirArg;
        string libDir = Path.Combine(dir, "test_library");
        int passed = 0;
        try
        {
            // 1. Perimeter closure across sizes via CLI build (detects the historical missing j=0 side-wall bug)
            for (int w = 1; w <= 4; w++)
            {
                for (int d = 1; d <= 3; d++)
                {
                    var bp = BuildParams.Normalize(new BuildParams { W = w, D = d, Floors = 2, Material = "stone", Windows = true, Roof = "flat", FenceTerrace = false, Stairs = false });
                    var res = Generator.Build(bp);
                    var check = Generator.Validate(res.Compact);
                    if (!check.Ok) throw new Exception($"perimeter validate failed w={w} d={d}: {check.Error}");
                    // Wall count per floor with windows+door: outer perimeter edges = 2*w + 2*d; each edge has a wall-type piece (door/window/normal)
                    string[] wallPrefixes = { "Stone_Wall", "Stone_WindowWall", "Stone_DoorWall", "Stone_DoorWall_R", "Stone_DoorWall_L" };
                    int perimWallish = 0;
                    for (int bi = 0; bi < res.Compact.Buildings.Count; bi++)
                    {
                        string tid = res.Compact.Types[(int)res.Compact.Buildings[bi][0] - 1];
                        if (tid.Contains("Wall", StringComparison.OrdinalIgnoreCase) && !tid.Contains("Half", StringComparison.OrdinalIgnoreCase))
                            perimWallish++;
                    }
                    if (perimWallish < (2 * w + 2 * d) * 2)
                        throw new Exception($"perimeter wall undercount for w={w} d={d}: got {perimWallish}, expected >= {(2 * w + 2 * d) * 2}");
                }
            }
            passed++;

            // Template parameters and paint through the temporary library.
            var buildRes = CliBuild(new CliArgs(new[] { "x", "--params", "{\"w\":5,\"d\":4}", "--paint", "wall=2F63D8,roof=E9C42C", "--out-dir", dir, "--save-library", "--library-dir", libDir }));
            string code1 = (string)buildRes["code"]!;
            if (!(bool)buildRes["library_saved"]!) throw new Exception("save-library did not write");
            var rt = Pwb9Codec.DecodeToCompact(code1);
            if (rt.Buildings.Count != Convert.ToInt32(buildRes["buildings"])) throw new Exception("roundtrip building count mismatch");
            if (rt.Paints.Count == 0) throw new Exception("CLI paint did not apply paints");
            passed++;

            // 3. CLI encode of raw compact (layout-style) and CLI decode/save
            string compactFile = Path.Combine(dir, "compact_test.json");
            File.WriteAllText(compactFile, Pwb9Codec.CompactToJson(rt), new UTF8Encoding(false));
            var encRes = CliEncodeCompact(new CliArgs(new[] { "x", "--compact-file", compactFile, "--name", "重编码验证", "--out-dir", dir, "--save-library", "--library-dir", libDir }));
            var codeRes = CliCode(new CliArgs(new[] { "x", "--code-file", (string)encRes["code_txt_path"]! }));
            if (Convert.ToInt32(codeRes["buildings"]) != rt.Buildings.Count) throw new Exception("cli encode->code file mismatch");
            passed++;

            // 4. Official library index sanity in temp dir
            string idxJson = File.ReadAllText(Path.Combine(libDir, "SimpleBuildingBlueprints.library.json"), Encoding.UTF8);
            using var doc = JsonDocument.Parse(idxJson);
            if (doc.RootElement.GetProperty("schema_version").GetInt32() != 1) throw new Exception("library schema_version != 1");
            if (doc.RootElement.GetProperty("entries").GetArrayLength() != 2) throw new Exception("expected 2 entries in temp library");
            passed++;

            return new Dictionary<string, object?> { ["ok"] = true, ["passed"] = passed, ["dir"] = dir, ["message"] = "CLI selftest 4/4 passed" };
        }
        catch (Exception ex)
        {
            return new Dictionary<string, object?> { ["ok"] = false, ["passed"] = passed, ["error"] = ex.Message, ["detail"] = ex.ToString() };
        }
    }
}








