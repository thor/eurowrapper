using System.Globalization;
using System.Text.RegularExpressions;

namespace EWLayout.Core;

/// <summary>Reads airports from a EuroScope sector file (.sct).</summary>
public static partial class SectorFile
{
    /// <summary>The identifiers of the sector file's [AIRPORT] section, sorted.</summary>
    public static IReadOnlyList<string> Airports(string sctPath)
    {
        var result = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var section = "";
        foreach (var line in Latin1.ReadLines(sctPath))
        {
            if (line.StartsWith('[')) { section = line.Trim(); continue; }
            if (section != "[AIRPORT]" || line.Length == 0 || line[0] == ';') continue;
            var t = Tokens(line);
            if (t.Length > 0 && Coord().IsMatch(line)) result.Add(t[0].ToUpperInvariant());
        }
        return [.. result];
    }

    /// <summary>
    /// Measures each airport around its reference point from its hard-surface [REGIONS] polygons,
    /// falling back to all its regions, then to its runway ends.
    /// </summary>
    public static IReadOnlyList<Airport> Measure(string sctPath, IReadOnlyList<string> icaos, double margin)
    {
        var want = new HashSet<string>(icaos, StringComparer.OrdinalIgnoreCase);
        var refs = new Dictionary<string, (double Lat, double Lon)>(StringComparer.OrdinalIgnoreCase);
        var hard = icaos.ToDictionary(i => i, _ => new List<(double Lat, double Lon)>(), StringComparer.OrdinalIgnoreCase);
        var all = icaos.ToDictionary(i => i, _ => new List<(double Lat, double Lon)>(), StringComparer.OrdinalIgnoreCase);
        var rwy = icaos.ToDictionary(i => i, _ => new List<(double Lat, double Lon)>(), StringComparer.OrdinalIgnoreCase);

        string section = "", color = "";
        string? region = null;
        foreach (var line in Latin1.ReadLines(sctPath))
        {
            if (line.StartsWith('[')) { section = line.Trim(); continue; }
            if (line.Length == 0 || line[0] == ';') continue;
            switch (section)
            {
                case "[AIRPORT]":
                {
                    var t = Tokens(line);
                    var m = Coord().Match(line);
                    if (t.Length > 0 && want.Contains(t[0]) && m.Success) refs[t[0]] = Point(m);
                    break;
                }
                case "[REGIONS]":
                {
                    if (line.StartsWith("REGIONNAME", StringComparison.Ordinal))
                    {
                        var t = Tokens(line);
                        region = t.Length > 1 && want.Contains(t[1]) ? t[1] : null;
                        break;
                    }
                    if (region is null) break;
                    var m = Coord().Match(line);
                    if (!m.Success) break;
                    // A polygon's first line names its colour; the colour carries over to following lines.
                    var first = line.TrimStart().Split((char[]?)null, 2)[0];
                    if (first.Length > 0 && first[0] != 'N' && first[0] != 'S') color = first;
                    var p = Point(m);
                    all[region].Add(p);
                    if (color.Contains("HardSurface", StringComparison.OrdinalIgnoreCase)) hard[region].Add(p);
                    break;
                }
                case "[RUNWAY]":
                {
                    var t = Tokens(line);
                    if (t.Length < 9 || !want.Contains(t[^1])) break;
                    foreach (Match m in Coord().Matches(line)) rwy[t[^1]].Add(Point(m));
                    break;
                }
            }
        }

        return [.. icaos.Select(icao =>
        {
            var (pts, source) = hard[icao].Count > 0 ? (hard[icao], "hard surfaces")
                : all[icao].Count > 0 ? (all[icao], "regions")
                : rwy[icao].Count > 0 ? (rwy[icao], "runways")
                : (rwy[icao], "airport position only");
            if (!refs.TryGetValue(icao, out var r))
            {
                if (pts.Count == 0) throw new LayoutException($"Airport {icao} not found in the sector file.");
                r = pts[0];
            }
            double n = 0, s = 0, e = 0, w = 0;
            if (pts.Count == 0) n = s = e = w = 1000;
            var kx = Earth.MetresPerDegLon(r.Lat);
            foreach (var p in pts)
            {
                double dy = (p.Lat - r.Lat) * Earth.MetresPerDegLat, dx = (p.Lon - r.Lon) * kx;
                n = Math.Max(n, dy); s = Math.Max(s, -dy); e = Math.Max(e, dx); w = Math.Max(w, -dx);
            }
            return new Airport(icao.ToUpperInvariant(), source, r.Lat, r.Lon, n + margin, s + margin, e + margin, w + margin);
        })];
    }

    private static string[] Tokens(string line) => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static (double Lat, double Lon) Point(Match m) => (Dms(m, 1), Dms(m, 6));

    private static double Dms(Match m, int i)
    {
        var v = int.Parse(m.Groups[i + 1].Value, CultureInfo.InvariantCulture)
              + int.Parse(m.Groups[i + 2].Value, CultureInfo.InvariantCulture) / 60.0
              + double.Parse(m.Groups[i + 3].Value + "." + m.Groups[i + 4].Value, CultureInfo.InvariantCulture) / 3600.0;
        return m.Groups[i].Value is "S" or "W" ? -v : v;
    }

    [GeneratedRegex(@"([NS])(\d+)\.(\d+)\.(\d+)\.(\d+)\s+([EW])(\d+)\.(\d+)\.(\d+)\.(\d+)")]
    private static partial Regex Coord();
}
