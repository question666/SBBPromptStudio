using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SBBPromptStudioApp;

public sealed record ExtractedCode(string Code, string SourceHint, CompactData Compact);

public static class BlueprintCodeExtractor
{
    // SBB native Transport.PREFIX is "PWB9D." followed by Base64URL (A-Z a-z 0-9 - _)
    private static readonly Regex CodeTokenRegex = new(@"PWB9D\.[A-Za-z0-9\-_]+=*", RegexOptions.Compiled);
    private static readonly Regex CodeWrappedRegex = new(@"PWB9D\.[A-Za-z0-9\-_\s=]{30,}", RegexOptions.Compiled);

    public static List<ExtractedCode> ExtractFromText(string? text)
    {
        var found = new List<ExtractedCode>();
        if (string.IsNullOrWhiteSpace(text)) return found;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var failures = new List<string>();

        void TryAdd(string candidate, string hint)
        {
            try
            {
                string c = candidate.Trim();
                if (!c.StartsWith(Pwb9Codec.Prefix, StringComparison.Ordinal)) return;
                var comp = Pwb9Codec.DecodeToCompact(c);
                if (comp.V != 9) { failures.Add($"版本 v={comp.V} 非 9"); return; }
                var (ok, err) = Generator.Validate(comp);
                if (!ok) { failures.Add(err ?? "Schema 校验未通过"); return; }
                // Keep original code verbatim (already lossless-decoded) so w/x/scale/s fields stay untouched
                if (seen.Add(c))
                    found.Add(new ExtractedCode(c, $"{hint}（{comp.Buildings.Count} 件）", comp));
            }
            catch (Exception ex)
            {
                if (failures.Count < 3) failures.Add(ex.Message);
            }
        }

        foreach (Match m in CodeTokenRegex.Matches(text))
            TryAdd(m.Value, "识别到 PWB9D 蓝图码");

        // Fallback: codes line-wrapped across multiple lines
        foreach (Match m in CodeWrappedRegex.Matches(text))
        {
            string joined = Regex.Replace(m.Value, @"\s+", "");
            if (!seen.Any(s => s == Pwb9Codec.Prefix + joined[Pwb9Codec.Prefix.Length..]))
                TryAdd(joined, "识别到跨行 PWB9D 蓝图码");
        }

        if (found.Count > 0) return found;

        // Try pure JSON: raw compact {"v":9,...} or SBB record {"blueprint_code":"..."}
        string trimmed = text.Trim();
        if (trimmed.StartsWith("{") || trimmed.StartsWith("["))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                CollectFromJsonElement(doc.RootElement, seen, found, "JSON 内容");
            }
            catch
            {
                // Not strict JSON; ignore
            }
        }
        return found;
    }

    public static List<ExtractedCode> ExtractFromFile(string filePath)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists) throw new FileNotFoundException("找不到文件：" + filePath, filePath);
        if (info.Length > 64L * 1024 * 1024)
            throw new InvalidOperationException("文件超过 64 MB，未作为蓝图码文本文件读取：" + info.Name);

        string text = File.ReadAllText(filePath, Encoding.UTF8);
        var found = ExtractFromText(text);
        if (found.Count > 0)
            return found.Select(f => f with { SourceHint = Path.GetFileName(filePath) + " · " + f.SourceHint }).ToList();

        bool hasPwbToken = CodeTokenRegex.IsMatch(text);
        string extraHint = hasPwbToken
            ? "\n文件中检测到了 PWB9D. 前缀，但未通过解压/CRC32/Schema 校验（常见原因：复制或换行损坏、非 SBB 完整码）。"
            : "";

        // SBB library index (SimpleBuildingBlueprints.library.json): resolve record_file siblings
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("entries", out var entries)
                && entries.ValueKind == JsonValueKind.Array)
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? "";
                var seen = new HashSet<string>(StringComparer.Ordinal);
                int read = 0;
                foreach (var e in entries.EnumerateArray())
                {
                    if (read++ >= 200) break;
                    string? rf = e.TryGetProperty("record_file", out var rfEl) ? rfEl.GetString() : null;
                    if (string.IsNullOrWhiteSpace(rf)) continue;
                    string rp = Path.Combine(dir, rf);
                    if (!File.Exists(rp)) continue;
                    string subName = e.TryGetProperty("name", out var nmEl) ? (nmEl.GetString() ?? "") : "";
                    string rtext = File.ReadAllText(rp, Encoding.UTF8);
                    foreach (var item in ExtractFromText(rtext))
                    {
                        if (seen.Add(item.Code))
                            found.Add(item with { SourceHint = $"库条目「{subName}」({rf})" });
                    }
                }
                if (found.Count > 0) return found;
            }
        }
        catch (JsonException)
        {
            // Fall through to binary error below
        }

        throw new InvalidOperationException($"未在文件「{info.Name}」中识别到有效的 PWB9D 蓝图码或 compact JSON。{extraHint}\n支持：纯蓝图码 txt、聊天记录/带说明的 txt、SBB 库记录 SBB_Blueprint_*.json、库索引 library.json、直接 compact JSON。");
    }

    private static void CollectFromJsonElement(JsonElement el, HashSet<string> seen, List<ExtractedCode> found, string hint)
    {
        void AddCompact(CompactData c, string label)
        {
            var (ok, _) = Generator.Validate(c);
            if (!ok || c.V != 9) return;
            string code = Pwb9Codec.EncodeCompact(c);
            if (seen.Add(code)) found.Add(new ExtractedCode(code, $"{label}（{c.Buildings.Count} 件）", c));
        }

        if (el.ValueKind == JsonValueKind.Object)
        {
            if (el.TryGetProperty("blueprint_code", out var bc) && bc.ValueKind == JsonValueKind.String)
            {
                foreach (var item in ExtractFromText(bc.GetString() ?? ""))
                    if (seen.Add(item.Code)) found.Add(item with { SourceHint = "JSON blueprint_code 字段 · " + item.SourceHint });
                if (found.Count > 0) return;
            }
            if (el.TryGetProperty("v", out _) && el.TryGetProperty("t", out _) && el.TryGetProperty("b", out _))
            {
                try { AddCompact(Pwb9Codec.JsonToCompact(el.GetRawText()), "compact JSON 重新编码"); } catch { }
                return;
            }
            foreach (var p in el.EnumerateObject()) CollectFromJsonElement(p.Value, seen, found, hint);
        }
        else if (el.ValueKind == JsonValueKind.Array)
        {
            int limit = 0;
            foreach (var item in el.EnumerateArray())
            {
                if (limit++ > 200) break;
                CollectFromJsonElement(item, seen, found, hint);
            }
        }
        else if (el.ValueKind == JsonValueKind.String)
        {
            string s = el.GetString() ?? "";
            if (s.Contains(Pwb9Codec.Prefix, StringComparison.Ordinal))
            {
                foreach (var item in ExtractFromText(s))
                    if (seen.Add(item.Code)) found.Add(item);
            }
        }
    }
}
