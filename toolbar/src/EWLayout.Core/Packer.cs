namespace EWLayout.Core;

/// <summary>Window sizing rules shared by both layouts.</summary>
/// <param name="CommandBarHeight">EuroScope's command line strip below the radar view.</param>
public sealed record PackOptions(int CommandBarHeight, int MinWidth, int MinHeight, int Gap);

/// <summary>Packed airport windows at one common scale (px per metre).</summary>
public sealed record Packing(double Scale, IReadOnlyDictionary<string, Rect> Windows);

/// <summary>
/// All airport windows share one scale: the largest at which they can be shelf-packed, tallest
/// first, into the columns left and right of the main window.
/// </summary>
public static class Packer
{
    /// <summary>Compact: windows keep their airport's shape and hug the main window, centred vertically.</summary>
    public static Packing Compact(IReadOnlyList<Frame> frames, PackOptions o, Rect left, Rect right)
    {
        var scale = MaxScale(frames, o, left, right);
        var shelves = PackShelves(frames, scale, o, left, right)!;
        Rect[] regions = [left, right];
        var result = new Dictionary<string, Rect>();
        for (var r = 0; r < 2; r++)
        {
            var total = -o.Gap + shelves[r].Sum(sh => sh.H + o.Gap);
            var yOff = regions[r].Y + Math.Max(0, (regions[r].H - total) / 2);
            foreach (var p in shelves[r].SelectMany(sh => sh.Items))
            {
                var x = r == 0 ? regions[r].Right - p.X - p.W : regions[r].X + p.X;
                result[p.Icao] = new Rect(x, p.Y + yOff, p.W, p.H);
            }
        }
        return new Packing(scale, result);
    }

    /// <summary>
    /// Fill in <paramref name="area"/>: the scale Compact reaches beside a main window of
    /// <paramref name="minMainW"/>, then the widest centred main window at which the windows
    /// still fit at that scale. Each side column is trimmed to the width its windows use (an
    /// empty one disappears), the main window takes the rest, and the windows are stretched to
    /// tile the columns.
    /// </summary>
    public static (Packing Packing, int MainX, int MainW) Fill(IReadOnlyList<Frame> frames, PackOptions o, Rect area, int minMainW)
    {
        var (left, right) = Columns(area, minMainW, o.Gap);
        var scale = MaxScale(frames, o, left, right);
        int lo = minMainW, hi = area.W;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            var (l, r) = Columns(area, mid, o.Gap);
            if (l.W >= 0 && r.W >= 0 && PackShelves(frames, scale, o, l, r) is not null) lo = mid;
            else hi = mid - 1;
        }
        (left, right) = Columns(area, lo, o.Gap);
        var shelves = PackShelves(frames, scale, o, left, right)!;
        var need = shelves.Select(col => col.Count == 0 ? 0 : col.Max(sh => sh.Used)).ToArray();
        var mainX = area.X + (need[0] > 0 ? need[0] + o.Gap : 0);
        var mainRight = area.Right - (need[1] > 0 ? need[1] + o.Gap : 0);
        Rect[] regions = [new(area.X, area.Y, need[0], area.H), new(area.Right - need[1], area.Y, need[1], area.H)];
        return (new Packing(scale, Stretch(shelves, regions, o.Gap)), mainX, mainRight - mainX);
    }

    private sealed class Item(string icao, int w, int h)
    {
        public string Icao { get; } = icao;
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; } = w;
        public int H { get; } = h;
    }

    private sealed class Shelf(int y, int h, int used)
    {
        public int Y { get; } = y;
        public int H { get; } = h;
        public int Used { get; set; } = used;
        public List<Item> Items { get; } = [];
    }

    // Item X and Y are relative to the column. Null if the windows don't fit.
    private static List<Shelf>[]? PackShelves(IReadOnlyList<Frame> frames, double s, PackOptions o, Rect left, Rect right)
    {
        var items = frames.Select(f =>
        {
            var (w, h) = Framing.ClientSize(f, s, o.CommandBarHeight, o.MinWidth, o.MinHeight);
            return new Item(f.Icao, w, h);
        }).ToList();
        items.Sort((p, q) => q.H.CompareTo(p.H));

        Rect[] regions = [left, right];
        List<Shelf>[] shelves = [[], []];
        var used = new long[2];
        foreach (var it in items)
        {
            // Each window goes to the less-filled column where it fits.
            Shelf? target = null;
            var best = -1;
            foreach (var r in used[0] <= used[1] ? (int[])[0, 1] : [1, 0])
            {
                target = shelves[r].FirstOrDefault(sh => it.H <= sh.H && sh.Used + o.Gap + it.W <= regions[r].W);
                if (target is null)
                {
                    var y = shelves[r].Sum(sh => sh.H + o.Gap);
                    if (it.W <= regions[r].W && y + it.H <= regions[r].H)
                    {
                        target = new Shelf(y, it.H, -o.Gap);
                        shelves[r].Add(target);
                    }
                }
                if (target is not null)
                {
                    best = r;
                    break;
                }
            }
            if (target is null) return null;
            it.X = target.Used + o.Gap;
            it.Y = target.Y;
            target.Used = it.X + it.W;
            target.Items.Add(it);
            used[best] += (long)it.W * it.H;
        }
        return shelves;
    }

    // Shelves stretched to the column's full height and windows to its full width, in
    // proportion to their packed sizes, so the columns are tiled without gaps.
    private static Dictionary<string, Rect> Stretch(List<Shelf>[] shelves, Rect[] regions, int gap)
    {
        var result = new Dictionary<string, Rect>();
        for (var r = 0; r < 2; r++)
        {
            var col = shelves[r];
            if (col.Count == 0) continue;
            var heights = Spread(col.Select(sh => sh.H).ToList(), regions[r].H - gap * (col.Count - 1));
            var y = regions[r].Y;
            for (var i = 0; i < col.Count; i++)
            {
                var items = col[i].Items;
                var widths = Spread(items.Select(p => p.W).ToList(), regions[r].W - gap * (items.Count - 1));
                var x = 0;
                for (var k = 0; k < items.Count; k++)
                {
                    var left = r == 0 ? regions[r].Right - x - widths[k] : regions[r].X + x;
                    result[items[k].Icao] = new Rect(left, y, widths[k], heights[i]);
                    x += widths[k] + gap;
                }
                y += heights[i] + gap;
            }
        }
        return result;
    }

    // Splits total into parts proportional to sizes: integers that add up to total.
    private static int[] Spread(List<int> sizes, int total)
    {
        long sum = sizes.Sum(v => (long)v);
        var parts = new int[sizes.Count];
        var acc = 0;
        for (var i = 0; i < sizes.Count; i++)
        {
            parts[i] = i == sizes.Count - 1 ? total - acc : (int)(total * (long)sizes[i] / Math.Max(1, sum));
            acc += parts[i];
        }
        return parts;
    }

    private static double MaxScale(IReadOnlyList<Frame> frames, PackOptions o, Rect left, Rect right)
    {
        double lo = 1e-4, hi = 5;
        if (PackShelves(frames, lo, o, left, right) is null)
            throw new LayoutException("The airport windows don't fit beside the main window even at minimum size; reduce MainWidthFraction, MinWidth or MinHeight.");
        for (var i = 0; i < 50; i++)
        {
            var mid = Math.Sqrt(lo * hi);
            if (PackShelves(frames, mid, o, left, right) is not null) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    // Side columns beside a centred main window of width mainW.
    private static (Rect Left, Rect Right) Columns(Rect area, int mainW, int gap)
    {
        var mainX = area.X + (area.W - mainW) / 2;
        return (new Rect(area.X, area.Y, mainX - area.X - gap, area.H),
                new Rect(mainX + mainW + gap, area.Y, area.Right - mainX - mainW - gap, area.H));
    }
}

/// <summary>A problem the user can fix: a missing airport, a layout that doesn't fit, a bad setting.</summary>
public sealed class LayoutException(string message) : Exception(message);
