using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace SBBPromptStudioApp;

public static class Pwb9Codec
{
    public const string Prefix = "PWB9D.";
    private const string B64Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    // RFC 1951 length codes 257..285
    private static readonly int[] LengthBase = { 3,4,5,6,7,8,9,10,11,13,15,17,19,23,27,31,35,43,51,59,67,83,99,115,131,163,195,227,258 };
    private static readonly int[] LengthExtra = { 0,0,0,0,0,0,0,0,1,1,1,1,2,2,2,2,3,3,3,3,4,4,4,4,5,5,5,5,0 };
    private static readonly int[] DistBase = { 1,2,3,4,5,7,9,13,17,25,33,49,65,97,129,193,257,385,513,769,1025,1537,2049,3073,4097,6145,8193,12289,16385,24577 };
    private static readonly int[] DistExtra = { 0,0,0,0,1,1,2,2,3,3,4,4,5,5,6,6,7,7,8,8,9,9,10,10,11,11,12,12,13,13 };

    public static string EncodeJsonToCode(string json)
    {
        byte[] raw = Encoding.UTF8.GetBytes(json);
        byte[] compressed = DeflateFixed(raw);
        using var ms = new MemoryStream();
        WriteVarUInt(ms, (uint)raw.Length);
        uint crc = Crc32(raw);
        for (int i = 0; i < 4; i++) ms.WriteByte((byte)((crc >> (8 * i)) & 0xFF));
        ms.Write(compressed, 0, compressed.Length);
        return Prefix + Base64UrlEncode(ms.ToArray());
    }

    public static string DecodeCodeToJson(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("蓝图码为空");
        string s = code.Trim();
        if (!s.StartsWith(Prefix, StringComparison.Ordinal))
            throw new InvalidOperationException("仅支持 PWB9D. 开头的 SBB 蓝图码");
        byte[] data = Base64UrlDecode(s[Prefix.Length..]);
        int pos = 0;
        uint jsonSize = ReadVarUInt(data, ref pos);
        if (pos + 4 > data.Length) throw new InvalidOperationException("蓝图码损坏：CRC32 不完整");
        uint expectCrc = (uint)(data[pos] | (data[pos + 1] << 8) | (data[pos + 2] << 16) | (data[pos + 3] << 24));
        pos += 4;
        byte[] comp = data[pos..];
        byte[] raw = Inflate(comp, (int)jsonSize);
        if ((uint)raw.Length != jsonSize)
            throw new InvalidOperationException($"蓝图码解压长度不符（期望 {jsonSize}，实际 {raw.Length}）");
        uint actualCrc = Crc32(raw);
        if (actualCrc != expectCrc) throw new InvalidOperationException("蓝图码 CRC32 校验失败（内容可能复制不全）");
        return Encoding.UTF8.GetString(raw);
    }

    public static string CompactToJson(CompactData c)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = false }))
        {
            w.WriteStartObject();
            w.WriteNumber("v", c.V);
            w.WriteStartArray("t");
            foreach (var t in c.Types) w.WriteStringValue(Catalog.ExportName(t));
            w.WriteEndArray();

            w.WriteStartArray("b");
            foreach (var r in c.Buildings)
            {
                w.WriteStartArray();
                w.WriteNumberValue((int)r[0]);
                int last = Math.Min(r.Length, 11);
                for (int k = 1; k < last; k++) w.WriteNumberValue(r[k]);
                w.WriteEndArray();
            }
            w.WriteEndArray();

            w.WriteNumber("a", c.Anchor);
            if (c.Connections.Count > 0)
            {
                w.WriteStartArray("c");
                foreach (var e in c.Connections)
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(Convert.ToInt32(e[0]));
                    w.WriteNumberValue(Convert.ToInt32(e[1]));
                    w.WriteNumberValue(Convert.ToInt32(e[2]));
                    w.WriteStringValue(Convert.ToString(e[3]) ?? "");
                    w.WriteStringValue(Convert.ToString(e[4]) ?? "");
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            if (c.Paints.Count > 0)
            {
                w.WriteStartArray("p");
                foreach (var pe in c.Paints)
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(pe[0]);
                    w.WriteNumberValue(pe[1]);
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            if (c.W != null && c.W.Count >= 7)
            {
                w.WriteStartArray("w");
                foreach (var v in c.W) w.WriteNumberValue(v);
                w.WriteEndArray();
            }
            if (c.ExternalSupports.Count > 0)
            {
                w.WriteStartArray("x");
                foreach (var e in c.ExternalSupports)
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(Convert.ToInt32(e[0]));
                    w.WriteNumberValue(Convert.ToInt32(e[1]));
                    w.WriteNumberValue(Convert.ToInt32(e[2]));
                    w.WriteStringValue(Convert.ToString(e[3]) ?? "<nil>");
                    w.WriteStringValue(Convert.ToString(e[4]) ?? "<nil>");
                    for (int k = 5; k < 12; k++) w.WriteNumberValue(Convert.ToDouble(e[k]));
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            foreach (var kv in c.ExtraFields)
            {
                if (kv.Key is "v" or "t" or "b" or "a" or "c" or "p" or "w" or "x") continue;
                w.WritePropertyName(kv.Key);
                w.WriteRawValue(kv.Value, skipInputValidation: true);
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static CompactData JsonToCompact(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var c = new CompactData { V = root.GetProperty("v").GetInt32() };
        foreach (var t in root.GetProperty("t").EnumerateArray()) c.Types.Add(t.GetString() ?? "");
        foreach (var b in root.GetProperty("b").EnumerateArray())
        {
            var rawItems = b.EnumerateArray().ToArray();
            int n = Math.Min(11, rawItems.Length);
            if (n >= 8)
            {
                var arr = new double[n];
                for (int k = 0; k < n; k++) arr[k] = rawItems[k].GetDouble();
                c.Buildings.Add(arr);
            }
        }
        c.Anchor = root.TryGetProperty("a", out var aEl) ? aEl.GetInt32() : 1;
        c.Connections = new List<object[]>();
        if (root.TryGetProperty("c", out var cEl) && cEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in cEl.EnumerateArray())
            {
                var items = e.EnumerateArray().ToArray();
                if (items.Length >= 5)
                    c.Connections.Add(new object[] { items[0].GetInt32(), items[1].GetInt32(), items[2].GetInt32(), ConnectSlotText(items[3]), ConnectSlotText(items[4]) });
            }
        }
        if (root.TryGetProperty("p", out var pEl) && pEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var pe in pEl.EnumerateArray())
            {
                var items = pe.EnumerateArray().ToArray();
                if (items.Length >= 2)
                    c.Paints.Add(new[] { items[0].GetInt32(), items[1].GetInt32() });
            }
        }
        if (root.TryGetProperty("w", out var wEl) && wEl.ValueKind == JsonValueKind.Array)
        {
            var list = new List<double>();
            foreach (var v in wEl.EnumerateArray()) list.Add(v.GetDouble());
            if (list.Count >= 7) c.W = list;
        }
        if (root.TryGetProperty("x", out var xEl) && xEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in xEl.EnumerateArray())
            {
                var items = row.EnumerateArray().ToArray();
                if (items.Length >= 12)
                {
                    var rec = new object[12];
                    rec[0] = items[0].GetInt32(); rec[1] = items[1].GetInt32(); rec[2] = items[2].GetInt32();
                    rec[3] = ConnectSlotText(items[3]); rec[4] = ConnectSlotText(items[4]);
                    for (int k = 5; k < 12; k++) rec[k] = items[k].GetDouble();
                    c.ExternalSupports.Add(rec);
                }
            }
        }
        foreach (var prop in root.EnumerateObject())
        {
            if (prop.Name is "v" or "t" or "b" or "a" or "c" or "p" or "w" or "x") continue;
            c.ExtraFields[prop.Name] = prop.Value.GetRawText();
        }
        return c;
    }

    public static string EncodeCompact(CompactData c)
    {
        var (ok, err) = Generator.Validate(c);
        if (!ok) throw new InvalidOperationException("蓝图数据校验失败：" + err);
        return EncodeJsonToCode(CompactToJson(c));
    }

    public static CompactData DecodeToCompact(string code) => JsonToCompact(DecodeCodeToJson(code));

    private static void WriteVarUInt(Stream s, uint value)
    {
        while (true)
        {
            byte b = (byte)(value & 0x7F);
            value >>= 7;
            if (value != 0) b |= 0x80;
            s.WriteByte(b);
            if (value == 0) break;
        }
    }

    private static uint ReadVarUInt(byte[] data, ref int pos)
    {
        uint value = 0;
        int shift = 0;
        for (int i = 0; i < 5; i++)
        {
            if (pos >= data.Length) throw new InvalidOperationException("蓝图码损坏：JSON 长度字段不完整");
            byte b = data[pos++];
            value |= (uint)((b & 0x7F) << shift);
            if ((b & 0x80) == 0) return value;
            shift += 7;
        }
        throw new InvalidOperationException("蓝图码损坏：JSON 长度字段过长");
    }

    private static string Base64UrlEncode(byte[] data)
        => Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static byte[] Base64UrlDecode(string s)
    {
        string t = s.Replace('-', '+').Replace('_', '/');
        while (t.Length % 4 != 0) t += "=";
        return Convert.FromBase64String(t);
    }

    private static string ConnectSlotText(JsonElement el)
        => el.ValueKind == JsonValueKind.String ? (el.GetString() ?? "<nil>") : el.GetRawText();

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>Inflate via .NET DeflateStream (supports stored, fixed, and dynamic blocks for reading external codes).</summary>
    private static byte[] Inflate(byte[] comp, int expectedSize)
    {
        using var input = new MemoryStream(comp);
        using var ds = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream(Math.Max(expectedSize, 1024));
        ds.CopyTo(output);
        return output.ToArray();
    }

    // ---- RFC 1951 Fixed-Huffman DEFLATE encoder (SBB's pure-Lua decoder rejects dynamic blocks) ----

    private sealed class BitWriter
    {
        private readonly MemoryStream _ms = new();
        private uint _buf;
        private int _count;
        public void Write(uint value, int bits)
        {
            if (bits <= 0) return;
            uint mask = (1u << bits) - 1u;
            _buf |= (value & mask) << _count;
            _count += bits;
            while (_count >= 8)
            {
                _ms.WriteByte((byte)(_buf & 0xFF));
                _buf >>= 8;
                _count -= 8;
            }
        }
        public byte[] Finish()
        {
            if (_count > 0) { _ms.WriteByte((byte)(_buf & 0xFF)); _buf = 0; _count = 0; }
            return _ms.ToArray();
        }
    }

    private static uint ReverseBits(uint value, int count)
    {
        uint r = 0;
        for (int i = 0; i < count; i++) { r = (r << 1) | (value & 1u); value >>= 1; }
        return r;
    }

    private static void WriteFixedSymbol(BitWriter w, int symbol)
    {
        if (symbol <= 143) w.Write(ReverseBits((uint)(0x30 + symbol), 8), 8);
        else if (symbol <= 255) w.Write(ReverseBits((uint)(0x190 + symbol - 144), 9), 9);
        else if (symbol <= 279) w.Write(ReverseBits((uint)(symbol - 256), 7), 7);
        else w.Write(ReverseBits((uint)(0xC0 + symbol - 280), 8), 8);
    }

    public static byte[] DeflateFixed(byte[] data)
    {
        var w = new BitWriter();
        w.Write(1, 1); // BFINAL = 1
        w.Write(1, 2); // BTYPE = 01 fixed Huffman

        // Hash chains: map 3-byte hash -> head index, prev index per position
        var head = new Dictionary<int, int>();
        var prev = new int[data.Length];
        Array.Fill(prev, -1);

        static int Hash3(byte[] d, int p) => ((d[p] << 16) | (d[p + 1] << 8) | d[p + 2]) & 0xFFFFFF;

        void Insert(int pos)
        {
            if (pos + 2 >= data.Length) return;
            int h = Hash3(data, pos);
            prev[pos] = head.TryGetValue(h, out int old) ? old : -1;
            head[h] = pos;
        }

        int FindMatch(int pos, out int bestDist)
        {
            bestDist = 0;
            if (pos + 2 >= data.Length) return 0;
            int maxLen = Math.Min(258, data.Length - pos);
            int bestLen = 2, chain = 0;
            int cand = head.TryGetValue(Hash3(data, pos), out int h0) ? h0 : -1;
            while (cand >= 0 && chain < 128)
            {
                int dist = pos - cand;
                if (dist > 32768) break;
                if (data[cand + bestLen] == data[pos + bestLen])
                {
                    int len = 0;
                    while (len < maxLen && data[cand + len] == data[pos + len]) len++;
                    if (len > bestLen)
                    {
                        bestLen = len;
                        bestDist = dist;
                        if (len == maxLen) break;
                    }
                }
                cand = prev[cand];
                chain++;
            }
            return bestLen >= 3 ? bestLen : 0;
        }

        int position = 0;
        while (position < data.Length)
        {
            int mLen = FindMatch(position, out int mDist);
            if (mLen >= 3)
            {
                // Match length symbol (257..285), including the shared 258 value slot
                int li = 0;
                for (int k = 0; k < LengthBase.Length; k++)
                {
                    int max = LengthBase[k] + ((1 << LengthExtra[k]) - 1);
                    if (mLen <= max) { li = k; break; }
                }
                WriteFixedSymbol(w, 257 + li);
                w.Write((uint)(mLen - LengthBase[li]), LengthExtra[li]);

                int di = 0;
                for (int k = 0; k < DistBase.Length; k++)
                {
                    int max = DistBase[k] + ((1 << DistExtra[k]) - 1);
                    if (mDist <= max) { di = k; break; }
                }
                w.Write(ReverseBits((uint)di, 5), 5); // distance codes are 5-bit reversed
                w.Write((uint)(mDist - DistBase[di]), DistExtra[di]);

                for (int k = 0; k < mLen; k++) Insert(position + k);
                position += mLen;
            }
            else
            {
                WriteFixedSymbol(w, data[position]);
                Insert(position);
                position++;
            }
        }
        WriteFixedSymbol(w, 256); // End of block
        return w.Finish();
    }
}

