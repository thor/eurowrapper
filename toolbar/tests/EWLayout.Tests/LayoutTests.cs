using EWLayout.Core;

namespace EWLayout.Tests;

public sealed class SectorFileTests : IDisposable
{
    private readonly Sandbox _box = new();
    private string Sct => _box.File("EW test.sct");

    public void Dispose() => _box.Dispose();

    [Fact]
    public void ListsTheAirportSection() => Assert.Equal(["TEST", "THREE", "TWO"], SectorFile.Airports(Sct));

    [Fact]
    public void MeasuresHardSurfacesBeforeOtherRegions()
    {
        var a = Assert.Single(SectorFile.Measure(Sct, ["TEST"], 100));
        Assert.Equal("hard surfaces", a.Source);
        Assert.Equal((60.0, 11.0), (a.Lat, a.Lon));
        var halfMinute = 30 / 3600.0;
        Assert.Equal(halfMinute * Earth.MetresPerDegLat + 100, a.North, 6);
        Assert.Equal(halfMinute * Earth.MetresPerDegLat + 100, a.South, 6);
        Assert.Equal(halfMinute * Earth.MetresPerDegLon(60) + 100, a.East, 6);
        Assert.Equal(halfMinute * Earth.MetresPerDegLon(60) + 100, a.West, 6);
    }

    [Fact]
    public void FallsBackToRunwaysThenToThePosition()
    {
        var measured = SectorFile.Measure(Sct, ["TWO", "THREE"], 0);
        Assert.Equal("runways", measured[0].Source);
        Assert.Equal(60 / 3600.0 * Earth.MetresPerDegLat, measured[0].North, 6);
        Assert.Equal(("airport position only", 1000.0), (measured[1].Source, measured[1].East));
    }

    [Fact]
    public void UnknownAirportIsReported() =>
        Assert.Contains("NONE", Assert.Throws<LayoutException>(() => SectorFile.Measure(Sct, ["NONE"], 0)).Message);
}

public sealed class PackerTests
{
    private static readonly PackOptions Options = new(CommandBarHeight: 21, MinWidth: 300, MinHeight: 200, Gap: 0);

    public static TheoryData<int> AirportCounts => [1, 2, 4, 6, 9];

    private static List<Frame> Frames(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new Frame($"A{i}", 60, 10, 1500 + 400 * i, 1000 + 300 * (i % 3), 24, 95))];

    [Theory]
    [MemberData(nameof(AirportCounts))]
    public void FillTilesTheWorkAreaAtCompactsScale(int count)
    {
        var frames = Frames(count);
        var screen = ScreenLayout.For(Sandbox.WorkArea, new LayoutSettings());
        var compact = Packer.Compact(frames, Options, screen.Left, screen.Right);
        var (fill, mainX, mainW) = Packer.Fill(frames, Options, Sandbox.WorkArea, screen.Main.W);

        Assert.Equal(compact.Scale, fill.Scale, 9);
        Assert.True(mainW >= screen.Main.W);
        Rect[] rects = [.. fill.Windows.Values, new Rect(mainX, 0, mainW, Sandbox.WorkArea.H)];
        Assert.Equal((long)Sandbox.WorkArea.W * Sandbox.WorkArea.H, rects.Sum(r => (long)r.W * r.H));
        for (var i = 0; i < rects.Length; i++)
            for (var j = i + 1; j < rects.Length; j++)
                Assert.False(rects[i].Intersects(rects[j]), $"{rects[i]} overlaps {rects[j]}");
    }

    [Theory]
    [MemberData(nameof(AirportCounts))]
    public void CompactWindowsStayBesideTheMainWindow(int count)
    {
        var screen = ScreenLayout.For(Sandbox.WorkArea, new LayoutSettings());
        var compact = Packer.Compact(Frames(count), Options, screen.Left, screen.Right);
        Assert.All(compact.Windows.Values, w => Assert.False(w.Intersects(screen.Main)));
        Assert.All(compact.Windows.Values, w => Assert.True(w.X >= 0 && w.Right <= Sandbox.WorkArea.W && w.Y >= 0 && w.Bottom <= Sandbox.WorkArea.H));
    }

    [Fact]
    public void TooManyWindowsAreReported() =>
        Assert.Throws<LayoutException>(() => Packer.Compact(Frames(200), Options, new Rect(0, 0, 300, 400), new Rect(400, 0, 300, 400)));

    [Fact]
    public void AreaHasTheViewsAspectAndCentresTheFrame()
    {
        var f = new Frame("A", 60, 10, 2000, 1000, 40, 40);
        var area = Framing.Area(f, 0.5, 1200, 700);
        var widthM = (area.MaxLon - area.MinLon) * Earth.MetresPerDegLon(60);
        var heightM = (area.MaxLat - area.MinLat) * Earth.MetresPerDegLat;
        Assert.Equal(1200.0 / 700, widthM / heightM, 9);
        Assert.Equal(60, (area.MinLat + area.MaxLat) / 2, 9);
        Assert.Equal(10, (area.MinLon + area.MaxLon) / 2, 9);
    }
}

public sealed class PlannerTests : IDisposable
{
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Fact]
    public void FillAndCompactShareTheScale()
    {
        var fill = Planner.Plan(_box.Settings, ["test", "TWO, THREE"], Sandbox.WorkArea);
        var compact = Planner.Plan(_box.Settings with { Mode = LayoutMode.Compact }, ["TEST", "TWO", "THREE"], Sandbox.WorkArea);

        Assert.Equal(["TEST", "TWO", "THREE"], fill.Airports.Select(a => a.Icao));
        Assert.Equal(compact.Scale, fill.Scale, 9);
        Assert.True(fill.Main.W >= compact.Main.W);
        Assert.Equal((fill.Main.X, fill.Main.W), (fill.Strip.X, fill.Strip.W));
        Assert.All(compact.Airports, a => Assert.Equal(compact.Scale, a.Scale));
    }

    [Fact]
    public void HiddenStatusLineGivesTheMessagePanelRowsToTheAirport()
    {
        string[] icaos = ["TEST", "TWO", "THREE"];
        var shown = Planner.Plan(_box.Settings, icaos, Sandbox.WorkArea);
        var hidden = Planner.Plan(_box.Settings with { AirportStatusLine = StatusLine.Hidden }, icaos, Sandbox.WorkArea);
        Assert.All(shown.Airports, a => Assert.Equal(_box.Settings.MessageAreaHeight, a.Frame.BottomPx));
        Assert.All(hidden.Airports, a => Assert.Equal(0, a.Frame.BottomPx));
        var gain = hidden.Airports.Zip(shown.Airports, (h, s) => h.Scale - s.Scale).ToList();
        // Width-bound windows keep their zoom; height-bound ones zoom in.
        Assert.All(gain, g => Assert.True(g >= -1e-12));
        Assert.Contains(gain, g => g > 0);
    }

    [Fact]
    public void FillZoomsEachAirportToFitItsWindow()
    {
        var plan = Planner.Plan(_box.Settings, ["TEST", "TWO", "THREE"], Sandbox.WorkArea);
        var bar = _box.Settings.Pack.CommandBarHeight;
        Assert.All(plan.Airports, a =>
        {
            Assert.True(a.Scale >= plan.Scale - 1e-12, $"{a.Icao} zoomed out: {a.Scale} < {plan.Scale}");
            var (f, p) = (a.Frame, a.Place);
            Assert.True(f.WidthM * a.Scale <= p.W + 1e-6 && f.HeightM * a.Scale + f.TopPx + f.BottomPx + bar <= p.H + 1e-6, $"{a.Icao} overflows {p}");
            // Fits snugly: one side is filled.
            Assert.True(f.WidthM * a.Scale >= p.W - 1e-6 || f.HeightM * a.Scale + f.TopPx + f.BottomPx + bar >= p.H - 1e-6);
        });
    }

    [Fact]
    public void WithoutAirportsTheMainWindowTakesTheScreen()
    {
        var plan = Planner.Plan(_box.Settings, [], Sandbox.WorkArea);
        Assert.Empty(plan.Airports);
        Assert.Equal(Sandbox.WorkArea, plan.Main);
    }
}
