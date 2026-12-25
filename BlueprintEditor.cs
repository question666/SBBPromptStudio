namespace SBBPromptStudioApp;

public sealed class ExtraItemSpec
{
    public string Bid { get; set; } = "";
    public double Lx { get; set; }
    public double Ly { get; set; }
    public double Lz { get; set; }
    public double YawDeg { get; set; }
}

public static class BlueprintEditor
{
    private static double Round6(double v)
    {
        double r = Math.Round(v, 6, MidpointRounding.AwayFromZero);
        return Math.Abs(r) < 1e-9 ? 0.0 : r;
    }

    public static double[] YawQuat(double yawDeg)
    {
        double half = yawDeg * Math.PI / 360.0;
        return new[] { 0.0, 0.0, Round6(Math.Sin(half)), Round6(Math.Cos(half)) };
    }

    public static double[] MulQuat(double[] a, double[] b)
    {
        var q = new[]
        {
            a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
            a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
            a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
            a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]
        };
        double n = Math.Sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3]);
        if (n > 1e-9)
            for (int i = 0; i < 4; i++) q[i] = q[i] / n;
        return q;
    }

    public static int EnsureType(CompactData c, string bid)
    {
        for (int i = 0; i < c.Types.Count; i++)
            if (string.Equals(c.Types[i], bid, StringComparison.OrdinalIgnoreCase))
                return i + 1;
        c.Types.Add(bid);
        return c.Types.Count;
    }

    public static int AddItem(CompactData c, string bid, double lx, double ly, double lz, double yawDeg = 0)
    {
        string canon = Catalog.CanonicalKey(bid) ?? bid;
        int ti = EnsureType(c, canon);
        double[] q = YawQuat(yawDeg);
        // Re-normalize after rounding to keep quaternion unit length well inside [0.99, 1.01]
        double n = Math.Sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3]);
        for (int i = 0; i < 4; i++) q[i] = Round6(q[i] / n);
        c.Buildings.Add(new[] { (double)ti, Round6(lx), Round6(ly), Round6(lz), q[0], q[1], q[2], q[3] });
        return c.Buildings.Count;
    }

    public static (double hx, double hy, double h) Footprint(string bid)
    {
        CatalogItem? it = Catalog.Data.Items.TryGetValue(bid, out var item) ? item : null;
        if (it?.Pv != null && it.Pv.Length >= 3) return (it.Pv[0], it.Pv[1], it.Pv[2]);
        string role = it?.Role ?? "prop";
        return role switch
        {
            "foundation" or "triangle_foundation" => (196, 196, 30),
            "wall" or "window_wall" or "door_wall" or "wall_gate" => (10, 198, 325),
            "fence" or "diagonal_fence" => (8, 198, 115),
            "roof" or "triangle_roof" or "sloped_roof" => (196, 196, 20),
            "pyramid_roof" => (196, 196, 150),
            "stairs" or "corner_stair" => (100, 150, 325),
            "pillar" => (15, 15, 325),
            _ => (60, 60, 120),
        };
    }

    /// <summary>
    /// Find a non-overlapping spot at the given floor height. Searches room centers near the
    /// building core first, then outward rings, preferring spots close to the current compact's
    /// bounding-box center.
    /// </summary>
    public static (double lx, double ly) FindFreeSpot(CompactData c, string bid, double zLayer)
    {
        var (hx, hy, h) = Footprint(bid);
        if (hx > 150 || hy > 150)
        {
            // Large pieces (e.g. ranch / assembly line) prefer outside the building footprint
        }

        double minX = 0, maxX = 0, minY = 0, maxY = 0;
        foreach (var r in c.Buildings)
        {
            minX = Math.Min(minX, r[1]); maxX = Math.Max(maxX, r[1]);
            minY = Math.Min(minY, r[2]); maxY = Math.Max(maxY, r[2]);
        }
        double midX = (minX + maxX) / 2.0, midY = (minY + maxY) / 2.0;

        var candidates = new List<(double x, double y, double dist)>();
        // Candidate grid cells around and inside current bounds
        int i0 = (int)Math.Floor((minX - 1600) / 400.0), i1 = (int)Math.Ceiling((maxX + 1600) / 400.0);
        int j0 = (int)Math.Floor((minY - 1600) / 400.0), j1 = (int)Math.Ceiling((maxY + 1600) / 400.0);
        double[] offsets = { 0, -100, 100, -140, 140 };
        foreach (int i in Enumerable.Range(i0, i1 - i0 + 1))
            foreach (int j in Enumerable.Range(j0, j1 - j0 + 1))
                foreach (double dx in offsets)
                    foreach (double dy in offsets)
                    {
                        double x = i * 400.0 + dx, y = j * 400.0 + dy;
                        double dist = Math.Abs(x - midX) + Math.Abs(y - midY);
                        candidates.Add((x, y, dist));
                    }
        var ordered = candidates.OrderBy(k => k.dist).ToList();

        foreach (var (x, y, _) in ordered)
        {
            bool clash = false;
            foreach (var r in c.Buildings)
            {
                string obid = c.Types[(int)r[0] - 1];
                var (ohx, ohy, oh) = Footprint(obid);
                double oz0 = r[3], oz1 = r[3] + oh;
                double nz0 = zLayer, nz1 = zLayer + h;
                // Foundations are thin floors: allow furniture placed at z=0 on foundation top
                string orole = Catalog.Data.Items.TryGetValue(obid, out var oit) ? oit.Role : "wall";
                if (orole == "foundation" || orole == "triangle_foundation" || orole == "roof" || orole == "triangle_roof")
                {
                    // Skip floor slabs whose top is at or just below zLayer, and roofs well above
                    double slabTop = oz0 + 30;
                    if (slabTop <= zLayer + 35) continue;
                }
                if (oz1 <= nz0 + 5 || oz0 >= nz1 - 5) continue;

                // Quarter-turn yaw on existing items (90 / 270) swaps hx and hy approximately
                double qz = Math.Abs(r[6]);
                double ehx = qz > 0.7 && qz < 0.9 ? ohy : ohx;
                double ehy = qz > 0.7 && qz < 0.9 ? ohx : ohy;

                if (Math.Abs(x - r[1]) < (hx + ehx + 8) && Math.Abs(y - r[2]) < (hy + ehy + 8))
                {
                    clash = true;
                    break;
                }
            }
            if (!clash) return (x, y);
        }
        // Fallback: far corner outside bounds
        return (maxX + 600, maxY + 600);
    }

    public static void RemoveItem(CompactData c, int index1)
    {
        if (index1 < 1 || index1 > c.Buildings.Count) return;
        c.Buildings.RemoveAt(index1 - 1);

        var newConns = new List<object[]>();
        foreach (var e in c.Connections)
        {
            int si = Convert.ToInt32(e[0]), ti = Convert.ToInt32(e[1]);
            if (si == index1 || ti == index1) continue;
            if (si > index1) si--;
            if (ti > index1) ti--;
            var copy = (object[])e.Clone();
            copy[0] = si; copy[1] = ti;
            newConns.Add(copy);
        }
        c.Connections = newConns;

        if (c.ExternalSupports.Count > 0)
        {
            var newExt = new List<object[]>();
            foreach (var e in c.ExternalSupports)
            {
                int si = Convert.ToInt32(e[0]);
                if (si == index1) continue;
                if (si > index1) si--;
                var copy = (object[])e.Clone();
                copy[0] = si;
                newExt.Add(copy);
            }
            c.ExternalSupports = newExt;
        }

        var newPaints = new List<int[]>();
        foreach (var pe in c.Paints)
        {
            int bi = pe[0];
            if (bi == index1) continue;
            if (bi > index1) bi--;
            newPaints.Add(new[] { bi, pe[1] });
        }
        c.Paints = newPaints;

        if (c.Anchor == index1 || c.Buildings.Count == 0)
        {
            c.Anchor = 1;
            // Prefer first foundation as anchor if available
            for (int i = 0; i < c.Buildings.Count; i++)
            {
                string bid = c.Types[(int)c.Buildings[i][0] - 1];
                if (Catalog.Data.Items.TryGetValue(bid, out var it) && it.Role == "foundation")
                {
                    c.Anchor = i + 1;
                    break;
                }
            }
        }
        else if (c.Anchor > index1)
        {
            c.Anchor--;
        }
    }

    public static void RotateItem(CompactData c, int index1, double deltaYawDeg)
    {
        if (index1 < 1 || index1 > c.Buildings.Count) return;
        var r = c.Buildings[index1 - 1];
        double[] qOld = { r[4], r[5], r[6], r[7] };
        double[] qNew = MulQuat(YawQuat(deltaYawDeg), qOld);
        for (int i = 0; i < 4; i++) r[4 + i] = Round6(qNew[i]);
    }

    /// <summary>Re-base the whole compact so that index1 sits at local (0,0,0) and becomes anchor.</summary>
    public static void SetAnchorAndRebase(CompactData c, int index1)
    {
        if (index1 < 1 || index1 > c.Buildings.Count) return;
        var target = c.Buildings[index1 - 1];
        double ox = target[1], oy = target[2], oz = target[3];
        foreach (var r in c.Buildings)
        {
            r[1] = Round6(r[1] - ox);
            r[2] = Round6(r[2] - oy);
            r[3] = Round6(r[3] - oz);
        }
        foreach (var e in c.ExternalSupports)
        {
            e[5] = Round6(Convert.ToDouble(e[5]) - ox);
            e[6] = Round6(Convert.ToDouble(e[6]) - oy);
            e[7] = Round6(Convert.ToDouble(e[7]) - oz);
        }
        c.W = null; // anchor world transform belongs to the old local origin; SBB treats missing w as optional
        c.Anchor = index1;
    }

    /// <summary>Create a fresh compact containing only the given build IDs.</summary>
    public static CompactData BuildFromIds(IReadOnlyList<string> bids, double spacingGap = 120)
    {
        var c = new CompactData { V = 9 };
        if (bids.Count == 0) return c;
        if (bids.Count == 1)
        {
            AddItem(c, bids[0], 0, 0, 0, 0);
            c.Anchor = 1;
            return c;
        }

        // Shelf-pack pieces along X rows so nothing overlaps
        double cursorX = 0, rowY = 0, rowDepth = 0;
        var placed = new List<(double x, double y)>();
        foreach (var rawBid in bids)
        {
            string bid = Catalog.CanonicalKey(rawBid) ?? rawBid;
            var (hx, hy, _) = Footprint(bid);
            if (cursorX > 0 && cursorX + 2 * hx > 2400)
            {
                cursorX = 0;
                rowY += rowDepth + spacingGap;
                rowDepth = 0;
            }
            double px = cursorX + hx;
            double py = rowY + hy;
            placed.Add((px, py));
            cursorX += 2 * hx + spacingGap;
            rowDepth = Math.Max(rowDepth, 2 * hy);
        }
        // Offset so the first placed piece is at origin and is anchor #1
        double ox = placed[0].x, oy = placed[0].y;
        for (int i = 0; i < bids.Count; i++)
            AddItem(c, bids[i], placed[i].x - ox, placed[i].y - oy, 0, 0);
        c.Anchor = 1;
        return c;
    }

    public static string ShortLabel(CompactData c, int index1)
    {
        var r = c.Buildings[index1 - 1];
        string bid = c.Types[(int)r[0] - 1];
        string zh = Catalog.Data.Items.TryGetValue(bid, out var it) ? it.Zh : bid;
        string mark = index1 == c.Anchor ? " ★锚点" : "";
        return $"{index1}. {zh}{mark}  ({r[1]:F0}, {r[2]:F0}, {r[3]:F0})";
    }
}
