using EWLayout.Core;

namespace EWLayout.Tests;

/// <summary>
/// A EuroScope profile folder in a temp directory: a sector file with three airports, a ground
/// profile with general, list, plug-in and screen settings files, two ASRs and a stand-in plug-in DLL.
/// Nothing under %APPDATA% is read or written.
/// </summary>
internal sealed class Sandbox : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), $"EWLayoutTests-{Guid.NewGuid():N}");

    public LayoutSettings Settings { get; }

    public static readonly Rect WorkArea = new(0, 0, 3440, 1400);

    public Sandbox()
    {
        Directory.CreateDirectory(Root);
        Write("EW test.sct",
            "[AIRPORT]",
            "TEST 118.100 N060.00.00.000 E011.00.00.000 D",
            "TWO 118.200 N061.00.00.000 E010.00.00.000 D",
            "THREE 118.300 N062.00.00.000 E009.00.00.000 D",
            "[RUNWAY]",
            "01 19 010 190 N061.00.00.000 E010.00.00.000 N061.01.00.000 E010.00.00.000 TWO",
            "[REGIONS]",
            "REGIONNAME TEST Hard",
            "HardSurface N060.00.30.000 E011.00.30.000",
            "N060.00.30.000 E010.59.30.000",
            "N059.59.30.000 E011.00.00.000",
            "REGIONNAME TEST Grass",
            "Grass N060.02.00.000 E011.00.00.000");
        Write("Sector.prf", "Settings\tsector\t\\EW test.sct");
        Write("Ground.prf",
            "Settings\tSettingsfile\t\\Settings\\General.txt",
            "Settings\tSettingsfileDEP\t\\Settings\\Lists.txt",
            "Settings\tSettingsfileSIL\t\\Settings\\Lists.txt",
            "Settings\tSettingsfilePLUGINS\t\\Settings\\Plugins.txt",
            "Settings\tSettingsfileSCREEN\t\\Settings\\Screen.txt",
            "RecentFiles\tRecent1\t\\ASR\\Old.asr",
            "ASRFastKeys\t1\t\\ASR\\Old.asr",
            "Plugins\tPlugin0\t\\TopSky.dll");
        Write(@"ASR\Ground.asr", "DisplayTypeName:Standard ES radar screen", "WINDOWAREA:1:2:3:4", "PLUGIN:EuroWrapper:View:old");
        Write(@"ASR\Radar.asr", "WINDOWAREA:1:2:3:4");
        Write(@"Settings\Lists.txt", "DEP", "m_Visible:1", "m_X:5", "END", "SIL", "m_Visible:1", "END");
        Write(@"Settings\Plugins.txt", "TopSky:ACList/SECTOR LIST/m_Visible:1", "TopSky:Other:1");
        Write(@"Settings\Screen.txt", "m_METARList:0", "m_ShowControllers:1", "m_ShowAircraft:1", "m_MetarListX:1430", "m_MetarListY:45");
        Write(@"Settings\General.txt", "m_PlaySounds:1", "m_FreqMessageLevel:4", "m_PrivateMessageLevel:3", "ORIGPLANE", "m_Visible:0", "m_PlaySounds:1", "END");
        System.IO.File.WriteAllBytes(File("EWPlugin.dll"), [1, 2, 3]);

        Settings = new LayoutSettings
        {
            Profile = File("Ground.prf"),
            SectorProfile = File("Sector.prf"),
            FallbackGroundASR = File(@"ASR\Ground.asr"),
            MainASR = File(@"ASR\Radar.asr"),
            PluginPath = File("EWPlugin.dll"),
        };
    }

    public string File(string relative) => Path.Combine(Root, relative);

    public string[] Read(string relative) => Latin1.ReadAllLines(File(relative.TrimStart('\\')));

    public void Write(string relative, params string[] lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File(relative))!);
        Latin1.WriteAllLines(File(relative), lines);
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}

internal sealed class Lines : IProgress<string>
{
    public List<string> Reported { get; } = [];
    public void Report(string value) => Reported.Add(value);
}
