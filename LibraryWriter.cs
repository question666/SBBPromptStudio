using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SBBPromptStudioApp;

public static class LibraryWriter
{
    public static string DefaultLibraryDirectory
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleBuildingBlueprints");

    public static string Fingerprint(string code)
    {
        ulong hash = 5381;
        foreach (byte b in Encoding.UTF8.GetBytes(code))
            hash = (hash * 33 + b) & 0xFFFFFFFFUL;
        return hash.ToString("x8");
    }

    public static string ValidateName(string? raw)
    {
        string s = (raw ?? "").Trim();
        if (s.Length == 0) throw new InvalidOperationException("蓝图名称不能为空");
        foreach (char c in s)
            if (char.IsControl(c)) throw new InvalidOperationException("蓝图名称包含控制字符");
        if (s.Length > 64) throw new InvalidOperationException("蓝图名称不能超过 64 个字符");
        if (Encoding.UTF8.GetByteCount(s) > 256) throw new InvalidOperationException("蓝图名称字节数超限");
        return s;
    }

    private static string? NormalizeCategory(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim();
        if (s.Length > 32) s = s[..32];
        return s.Length == 0 ? null : s;
    }

    /// <summary>Atomic UTF-8 write matching SBB's atomic_write: .tmp -> verify -> old to .bak -> promote.</summary>
    private static void AtomicWrite(string path, string content)
    {
        string tmp = path + ".tmp";
        string bak = path + ".bak";
        if (File.Exists(tmp)) File.Delete(tmp);
        var utf8NoBom = new UTF8Encoding(false);
        File.WriteAllBytes(tmp, utf8NoBom.GetBytes(content));
        string verify = File.ReadAllText(tmp, Encoding.UTF8);
        if (!string.Equals(verify, content, StringComparison.Ordinal))
        {
            File.Delete(tmp);
            throw new IOException("临时文件写入校验失败：" + path);
        }
        if (File.Exists(path))
        {
            if (File.Exists(bak)) File.Delete(bak);
            File.Move(path, bak);
        }
        File.Move(tmp, path);
    }

    public static string SaveToSbbLibrary(string name, string blueprintCode, string? category = null, string? libraryDir = null)
    {
        // Authoritative decode: verifies CRC32 + deflate + schema version and gives exact building count
        var compact = Pwb9Codec.DecodeToCompact(blueprintCode);
        if (compact.V != 9) throw new InvalidOperationException("仅支持 Schema v9 蓝图入库");
        string normName = ValidateName(name);
        string? normCat = NormalizeCategory(category);

        string dir = string.IsNullOrWhiteSpace(libraryDir) ? DefaultLibraryDirectory : libraryDir.Trim();
        Directory.CreateDirectory(dir);
        string indexPath = Path.Combine(dir, "SimpleBuildingBlueprints.library.json");

        // Safety snapshot of previous index in a dedicated subfolder
        string backupDir = Path.Combine(dir, "sbbps_backups");
        if (File.Exists(indexPath))
        {
            Directory.CreateDirectory(backupDir);
            File.Copy(indexPath, Path.Combine(backupDir, $"library_{DateTime.Now:yyyyMMdd_HHmmss}.json"), overwrite: true);
        }

        JsonObject indexObj;
        if (File.Exists(indexPath))
        {
            string existingJson = File.ReadAllText(indexPath, Encoding.UTF8);
            indexObj = JsonNode.Parse(existingJson) as JsonObject
                ?? throw new InvalidOperationException("现有 SBB 库索引格式异常，已停止写入以免损坏");
            if (indexObj["schema_version"]?.GetValue<int>() != 1 || indexObj["entries"] is not JsonArray)
                throw new InvalidOperationException("现有 SBB 库索引版本不受支持，已停止写入");
        }
        else
        {
            indexObj = new JsonObject { ["schema_version"] = 1, ["entries"] = new JsonArray() };
        }

        var entriesArr = (JsonArray)indexObj["entries"]!;
        string fp = Fingerprint(blueprintCode);
        var existingIds = new HashSet<string>(entriesArr
            .Select(e => e?["id"]?.GetValue<string>() ?? "").Where(s => s.Length > 0));

        DateTime now = DateTime.UtcNow;
        string stampCompact = now.ToString("yyyyMMddTHHmmss'Z'");
        string stampIso = now.ToString("yyyy-MM-ddTHH:mm:ss'Z'");
        string idBase = $"{stampCompact}_{fp}_";
        int seq = 0;
        string id;
        while (true)
        {
            id = $"{idBase}{seq:D3}";
            string recCandidate = Path.Combine(dir, $"SBB_Blueprint_{id}.json");
            if (!existingIds.Contains(id) && !File.Exists(recCandidate)) break;
            seq++;
        }

        string recordFile = $"SBB_Blueprint_{id}.json";
        string thumbFile = $"SBB_Thumbnail_{id}.png";

        var entry = new JsonObject
        {
            ["id"] = id,
            ["name"] = normName,
            ["created_at_utc"] = stampIso,
            ["building_count"] = compact.Buildings.Count,
            ["blueprint_schema_version"] = compact.V,
            ["code_chars"] = blueprintCode.Length,
            ["fingerprint"] = fp,
            ["record_file"] = recordFile,
            ["thumbnail_file"] = thumbFile,
            ["thumbnail_state"] = "pending",
        };
        if (normCat != null) entry["category"] = normCat;

        var record = new JsonObject
        {
            ["schema_version"] = 1,
            ["id"] = id,
            ["metadata"] = entry.DeepClone(),
            ["blueprint_code"] = blueprintCode,
        };

        var serOpts = new JsonSerializerOptions { WriteIndented = false };
        string recordJson = record.ToJsonString(serOpts);
        string recordPath = Path.Combine(dir, recordFile);

        AtomicWrite(recordPath, recordJson);
        entriesArr.Insert(0, entry.DeepClone());
        try
        {
            AtomicWrite(indexPath, indexObj.ToJsonString(serOpts));
        }
        catch
        {
            try { File.Delete(recordPath); } catch { }
            throw;
        }
        return Path.Combine(dir, recordFile);
    }
}
