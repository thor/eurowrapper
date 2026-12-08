namespace EWLayout.Core;

/// <summary>The screen regions: main window, the strip above it, and the two side columns.</summary>
public sealed record ScreenLayout(Rect WorkArea, Rect Main, Rect Strip, Rect Left, Rect Right)
{
    public static ScreenLayout For(Rect workArea, LayoutSettings s)
    {
        var mainW = (int)(workArea.W * s.MainWidthFraction);
        var mainX = workArea.X + (workArea.W - mainW) / 2;
        return new ScreenLayout(
            workArea,
            new Rect(mainX, workArea.Y + s.TopReserve, mainW, workArea.H - s.TopReserve),
            new Rect(mainX, workArea.Y, mainW, s.TopReserve),
            new Rect(workArea.X, workArea.Y, mainX - workArea.X - s.Gap, workArea.H),
            new Rect(mainX + mainW + s.Gap, workArea.Y, workArea.Right - mainX - mainW - s.Gap, workArea.H));
    }
}

/// <param name="Scale">The window's zoom (px per metre): the common scale, or in Fill the zoom that fits the stretched window.</param>
public sealed record PlannedAirport(Frame Frame, string Source, Rect Place, double Scale)
{
    public string Icao => Frame.Icao;
}

/// <param name="Strip">The strip above the main window, where the toolbar docks.</param>
public sealed record LayoutPlan(string SectorPath, double Scale, ScreenLayout Screen, Rect Main, Rect Strip, IReadOnlyList<PlannedAirport> Airports);

public static class Planner
{
    /// <summary>Measures the airports and packs their windows into <paramref name="workArea"/>. Changes nothing.</summary>
    public static LayoutPlan Plan(LayoutSettings s, IReadOnlyList<string> airports, Rect workArea)
    {
        airports = Icao.Normalize(airports);
        var sector = SectorPath(s);
        var screen = ScreenLayout.For(workArea, s);
        var measured = airports.Count > 0 ? SectorFile.Measure(sector, airports, s.MarginMeters) : [];
        // A hidden status line takes the message panel with it, so its rows go to the airport.
        var bottomPx = s.EffectiveAirportStatusLine == StatusLine.Hidden ? 0 : s.MessageAreaHeight;
        var frames = measured.Select(a => Framing.Frame(a, s.CenterCommand, s.ToolbarHeight, bottomPx)).ToList();

        Packing packing;
        var main = screen.Main;
        if (s.Mode == LayoutMode.Fill)
        {
            (packing, var mainX, var mainW) = Packer.Fill(frames, s.Pack, workArea, screen.Main.W);
            main = main with { X = mainX, W = mainW };
        }
        else
        {
            packing = Packer.Compact(frames, s.Pack, screen.Left, screen.Right);
        }

        var planned = measured.Zip(frames, (a, f) =>
        {
            var place = packing.Windows[f.Icao];
            // Fill stretches windows past the common scale's size; zooming in shows more of the airport.
            var scale = s.Mode == LayoutMode.Fill ? Framing.FitScale(f, place.W, place.H, s.Pack.CommandBarHeight) : packing.Scale;
            return new PlannedAirport(f, a.Source, place, scale);
        }).ToList();
        return new LayoutPlan(sector, packing.Scale, screen, main, main with { Y = screen.Strip.Y, H = screen.Strip.H }, planned);
    }

    /// <summary>The sector file the sector profile names in its "Settings sector" line.</summary>
    public static string SectorPath(LayoutSettings s)
    {
        const string prefix = "Settings\tsector\t";
        var line = Latin1.ReadLines(s.SectorProfile).FirstOrDefault(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            ?? throw new LayoutException($"No 'Settings sector' line in {s.SectorProfile}.");
        return Path.Combine(Path.GetDirectoryName(s.SectorProfile)!, line[prefix.Length..].TrimStart('\\'));
    }
}
