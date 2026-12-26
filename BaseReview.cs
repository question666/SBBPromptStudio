namespace SBBPromptStudioApp;

internal static class BaseReview
{
    internal static List<string> Inspect(CompactData data)
    {
        var notes = new List<string>();
        var slabs = new Dictionary<(double,double), List<double>>();
        var stairs = new HashSet<(double x,double y,double z)>();
        var boxes = new List<double[]>();
        foreach (var row in data.Buildings)
        {
            string id = data.Types[(int)row[0]-1];
            if (id.Equals("PalBoxV2", StringComparison.OrdinalIgnoreCase)) boxes.Add(row);
            if (!Catalog.Data.Items.TryGetValue(id, out var item)) continue;
            if (item.Role == "stairs") stairs.Add((row[1],row[2],row[3]));
            if (item.Role is not ("foundation" or "roof" or "triangle_foundation" or "triangle_roof")) continue;
            var key = (row[1], row[2]);
            if (!slabs.TryGetValue(key, out var heights)) slabs[key] = heights = new();
            heights.Add(row[3]);
        }
        int restricted = data.Buildings.Count(r => BaseRequirements.HubOnly.Contains(data.Types[(int)r[0]-1]));
        if (restricted > 0)
            notes.Add(boxes.Count == 0
                ? $"有 {restricted} 件设施需要据点，请放在已有据点范围内或添加终端。"
                : $"有 {restricted} 件设施需要据点。新建据点时需使用终端分波补丁，并完成终端建造。");
        int low = 0, stacked = 0;
        foreach (var heights in slabs.Values)
        {
            heights.Sort();
            if (heights.Count > 2) stacked++;
            if (heights.Zip(heights.Skip(1), (a,b) => b-a).Any(gap => gap > 0 && gap < 975)) low++;
        }
        if (low > 0) notes.Add($"{low} 格上下板间距不足三墙高，大型帕鲁通道可考虑挑高。");
        if (stacked > 0 && stairs.Count == 0) notes.Add("检测到多层楼板，未找到普通楼梯，请检查上下层通路。");
        if (stairs.Any(s => !stairs.Contains((s.x+400,s.y,s.z)) && !stairs.Contains((s.x-400,s.y,s.z))
            && !stairs.Contains((s.x,s.y+400,s.z)) && !stairs.Contains((s.x,s.y-400,s.z))))
            notes.Add("部分楼梯同高处没有相邻梯段，可考虑加宽或留出转身平台。");
        if (boxes.Any(b => stairs.Any(s => Math.Abs(s.x-b[1]) <= 400 && Math.Abs(s.y-b[2]) <= 400 && Math.Abs(s.z-b[3]) < 325)))
            notes.Add("终端靠近楼梯，请检查召出帕鲁时的落脚空间。");
        return notes;
    }
}
