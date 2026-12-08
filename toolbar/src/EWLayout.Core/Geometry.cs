namespace EWLayout.Core;

/// <summary>A screen rectangle in physical pixels.</summary>
public readonly record struct Rect(int X, int Y, int W, int H)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public bool Intersects(Rect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>An airport: reference point and extents (metres, margin included) towards each side.</summary>
public sealed record Airport(string Icao, string Source, double Lat, double Lon, double North, double South, double East, double West);

/// <summary>
/// What a window must show: centre point, size in metres, and pixels kept clear above (under
/// EuroScope's toolbar) and below the frame.
/// </summary>
public sealed record Frame(string Icao, double Lat, double Lon, double WidthM, double HeightM, int TopPx, int BottomPx);

/// <summary>EuroScope's WINDOWAREA: the corners of the area a radar view shows.</summary>
public readonly record struct GeoArea(double MinLat, double MinLon, double MaxLat, double MaxLon);

// The same spherical approximation the plug-in uses (toolbar/plugin/src/Geo.cpp), so a scale computed
// here means the same pixels per metre there.
public static class Earth
{
    public const double MetresPerDegLat = 110574.0;
    public static double MetresPerDegLon(double lat) => 111320.0 * Math.Cos(lat * Math.PI / 180);
}

public static class Framing
{
    public static Frame Frame(Airport a, bool onReference, int topPx, int bottomPx)
    {
        if (onReference)
        {
            // Symmetric around the reference point, with equal reserved rows above and below,
            // so the point is in the middle of the radar view where .center puts it.
            var reserved = Math.Max(topPx, bottomPx);
            return new Frame(a.Icao, a.Lat, a.Lon, 2 * Math.Max(a.East, a.West), 2 * Math.Max(a.North, a.South), reserved, reserved);
        }
        return new Frame(a.Icao,
            a.Lat + (a.North - a.South) / 2 / Earth.MetresPerDegLat,
            a.Lon + (a.East - a.West) / 2 / Earth.MetresPerDegLon(a.Lat),
            a.East + a.West, a.North + a.South, topPx, bottomPx);
    }

    /// <summary>Client size (visible content) of a window at scale <paramref name="s"/> (px per metre).</summary>
    public static (int W, int H) ClientSize(Frame f, double s, int bar, int minW, int minH) =>
        (Math.Max(minW, (int)Math.Ceiling(f.WidthM * s)),
         Math.Max(minH, (int)Math.Ceiling(f.HeightM * s) + f.TopPx + f.BottomPx + bar));

    /// <summary>The largest scale at which the frame fits a client of <paramref name="w"/> x <paramref name="h"/> px.</summary>
    public static double FitScale(Frame f, int w, int h, int bar) =>
        Math.Min(w / f.WidthM, (h - f.TopPx - f.BottomPx - bar) / f.HeightM);

    /// <summary>
    /// The area covering a radar view of <paramref name="radarW"/> x <paramref name="radarH"/> px at
    /// scale <paramref name="s"/>, with the frame centred between the reserved rows. Extra height
    /// from the minimum window size is shared equally above and below. The area has the view's
    /// exact aspect, so EuroScope maps it one-to-one instead of growing it.
    /// </summary>
    public static GeoArea Area(Frame f, double s, int radarW, int radarH)
    {
        var halfLon = radarW / 2.0 / s / Earth.MetresPerDegLon(f.Lat);
        var extraPx = Math.Max(0, (radarH - f.HeightM * s - f.TopPx - f.BottomPx) / 2.0);
        var bottom = f.Lat - (f.HeightM / 2 + (f.BottomPx + extraPx) / s) / Earth.MetresPerDegLat;
        var top = bottom + radarH / s / Earth.MetresPerDegLat;
        return new GeoArea(bottom, f.Lon - halfLon, top, f.Lon + halfLon);
    }
}
