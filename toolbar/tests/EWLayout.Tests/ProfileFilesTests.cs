using EWLayout.Core;

namespace EWLayout.Tests;

public sealed class ProfileFilesTests : IDisposable
{
    private readonly Sandbox _box = new();
    private readonly Lines _progress = new();

    public void Dispose() => _box.Dispose();

    private string[] WriteTest(LayoutSettings s)
    {
        var plan = Planner.Plan(s, ["TEST"], Sandbox.WorkArea);
        var prf = ProfileFiles.WriteAirportFiles(s, plan, _progress)["TEST"];
        Assert.Equal(_box.File(@"EW\TEST.prf"), prf);
        return Latin1.ReadAllLines(prf);
    }

    private static string Setting(string[] prf, string key) =>
        Assert.Single(prf, l => l.StartsWith($"Settings\t{key}\t", StringComparison.Ordinal)).Split('\t')[2];

    [Fact]
    public void ProfileOpensItsOwnAsr()
    {
        var prf = WriteTest(_box.Settings);
        var asr = _box.File(@"ASR\EW\EW TEST GROUND.asr");
        Assert.Equal($"RecentFiles\tRecent1\t{asr}", Assert.Single(prf, l => l.StartsWith("RecentFiles\tRecent1\t", StringComparison.Ordinal)));
        Assert.Equal($"ASRFastKeys\t1\t{asr}", Assert.Single(prf, l => l.StartsWith("ASRFastKeys\t1\t", StringComparison.Ordinal)));
        // The prf sits in EW, one folder below the paths the user's profile gives relative to its own.
        Assert.Contains($"Plugins\tPlugin0\t{_box.File("TopSky.dll")}", prf);
    }

    [Fact]
    public void AirportWindowsShowOnlyTheMetarList()
    {
        var lists = _box.Read(@"Settings\Lists.txt");
        var prf = WriteTest(_box.Settings);

        Assert.Equal(_box.File(@"Settings\EW\EW airport Lists.txt"), Setting(prf, "SettingsfileDEP"));
        Assert.Equal(Setting(prf, "SettingsfileDEP"), Setting(prf, "SettingsfileSIL"));
        Assert.DoesNotContain("m_Visible:1", _box.Read(Setting(prf, "SettingsfileDEP")));
        Assert.Contains("m_X:5", _box.Read(Setting(prf, "SettingsfileDEP")));
        Assert.Equal(["TopSky:ACList/SECTOR LIST/m_Visible:0", "TopSky:Other:1"], _box.Read(Setting(prf, "SettingsfilePLUGINS")));
        Assert.Equal(["m_METARList:1", "m_ShowControllers:0", "m_ShowAircraft:0", "m_MetarListX:10000", "m_MetarListY:24"],
                     _box.Read(Setting(prf, "SettingsfileSCREEN")));
        Assert.Equal(lists, _box.Read(@"Settings\Lists.txt"));
    }

    [Fact]
    public void AirportWindowsSetEveryChatHandlerLevelToZero()
    {
        var general = _box.Read(@"Settings\General.txt");
        var prf = WriteTest(_box.Settings);

        Assert.Equal(_box.File(@"Settings\EW\EW airport General.txt"), Setting(prf, "Settingsfile"));
        var copy = _box.Read(Setting(prf, "Settingsfile"));
        Assert.Contains("m_FreqMessageLevel:0", copy);
        Assert.Contains("m_PrivateMessageLevel:0", copy);
        Assert.Contains("m_HandoffRequestLevel:0", copy);       // added: the user's file has none
        Assert.Equal(["ORIGPLANE", "m_Visible:0", "m_PlaySounds:1", "END"], copy[^4..]);
        Assert.Contains("m_PlaySounds:1", copy[..^4]);
        Assert.DoesNotContain(copy, l => l.StartsWith("m_FreqMessageLevel:4", StringComparison.Ordinal));
        Assert.Equal(general, _box.Read(@"Settings\General.txt"));
    }

    [Fact]
    public void AnAirportsOwnSettingsGetTheirOwnCopies()
    {
        var s = _box.Settings with
        {
            AirportSettings = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>>
            {
                ["*"] = new Dictionary<string, IReadOnlyDictionary<string, string?>>
                {
                    ["GENERAL"] = new Dictionary<string, string?> { ["m_FreqMessageLevel"] = "0", ["m_PrivateMessageLevel"] = "0" },
                },
                ["two"] = new Dictionary<string, IReadOnlyDictionary<string, string?>>
                {
                    ["general"] = new Dictionary<string, string?> { ["m_FreqMessageLevel"] = null, ["m_PlaySounds"] = "0" },
                },
            },
        };
        var plan = Planner.Plan(s, ["TEST", "TWO"], Sandbox.WorkArea);
        var files = ProfileFiles.WriteAirportFiles(s, plan, _progress);
        var test = Latin1.ReadAllLines(files["TEST"]);
        var two = Latin1.ReadAllLines(files["TWO"]);

        Assert.Equal(_box.File(@"Settings\EW\EW airport General.txt"), Setting(test, "Settingsfile"));
        Assert.Equal(_box.File(@"Settings\EW\EW TWO General.txt"), Setting(two, "Settingsfile"));
        Assert.Equal(_box.File(@"Settings\EW\EW TWO Lists.txt"), Setting(two, "SettingsfileDEP"));
        Assert.Equal(["m_PlaySounds:1", "m_FreqMessageLevel:0", "m_PrivateMessageLevel:0"], _box.Read(Setting(test, "Settingsfile"))[..3]);
        Assert.Equal(["m_PlaySounds:0", "m_FreqMessageLevel:4", "m_PrivateMessageLevel:0"], _box.Read(Setting(two, "Settingsfile"))[..3]);
        Assert.Equal(["m_METARList:1", "m_ShowControllers:0", "m_ShowAircraft:0", "m_MetarListX:1430", "m_MetarListY:45"],
                     _box.Read(Setting(two, "SettingsfileSCREEN")));
    }

    [Fact]
    public void SettingsForAFileTheProfileLacksAreReported()
    {
        var s = _box.Settings with
        {
            AirportSettings = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>>
            {
                ["*"] = new Dictionary<string, IReadOnlyDictionary<string, string?>>
                {
                    ["TAGS"] = new Dictionary<string, string?> { ["x"] = "1" },
                },
            },
        };
        var prf = WriteTest(s);
        Assert.DoesNotContain(prf, l => l.StartsWith("Settings\tSettingsfileTAGS\t", StringComparison.Ordinal));
        Assert.Contains(_progress.Reported, l => l.Contains("TAGS", StringComparison.Ordinal));
    }

    [Fact]
    public void PluginIsInstalledAndFramesTheAsr()
    {
        var prf = WriteTest(_box.Settings);

        Assert.Contains($"Plugins\tPlugin1\t{_box.File(@"EW\EWPlugin.dll")}", prf);
        Assert.Contains("Plugins\tPlugin1Display0\tStandard ES radar screen", prf);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(_box.File(@"EW\EWPlugin.dll")));
        var asr = _box.Read(@"ASR\EW\EW TEST GROUND.asr");
        Assert.DoesNotContain("WINDOWAREA:1:2:3:4", asr);
        Assert.Single(asr, l => l.StartsWith("WINDOWAREA:", StringComparison.Ordinal));
        Assert.DoesNotContain("PLUGIN:EuroWrapper:View:old", asr);
        Assert.Contains("PLUGIN:EuroWrapper:Dcenter:TEST", asr);
        Assert.Matches(@"^PLUGIN:EuroWrapper:View:[\d.]+ [\d.]+ [\d.]+ 0 40$", Assert.Single(asr, l => l.StartsWith("PLUGIN:EuroWrapper:View:", StringComparison.Ordinal)));
        Assert.DoesNotContain(asr, l => l.StartsWith("PLUGIN:EuroWrapper:StatusLine:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(StatusLine.ChatOnly, "chatonly", 40)]
    [InlineData(StatusLine.Hidden, "hidden", 0)]
    public void HiddenStatusLineAsrAsksThePluginForIt(StatusLine mode, string word, int tabs)
    {
        WriteTest(_box.Settings with { AirportStatusLine = mode });
        var asr = _box.Read(@"ASR\EW\EW TEST GROUND.asr");
        Assert.Contains($"PLUGIN:EuroWrapper:StatusLine:{word}", asr);
        Assert.EndsWith($" 0 {tabs}", Assert.Single(asr, l => l.StartsWith("PLUGIN:EuroWrapper:View:", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public void StatusLineDecidesTheReservedHeights()
    {
        var heights = (StatusLine mode, bool noPlugin) =>
        {
            var s = _box.Settings with { AirportStatusLine = mode, NoPlugin = noPlugin };
            return (s.AirportCommandBarHeight, s.AirportChatTabsHeight, s.Pack.CommandBarHeight);
        };
        Assert.Equal((21, 40, 21), heights(StatusLine.Shown, false));
        Assert.Equal((0, 40, 0), heights(StatusLine.ChatOnly, false));
        Assert.Equal((0, 0, 0), heights(StatusLine.Hidden, false));
        // Only the plug-in can hide it.
        Assert.Equal((21, 40, 21), heights(StatusLine.Hidden, true));
    }

    [Fact]
    public void HidingTheCommandRowGivesTheRadarItsHeight()
    {
        var shown = Planner.Plan(_box.Settings, ["TEST"], Sandbox.WorkArea);
        var hidden = Planner.Plan(_box.Settings with { AirportStatusLine = StatusLine.Hidden }, ["TEST"], Sandbox.WorkArea);
        var (a, b) = (shown.Airports[0], hidden.Airports[0]);
        // The same radar at the same scale, or a larger scale for the same window.
        Assert.True(b.Place.H < a.Place.H || hidden.Scale > shown.Scale, $"{a.Place} at {shown.Scale} vs {b.Place} at {hidden.Scale}");
    }

    [Fact]
    public void StatusLineCommandFollowsTheOption()
    {
        Assert.Equal(".ew statusline shown", LayoutRunner.StatusLineCommand(_box.Settings));
        Assert.Equal(".ew statusline chatonly", LayoutRunner.StatusLineCommand(_box.Settings with { AirportStatusLine = StatusLine.ChatOnly }));
        Assert.Equal(".ew statusline hidden", LayoutRunner.StatusLineCommand(_box.Settings with { AirportStatusLine = StatusLine.Hidden }));
    }

    [Fact]
    public void AnAirportsOwnGroundAsrIsTheBasis()
    {
        _box.Write(@"ASR\TEST GROUND.asr",
            "DisplayTypeName:Ground Radar display", @"SECTORFILE:C:\Old\old.sct", "SECTORTITLE:old.sct",
            "DisplayRotation:344.40000", "WINDOWAREA:1:2:3:4", "PLUGIN:Ground Radar plugin:GroundMode:TEST");
        _box.Write(@"ASR\TWO GND.asr", "DisplayTypeName:Standard ES radar screen", "PLUGIN:Ground Radar plugin:GroundMode:TWO");
        var plan = Planner.Plan(_box.Settings, ["TEST", "TWO", "THREE"], Sandbox.WorkArea);
        var files = ProfileFiles.WriteAirportFiles(_box.Settings, plan, _progress);

        var test = _box.Read(@"ASR\EW\EW TEST GROUND.asr");
        Assert.Equal(["DisplayTypeName:Ground Radar display", $"SECTORFILE:{_box.File("EW test.sct")}", "SECTORTITLE:EW test.sct", "DisplayRotation:0.00000"], test[..4]);
        Assert.Matches(@"^WINDOWAREA:[\d.]+:[\d.]+:[\d.]+:[\d.]+$", test[4]);
        Assert.Contains("PLUGIN:Ground Radar plugin:GroundMode:TEST", test);
        Assert.Contains("Plugins\tPlugin1Display0\tGround Radar display", Latin1.ReadAllLines(files["TEST"]));

        var two = _box.Read(@"ASR\EW\EW TWO GROUND.asr");
        Assert.Contains("PLUGIN:Ground Radar plugin:GroundMode:TWO", two);
        Assert.Single(two, l => l.StartsWith("WINDOWAREA:", StringComparison.Ordinal));   // added: the ASR has none

        Assert.Equal("DisplayTypeName:Standard ES radar screen", _box.Read(@"ASR\EW\EW THREE GROUND.asr")[0]);
        Assert.Equal(_box.File(@"ASR\Ground.asr"), ProfileFiles.AirportAsr(_box.Settings, "three"));
        Assert.Equal(_box.File(@"ASR\TEST GROUND.asr"), ProfileFiles.AirportAsr(_box.Settings, "test"));
    }

    [Fact]
    public void WithoutThePluginNothingLoadsIt()
    {
        var prf = WriteTest(_box.Settings with { NoPlugin = true });
        Assert.DoesNotContain(prf, l => l.Contains("EWPlugin", StringComparison.Ordinal));
        Assert.DoesNotContain(_box.Read(@"ASR\EW\EW TEST GROUND.asr"), l => l.StartsWith("PLUGIN:EuroWrapper:", StringComparison.Ordinal));
    }

    [Fact]
    public void LockedPluginCopyIsKeptWithAWarning()
    {
        Directory.CreateDirectory(_box.File("EW"));
        File.WriteAllBytes(_box.File(@"EW\EWPlugin.dll"), [9]);
        using (new FileStream(_box.File(@"EW\EWPlugin.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))   // like a running EuroScope
            WriteTest(_box.Settings);
        Assert.Equal([9], File.ReadAllBytes(_box.File(@"EW\EWPlugin.dll")));
        Assert.Contains(_progress.Reported, l => l.Contains("in use", StringComparison.Ordinal));
    }

    [Fact]
    public void MainProfileOpensTheMainAsr()
    {
        var prf = Latin1.ReadAllLines(ProfileFiles.WriteMainProfile(_box.Settings));
        Assert.Equal($"RecentFiles\tRecent1\t{_box.File(@"ASR\Radar.asr")}", Assert.Single(prf, l => l.StartsWith("RecentFiles\tRecent1\t", StringComparison.Ordinal)));
        Assert.Equal(_box.File(@"EW\main.prf"), ProfileFiles.WriteMainProfile(_box.Settings));
    }

    [Fact]
    public void MainProfileLoadsThePlugin()
    {
        var prf = Latin1.ReadAllLines(ProfileFiles.WriteMainProfile(_box.Settings));
        Assert.Contains($"Plugins\tPlugin1\t{_box.File(@"EW\EWPlugin.dll")}", prf);
        Assert.Contains("Plugins\tPlugin1Display0\tStandard ES radar screen", prf);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(_box.File(@"EW\EWPlugin.dll")));

        var without = Latin1.ReadAllLines(ProfileFiles.WriteMainProfile(_box.Settings with { NoPlugin = true }));
        Assert.DoesNotContain(without, l => l.Contains("EWPlugin", StringComparison.Ordinal));
    }

    private LayoutSettings WithPluginSettings(params (string Plugin, string Name, string Value)[] values) => _box.Settings with
    {
        PluginSettings = values.GroupBy(v => v.Plugin).ToDictionary(
            g => g.Key, g => (IReadOnlyDictionary<string, string>)g.ToDictionary(v => v.Name, v => v.Value)),
    };

    [Fact]
    public void PluginSettingsGoAtTheEndOfTheLocalSettingsFile()
    {
        _box.Write("TopSkySettingsLocal.txt", "// mine", "HTTP_UpdateCheckURL=https://real/");
        ProfileFiles.WritePluginSettings(WithPluginSettings(("topsky", "HTTP_UpdateCheckURL", "http://127.0.0.1:1/")), _progress);

        Assert.Equal(["// mine", "HTTP_UpdateCheckURL=https://real/", ProfileFiles.PluginBlockStart, "HTTP_UpdateCheckURL=http://127.0.0.1:1/", ProfileFiles.PluginBlockEnd],
                     _box.Read("TopSkySettingsLocal.txt"));
    }

    [Fact]
    public void PluginSettingsGoBeforeTheAirportSections()
    {
        _box.Write("TopSkySettingsLocal.txt", "A=1", "", "[ENZV]", "Airport_Elevation=15", "[ENVA]", "Airport_Elevation=56");
        ProfileFiles.WritePluginSettings(WithPluginSettings(("TopSky", "X", "1")), _progress);
        Assert.Equal(["A=1", "", ProfileFiles.PluginBlockStart, "X=1", ProfileFiles.PluginBlockEnd, "[ENZV]", "Airport_Elevation=15", "[ENVA]", "Airport_Elevation=56"],
                     _box.Read("TopSkySettingsLocal.txt"));

        // Rewriting moves nothing else, and a block an older EW left at the end is taken out of the last section.
        _box.Write("TopSkySettingsLocal.txt", [.. _box.Read("TopSkySettingsLocal.txt"), ProfileFiles.PluginBlockStart, "X=old", ProfileFiles.PluginBlockEnd]);
        ProfileFiles.WritePluginSettings(WithPluginSettings(("TopSky", "X", "2")), _progress);
        Assert.Equal(["A=1", "", ProfileFiles.PluginBlockStart, "X=2", ProfileFiles.PluginBlockEnd, "[ENZV]", "Airport_Elevation=15", "[ENVA]", "Airport_Elevation=56"],
                     _box.Read("TopSkySettingsLocal.txt"));
    }

    [Fact]
    public void PluginSettingsReplaceTheirBlockAndLeaveWithTheSetting()
    {
        _box.Write("TopSkySettingsLocal.txt", "A=1");
        ProfileFiles.WritePluginSettings(WithPluginSettings(("TopSky", "X", "1")), _progress);
        _box.Write("TopSkySettingsLocal.txt", [.. _box.Read("TopSkySettingsLocal.txt"), "B=2"]);   // the user adds a line after EW's block
        ProfileFiles.WritePluginSettings(WithPluginSettings(("TopSky", "X", "2")), _progress);
        Assert.Equal(["A=1", "B=2", ProfileFiles.PluginBlockStart, "X=2", ProfileFiles.PluginBlockEnd], _box.Read("TopSkySettingsLocal.txt"));

        ProfileFiles.WritePluginSettings(_box.Settings, _progress);
        Assert.Equal(["A=1", "B=2"], _box.Read("TopSkySettingsLocal.txt"));
    }

    [Fact]
    public void PluginSettingsCreateTheFileOnlyWhenNeeded()
    {
        ProfileFiles.WritePluginSettings(_box.Settings, _progress);
        Assert.False(File.Exists(_box.File("TopSkySettingsLocal.txt")));

        ProfileFiles.WritePluginSettings(WithPluginSettings(("TopSky", "X", "1")), _progress);
        Assert.Equal([ProfileFiles.PluginBlockStart, "X=1", ProfileFiles.PluginBlockEnd], _box.Read("TopSkySettingsLocal.txt"));
    }

    [Fact]
    public void PluginSettingsReachTheMainProfilesPluginsAndReportUnknownOnes()
    {
        _box.Write("Main.prf", "Plugins\tPlugin0\t\\Plugins\\GRplugin.dll");
        Directory.CreateDirectory(_box.File("Plugins"));
        var s = WithPluginSettings(("GRplugin", "X", "1"), ("Nope", "Y", "2")) with { MainProfile = _box.File("Main.prf") };
        ProfileFiles.WritePluginSettings(s, _progress);

        Assert.Equal([ProfileFiles.PluginBlockStart, "X=1", ProfileFiles.PluginBlockEnd], _box.Read(@"Plugins\GRpluginSettingsLocal.txt"));
        Assert.Contains(_progress.Reported, l => l.Contains("Nope.dll", StringComparison.Ordinal));
    }

    [Fact]
    public void PluginSettingsAreReadFromTheSettingsFile()
    {
        _box.Write(@"EW\settings.json", $$"""{ "Profile": {{System.Text.Json.JsonSerializer.Serialize(_box.File("Ground.prf"))}}, "MainASR": "x.asr", "PluginSettings": { "TopSky": { "HTTP_UpdateCheckURL": "http://127.0.0.1:1/" } } }""");
        var s = LayoutSettings.Load(_box.File(@"EW\settings.json"));
        Assert.Equal("http://127.0.0.1:1/", s.PluginSettings["TopSky"]["HTTP_UpdateCheckURL"]);
    }

    [Fact]
    public void HashesAFileAnotherProcessHoldsOpenForWriting()
    {
        using var holder = new FileStream(_box.File("EWPlugin.dll"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal(32, Latin1.Hash(_box.File("EWPlugin.dll")).Length);
    }
}

/// <summary>The user's real profile, copied into a sandbox: checks the generator against the files EuroScope actually uses.</summary>
public sealed class RealProfileTests
{
    [Fact]
    public void GeneratesFromTheUsersProfile()
    {
        LayoutSettings real;
        try
        {
            real = LayoutSettings.Load();
        }
        catch (Exception ex) when (ex is LayoutException or IOException)
        {
            Assert.Skip($"Needs the user's EuroScope profile: {ex.Message}");
            return;
        }
        Assert.SkipUnless(File.Exists(real.Profile) && File.Exists(real.FallbackGroundASR) && File.Exists(real.SectorProfile), "Needs the user's EuroScope profile.");
        using var box = new Sandbox();
        string Copy(string path)
        {
            var target = box.File(path[(real.DataFolder.Length + 1)..]);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(path, target, overwrite: true);
            return target;
        }
        foreach (var line in Latin1.ReadAllLines(real.Profile))
            if (line.Split('\t') is ["Settings", var key, var rel] && key.StartsWith("Settingsfile", StringComparison.OrdinalIgnoreCase))
                Copy(Path.Combine(real.DataFolder, rel.TrimStart('\\')));
        var s = real with { Profile = Copy(real.Profile), FallbackGroundASR = Copy(real.FallbackGroundASR), MainASR = box.File(@"ASR\Radar.asr"), PluginPath = box.File("EWPlugin.dll") };

        var plan = Planner.Plan(s, ["ENGM"], Sandbox.WorkArea);
        var prf = Latin1.ReadAllLines(ProfileFiles.WriteAirportFiles(s, plan, new Lines())["ENGM"]);

        Assert.Single(prf, l => l.StartsWith("RecentFiles\tRecent1\t", StringComparison.Ordinal) && l.EndsWith("EW ENGM GROUND.asr", StringComparison.Ordinal));
        Assert.Single(prf, l => l.StartsWith("Plugins\t", StringComparison.Ordinal) && l.EndsWith(@"\EW\EWPlugin.dll", StringComparison.Ordinal));
        var screen = prf.Single(l => l.StartsWith("Settings\tSettingsfileSCREEN\t", StringComparison.Ordinal)).Split('\t')[2];
        Assert.Contains("m_METARList:1", box.Read(screen));
        Assert.Contains("m_MetarListX:10000", box.Read(screen));
        var general = prf.Single(l => l.StartsWith("Settings\tSettingsfile\t", StringComparison.Ordinal)).Split('\t')[2];
        Assert.Contains("m_FreqMessageLevel:0", box.Read(general));
    }
}
