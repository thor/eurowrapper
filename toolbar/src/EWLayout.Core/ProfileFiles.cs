using System.Globalization;
using System.Text.RegularExpressions;

namespace EWLayout.Core;

/// <summary>
/// Writes the EuroScope files EW windows start with. Profile paths are relative to the profile's
/// folder, written with a leading backslash. The user's own files are only read.
/// </summary>
public static partial class ProfileFiles
{
    private const string Prefix = "EW";

    /// <summary>
    /// Writes "EW &lt;ICAO&gt;.prf" and "EW\EW &lt;ICAO&gt; GROUND.asr" for each planned airport: the
    /// ASR's WINDOWAREA frames the airport at the plan's scale, and the profile opens that ASR at
    /// startup (RecentFiles/Recent1) and on fast key 1. Returns each airport's profile path.
    /// </summary>
    public static IReadOnlyDictionary<string, string> WriteAirportFiles(LayoutSettings s, LayoutPlan plan, IProgress<string> progress)
    {
        var result = new Dictionary<string, string>();
        if (plan.Airports.Count == 0) return result;
        var asrDir = Path.Combine(Path.GetDirectoryName(s.Asr)!, Prefix);
        Directory.CreateDirectory(asrDir);
        var asrLines = Latin1.ReadAllLines(s.Asr);
        var profileLines = Latin1.ReadAllLines(s.Profile);
        var pluginLines = s.UsePlugin ? InstallPlugin(s, asrLines, profileLines, progress) : [];
        var listLines = WriteListSettings(s, profileLines, "airport", s.AirportLists);
        var replaced = listLines.Select(l => l.Split('\t')[1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        profileLines = [.. profileLines.Where(l => SettingKey().Match(l) is not { Success: true } m || !replaced.Contains(m.Groups[1].Value)), .. listLines];

        foreach (var a in plan.Airports)
        {
            var area = Framing.Area(a.Frame, plan.Scale, a.Place.W, a.Place.H - s.CommandBarHeight);
            var windowArea = "WINDOWAREA:" + string.Join(':', new[] { area.MinLat, area.MinLon, area.MaxLat, area.MaxLon }
                .Select(v => v.ToString("F6", CultureInfo.InvariantCulture)));
            var asrFile = Path.Combine(asrDir, $"{Prefix} {a.Icao} GROUND.asr");
            var lines = asrLines.Select(l => l.StartsWith("WINDOWAREA:", StringComparison.OrdinalIgnoreCase) ? windowArea : l)
                                .Where(l => !l.StartsWith("PLUGIN:EuroWrapper:", StringComparison.OrdinalIgnoreCase))
                                .ToList();
            if (s.UsePlugin)
            {
                // Read by the plug-in when the ASR loads, so a new window comes up framed without commands.
                lines.Add($"PLUGIN:EuroWrapper:Dcenter:{a.Icao}");
                lines.Add($"PLUGIN:EuroWrapper:View:{FormatView(s, a.Frame, plan.Scale)}");
            }
            Latin1.WriteAllLines(asrFile, lines);

            var rel = Relative(s, asrFile);
            var prf = Path.Combine(s.DataFolder, $"{Prefix} {a.Icao}.prf");
            Latin1.WriteAllLines(prf, [
                .. profileLines.Where(l => !StartupAsr().IsMatch(l)),
                $"RecentFiles\tRecent1\t{rel}",
                $"ASRFastKeys\t1\t{rel}",
                .. pluginLines]);
            result[a.Icao] = prf;
        }
        return result;
    }

    /// <summary>Writes "EW main.prf": the main profile with MainAsr as the ASR opened at startup. Returns its path.</summary>
    public static string WriteMainProfile(LayoutSettings s)
    {
        if (!s.MainAsr.StartsWith(s.DataFolder, StringComparison.OrdinalIgnoreCase))
            throw new LayoutException($"MainAsr must be inside the profile folder {s.DataFolder}.");
        var prf = Path.Combine(s.DataFolder, $"{Prefix} main.prf");
        Latin1.WriteAllLines(prf, [
            .. Latin1.ReadAllLines(s.EffectiveMainProfile).Where(l => !l.StartsWith("RecentFiles\tRecent1\t", StringComparison.OrdinalIgnoreCase)),
            $"RecentFiles\tRecent1\t{Relative(s, s.MainAsr)}"]);
        return prf;
    }

    /// <summary>"&lt;lat&gt; &lt;lon&gt; &lt;px per metre&gt; &lt;top&gt; &lt;bottom&gt;" for ".ew view" and the ASR's EuroWrapper:View.</summary>
    public static string FormatView(LayoutSettings s, Frame f, double scale) =>
        string.Format(CultureInfo.InvariantCulture, "{0:F6} {1:F6} {2:F6} 0 {3}", f.Lat, f.Lon, scale, s.ChatTabsHeight);

    /// <summary>
    /// Copies the plug-in to "&lt;profile folder&gt;\EW\EWPlugin.dll" and returns profile lines that load it
    /// for the ASR's display type. Running EW windows lock the copy; it is then kept if unchanged,
    /// and a newer build waits until they are closed.
    /// </summary>
    internal static string[] InstallPlugin(LayoutSettings s, string[] asrLines, string[] profileLines, IProgress<string> progress)
    {
        var dir = Path.Combine(s.DataFolder, Prefix);
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, "EWPlugin.dll");
        if (!File.Exists(target) || !Latin1.Hash(target).AsSpan().SequenceEqual(Latin1.Hash(s.PluginPath)))
        {
            try
            {
                File.Copy(s.PluginPath, target, overwrite: true);
            }
            catch (IOException)
            {
                progress.Report("EWPlugin.dll is in use by running EW windows; they keep the old build until closed.");
            }
        }

        const string displayKey = "DisplayTypeName:";
        var display = asrLines.FirstOrDefault(l => l.StartsWith(displayKey, StringComparison.OrdinalIgnoreCase))?[displayKey.Length..];
        if (string.IsNullOrEmpty(display)) display = "Standard ES radar screen";
        var used = profileLines.Select(l => PluginNumber().Match(l)).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        var n = used.Count > 0 ? used.Max() + 1 : 0;
        return [$"Plugins\tPlugin{n}\t{Relative(s, target)}", $"Plugins\tPlugin{n}Display0\t{display}"];
    }

    private static readonly string[] ListFileKeys = ["ARR", "CONFLICT", "DEP", "FP", "PILOTING", "SEL", "SIL"];

    private static readonly (string Panel, string Flag)[] ScreenPanels =
        [("METAR", "m_METARList"), ("CONTROLLERS", "m_ShowControllers"), ("AIRCRAFT", "m_ShowAircraft")];

    /// <summary>
    /// Writes "EW &lt;name&gt; ..." copies of the profile's list, plug-in and screen settings files in
    /// which only the lists named in <paramref name="show"/> are visible, and returns the profile
    /// lines that use them. The SDK can't show or hide lists, so the copies do:
    /// EuroScope's lists have "m_Visible" inside each list section (SIL, DEP, ...) of the
    /// Settingsfile&lt;LIST&gt; files; plug-in lists are "&lt;plug-in&gt;:ACList/&lt;title&gt;/m_Visible" in
    /// SettingsfilePLUGINS; screen panels are flags in SettingsfileSCREEN.
    /// </summary>
    internal static string[] WriteListSettings(LayoutSettings s, string[] profileLines, string name, IEnumerable<string> show)
    {
        var visible = show.Select(l => l.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in profileLines.Select(l => SettingsFile().Match(l)).Where(m => m.Success))
            sources[m.Groups[1].Value] = m.Groups[2].Value;

        var copies = new Dictionary<string, string>();
        string Copy(string rel, Func<string[], IEnumerable<string>> transform)
        {
            if (copies.TryGetValue(rel, out var done)) return done;
            var src = Path.Combine(s.DataFolder, rel.TrimStart('\\'));
            var dir = Path.Combine(Path.GetDirectoryName(src)!, Prefix);
            Directory.CreateDirectory(dir);
            var dst = Path.Combine(dir, $"{Prefix} {name} {Path.GetFileName(src)}");
            Latin1.WriteAllLines(dst, transform(Latin1.ReadAllLines(src)));
            return copies[rel] = Relative(s, dst);
        }

        IEnumerable<string> Lists(string[] lines)
        {
            string? section = null;
            foreach (var l in lines)
            {
                if (l.Equals("END", StringComparison.OrdinalIgnoreCase)) section = null;
                else if (SectionName().IsMatch(l)) section = l;
                yield return section is not null && l.StartsWith("m_Visible:", StringComparison.OrdinalIgnoreCase)
                    ? $"m_Visible:{Flag(visible.Contains(section))}"
                    : l;
            }
        }

        IEnumerable<string> Plugins(string[] lines) => lines.Select(l =>
            PluginList().Match(l) is { Success: true } m ? $"{m.Groups[1].Value}{Flag(visible.Contains(m.Groups[2].Value))}" : l);

        IEnumerable<string> Screen(string[] lines) => lines.Select(l =>
        {
            foreach (var (panel, flag) in ScreenPanels)
                if (Regex.IsMatch(l, $@"^{flag}:\d+$", RegexOptions.IgnoreCase)) return $"{flag}:{Flag(visible.Contains(panel))}";
            return l;
        });

        var result = new List<string>();
        foreach (var key in ListFileKeys)
            if (sources.TryGetValue(key, out var rel)) result.Add($"Settings\tSettingsfile{key}\t{Copy(rel, Lists)}");
        if (sources.TryGetValue("PLUGINS", out var plugins)) result.Add($"Settings\tSettingsfilePLUGINS\t{Copy(plugins, Plugins)}");
        if (sources.TryGetValue("SCREEN", out var screen)) result.Add($"Settings\tSettingsfileSCREEN\t{Copy(screen, Screen)}");
        return [.. result];
    }

    private static string Flag(bool on) => on ? "1" : "0";

    private static string Relative(LayoutSettings s, string path) =>
        path.StartsWith(s.DataFolder, StringComparison.OrdinalIgnoreCase)
            ? path[s.DataFolder.Length..]
            : throw new LayoutException($"{path} is outside the profile folder {s.DataFolder}.");

    [GeneratedRegex(@"^Settings\t(\w+)\t", RegexOptions.IgnoreCase)]
    private static partial Regex SettingKey();

    [GeneratedRegex(@"^Settings\tSettingsfile(\w+)\t(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SettingsFile();

    [GeneratedRegex(@"^(RecentFiles\tRecent1|ASRFastKeys\t1)\t", RegexOptions.IgnoreCase)]
    private static partial Regex StartupAsr();

    [GeneratedRegex(@"^Plugins\tPlugin(\d+)\t", RegexOptions.IgnoreCase)]
    private static partial Regex PluginNumber();

    [GeneratedRegex(@"^[A-Z]+$", RegexOptions.IgnoreCase)]
    private static partial Regex SectionName();

    [GeneratedRegex(@"^(.+?:ACList/(.+?)/m_Visible:)\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex PluginList();
}
