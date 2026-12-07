using EWLayout.Core;

namespace EWLayout.Tests;

public sealed class StateTests : IDisposable
{
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Fact]
    public void MissingOrDamagedStateIsEmpty()
    {
        var store = new StateStore(_box.Root);
        Assert.Equal(new EWState(), store.Load());
        File.WriteAllText(store.Path, "{ not json");
        Assert.Equal(new EWState(), store.Load());
    }

    [Fact]
    public void UpdatesKeepOtherKeys()
    {
        var store = new StateStore(_box.Root);
        // As the PowerShell toolbar wrote it.
        File.WriteAllText(store.Path, """{ "StripX": 991, "MainPid": 13396, "MainStartUtcTicks": 639320810475168427, "ToolbarX": 1190, "ToolbarY": 0, "LayoutMode": "Compact" }""");

        store.Update(s => s with { Expanded = true, ToolbarX = null, ToolbarY = null, AirportStatusLine = StatusLine.Hidden });

        var json = File.ReadAllText(store.Path);
        Assert.Contains("\"MainStartUtcTicks\": 639320810475168427", json, StringComparison.Ordinal);
        Assert.DoesNotContain("ToolbarX", json, StringComparison.Ordinal);
        var state = store.Load();
        Assert.Equal((991, true, LayoutMode.Compact), (state.StripX, state.Expanded, state.LayoutMode));
        Assert.Equal(StatusLine.Hidden, state.AirportStatusLine);
        Assert.Contains("\"AirportStatusLine\": \"Hidden\"", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"""C:\ES\EuroScope.exe"" C:\Data\EW\ENGM.prf", "ENGM")]
    [InlineData(@"""C:\ES\EuroScope.exe"" ""C:\Data\EW\engm.prf""", "ENGM")]
    [InlineData(@"""C:\ES\EuroScope.exe"" C:\Data\EW\main.prf", EuroScopeInstance.MainName)]
    [InlineData(@"""C:\ES\EuroScope.exe"" C:\Data\EW\ENGM.prfx", null)]
    [InlineData(@"""C:\ES\EuroScope.exe"" C:\Other\Data\EW\ENGM.prf", null)]
    [InlineData(@"""C:\ES\EuroScope.exe"" C:\Data\ENGM.prf", null)]
    public void RecognisesEWWindowsByCommandLine(string commandLine, string? expected) =>
        Assert.Equal(expected, EuroScopeProcesses.NameIn(@"C:\Data", commandLine));

    [Fact]
    public void AirportListNormalisesAndRoundTrips()
    {
        var list = new AirportList(_box.Root);
        Assert.Null(list.Load());
        list.Save(["engm, ENBR;ENZV", "ENGM"]);
        Assert.Equal(["ENGM", "ENBR", "ENZV"], list.Load());
        Assert.Equal(["ENGM", "ENBR", "ENZV"], File.ReadAllLines(list.Path));
    }

    [Fact]
    public void SettingsFileOverridesDefaults()
    {
        Environment.SetEnvironmentVariable("EW_TEST_ROOT", _box.Root);
        File.WriteAllText(_box.File("settings.json"), """
            {
              // Comments are allowed.
              "Profile": "%EW_TEST_ROOT%\\Ground.prf",
              "Mode": "Compact",
              "AirportStatusLine": "ChatOnly",
              "AirportLists": ["METAR", "DEP"],
              "AirportSettings": { "ENGM": { "GENERAL": { "m_FreqMessageLevel": null, "m_PlaySounds": "0" } } },
            }
            """);
        var s = LayoutSettings.Load(_box.File("settings.json"));
        Assert.Equal((_box.File("Ground.prf"), _box.Root, LayoutMode.Compact), (s.Profile, s.DataFolder, s.Mode));
        Assert.Equal(["METAR", "DEP"], s.AirportLists);
        var general = s.AirportSettings["ENGM"]["GENERAL"];
        Assert.Equal((null, "0"), (general["m_FreqMessageLevel"], general["m_PlaySounds"]));
        Assert.True(new LayoutSettings().AirportSettings["*"]["GENERAL"].Count > 0);
        Assert.Equal(new LayoutSettings().MinWidth, s.MinWidth);
        Assert.Equal(StatusLine.ChatOnly, s.AirportStatusLine);
        Assert.Equal(StatusLine.Shown, new LayoutSettings().AirportStatusLine);
    }

    [Fact]
    public void OtherFilesComeFromTheProfile()
    {
        File.WriteAllText(_box.File("settings.json"), $$"""{ "Profile": {{System.Text.Json.JsonSerializer.Serialize(_box.File("Ground.prf"))}} }""");
        var s = LayoutSettings.Load(_box.File("settings.json"));
        // Ground.prf's first fast key opens \ASR\Old.asr.
        Assert.Equal((_box.File("Ground.prf"), _box.File(@"ASR\Old.asr"), _box.File(@"ASR\Old.asr")), (s.SectorProfile, s.MainASR, s.FallbackGroundASR));
    }

    [Fact]
    public void NoProfileUntilOneIsChosen()
    {
        var file = _box.File("settings.json");
        Assert.Equal(file, Assert.Throws<NoProfileException>(() => LayoutSettings.Load(file)).SettingsFile);

        LayoutSettings.SaveProfile(file, _box.File("Ground.prf"));
        Assert.Equal(_box.File("Ground.prf"), LayoutSettings.Load(file).Profile);
    }

    [Fact]
    public void SavingTheProfileKeepsTheRestOfTheFile()
    {
        var file = _box.File("settings.json");
        File.WriteAllText(file, """
            // My settings { not this brace }
            { "Mode": "Compact" /* and this */ }
            """, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        LayoutSettings.SaveProfile(file, _box.File("Ground.prf"));

        Assert.Contains("// My settings { not this brace }", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Contains("/* and this */", File.ReadAllText(file), StringComparison.Ordinal);
        var s = LayoutSettings.Load(file);
        Assert.Equal((_box.File("Ground.prf"), LayoutMode.Compact), (s.Profile, s.Mode));
    }

    [Fact]
    public void ProfileInAppDataIsSavedPortably()
    {
        var file = _box.File("settings.json");
        LayoutSettings.SaveProfile(file, Path.Combine(LayoutSettings.EuroScopeData, "Mine.prf"));
        Assert.Contains(@"""%APPDATA%\\EuroScope\\Mine.prf""", File.ReadAllText(file), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEWFileIsNoProfile()
    {
        var file = _box.File("settings.json");
        Assert.Throws<LayoutException>(() => LayoutSettings.SaveProfile(file, _box.File("EW ENGM.prf")));
        Assert.Throws<LayoutException>(() => LayoutSettings.SaveProfile(file, _box.File(@"EW\ENGM.prf")));
        Assert.False(File.Exists(file));
        File.WriteAllText(file, """{ "Profile": "EW main.prf" }""");
        Assert.Throws<LayoutException>(() => LayoutSettings.Load(file));
    }

    [Theory]
    [InlineData("""{ "Profil": "x" }""")]
    [InlineData("""{ "MainWidthFraction": 0.95 }""")]
    public void BadSettingsAreReported(string json)
    {
        File.WriteAllText(_box.File("settings.json"), json);
        Assert.Throws<LayoutException>(() => LayoutSettings.Load(_box.File("settings.json")));
    }
}

public sealed class PendingChangesTests
{
    private static readonly string[] Running = ["ENGM", "ENZV", "main"];

    [Fact]
    public void StartsNewAndClosesRemovedAirports()
    {
        var p = PendingChanges.From(["ENGM", "ENBR"], Running, startMain: true);
        Assert.Equal(["ENBR"], p.Starts);
        Assert.Equal(["ENZV"], p.Closes);
        Assert.False(p.StartsMain);
        Assert.Equal("start ENBR; close ENZV", p.Describe());
    }

    [Fact]
    public void MainWindowStartsButIsNeverClosed()
    {
        // The user closes it: it can ask to save a session recording or settings.
        Assert.Null(PendingChanges.From(["ENGM", "ENZV"], Running, startMain: false).Describe());
        Assert.Equal("start main", PendingChanges.From([], [], startMain: true).Describe());
        Assert.Null(PendingChanges.From(["ENGM", "ENZV"], Running, startMain: true).Describe());
    }

    [Fact]
    public void ChipsListWantedThenClosingAirports() =>
        Assert.Equal(
            [("ENGM", AirportState.Running), ("ENBR", AirportState.Starting), ("ENZV", AirportState.Closing)],
            PendingChanges.Airports(["ENGM", "ENBR"], Running));
}
