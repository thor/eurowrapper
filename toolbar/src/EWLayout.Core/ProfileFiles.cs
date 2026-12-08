using System.Globalization;
using System.Text.RegularExpressions;

namespace EWLayout.Core;

/// <summary>
/// Writes the EuroScope files EW windows start with. The user's own files are only read, except
/// EW's marked block in other plug-ins' "&lt;name&gt;SettingsLocal.txt" (<see cref="WritePluginSettings"/>).
/// </summary>
public static partial class ProfileFiles
{
    internal const string Prefix = "EW";

    /// <summary>
    /// Writes "EW\&lt;ICAO&gt;.prf" and "EW\EW &lt;ICAO&gt; GROUND.asr" for each planned airport: a copy
    /// of the airport's own ASR (<see cref="AirportAsr"/>) whose WINDOWAREA frames the airport at the
    /// plan's scale, and a profile that opens that ASR at startup (RecentFiles/Recent1) and on fast
    /// key 1. The profile uses copies of the settings files with AirportLists and AirportSettings
    /// applied. Returns each airport's profile path.
    /// </summary>
    public static IReadOnlyDictionary<string, string> WriteAirportFiles(LayoutSettings s, LayoutPlan plan, IProgress<string> progress)
    {
        var result = new Dictionary<string, string>();
        if (plan.Airports.Count == 0) return result;
        var asrDir = Path.Combine(Path.GetDirectoryName(s.FallbackGroundASR)!, Prefix);
        Directory.CreateDirectory(asrDir);
        var profileLines = InFull(s.Profile);
        var plugin = s.UsePlugin ? InstallPlugin(s, progress) : null;
        var sector = Planner.SectorPath(s);
        var settingsByCopy = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var a in plan.Airports)
        {
            var (copy, overrides) = AirportOverrides(s, a.Icao);
            if (!settingsByCopy.TryGetValue(copy, out var settingsLines))
                settingsByCopy[copy] = settingsLines = WriteSettingsCopies(s, profileLines, copy, s.AirportLists, overrides, progress);
            var replaced = settingsLines.Select(l => l.Split('\t')[1]).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var area = Framing.Area(a.Frame, a.Scale, a.Place.W, a.Place.H - s.AirportCommandBarHeight);
            var windowArea = "WINDOWAREA:" + string.Join(':', new[] { area.MinLat, area.MinLon, area.MaxLat, area.MaxLon }
                .Select(v => v.ToString("F6", CultureInfo.InvariantCulture)));
            var asrFile = Path.Combine(asrDir, $"{Prefix} {a.Icao} GROUND.asr");
            var asrLines = Latin1.ReadAllLines(AirportAsr(s, a.Icao));
            var lines = Framed(asrLines, windowArea, sector).ToList();
            if (s.UsePlugin)
            {
                // Read by the plug-in when the ASR loads, so a new window comes up framed without commands.
                if (s.EffectiveAirportStatusLine != StatusLine.Shown)
                    lines.Add($"PLUGIN:EuroWrapper:StatusLine:{StatusLineWord(s.EffectiveAirportStatusLine)}");
                lines.Add($"PLUGIN:EuroWrapper:Dcenter:{a.Icao}");
                lines.Add($"PLUGIN:EuroWrapper:View:{FormatView(s, a.Frame, a.Scale)}");
            }
            Latin1.WriteAllLines(asrFile, lines);

            var prf = OwnFiles.In(s.DataFolder, $"{a.Icao}.prf");
            Latin1.WriteAllLines(prf, [
                .. profileLines.Where(l => !StartupAsr().IsMatch(l) && (SettingKey().Match(l) is not { Success: true } m || !replaced.Contains(m.Groups[1].Value))),
                .. settingsLines,
                $"RecentFiles\tRecent1\t{asrFile}",
                $"ASRFastKeys\t1\t{asrFile}",
                .. plugin is null ? [] : PluginLines(s, plugin, asrLines, profileLines)]);
            result[a.Icao] = prf;
        }
        return result;
    }

    /// <summary>
    /// The ASR an airport window starts from: the user's own "&lt;ICAO&gt; GROUND.asr" or
    /// "&lt;ICAO&gt; GND.asr" beside <see cref="LayoutSettings.FallbackGroundASR"/>, else FallbackGroundASR itself.
    /// </summary>
    public static string AirportAsr(LayoutSettings s, string icao)
    {
        var dir = Path.GetDirectoryName(s.FallbackGroundASR)!;
        return GroundAsrKinds.Select(kind => Path.Combine(dir, $"{icao.ToUpperInvariant()} {kind}.asr"))
                             .FirstOrDefault(File.Exists) ?? s.FallbackGroundASR;
    }

    private static readonly string[] GroundAsrKinds = ["GROUND", "GND"];

    /// <summary>
    /// The ASR's lines with EW's frame, less what would undo it: the sector file is the one EW measured
    /// the airport in (a saved ASR names the one it was saved with, often since replaced, and EuroScope
    /// then asks which to make active), and the display is north-up, as the layout packs it.
    /// </summary>
    private static IEnumerable<string> Framed(string[] lines, string windowArea, string sector)
    {
        var framed = false;
        foreach (var l in lines)
        {
            if (l.StartsWith("PLUGIN:EuroWrapper:", StringComparison.OrdinalIgnoreCase)) continue;
            if (l.StartsWith("WINDOWAREA:", StringComparison.OrdinalIgnoreCase))
            {
                framed = true;
                yield return windowArea;
            }
            else if (l.StartsWith("SECTORFILE:", StringComparison.OrdinalIgnoreCase)) yield return $"SECTORFILE:{sector}";
            else if (l.StartsWith("SECTORTITLE:", StringComparison.OrdinalIgnoreCase)) yield return $"SECTORTITLE:{Path.GetFileName(sector)}";
            else if (l.StartsWith("DisplayRotation:", StringComparison.OrdinalIgnoreCase)) yield return "DisplayRotation:0.00000";
            else yield return l;
        }
        if (!framed) yield return windowArea;
    }

    /// <summary>
    /// Writes "EW\main.prf": the main profile with MainASR as the ASR opened at startup, loading the
    /// plug-in, so `.ew status` works there too. Returns its path. The plug-in copy is the one
    /// <see cref="WriteAirportFiles"/> keeps current; it is installed here only when missing.
    /// </summary>
    public static string WriteMainProfile(LayoutSettings s)
    {
        var prf = OwnFiles.In(s.DataFolder, "main.prf");
        var profileLines = InFull(s.EffectiveMainProfile);
        string[] pluginLines = [];
        if (s.UsePlugin)
        {
            var target = InstalledPluginPath(s);
            if (!File.Exists(target)) InstallPlugin(s, new Progress<string>());
            pluginLines = PluginLines(s, target, Latin1.ReadAllLines(s.MainASR), profileLines);
        }
        Latin1.WriteAllLines(prf, [
            .. profileLines.Where(l => !l.StartsWith("RecentFiles\tRecent1\t", StringComparison.OrdinalIgnoreCase)),
            $"RecentFiles\tRecent1\t{s.MainASR}",
            .. pluginLines]);
        return prf;
    }

    internal const string PluginBlockStart = "// EuroWrapper start: rewritten on every Apply from PluginSettings in EW\\settings.json";
    internal const string PluginBlockEnd = "// EuroWrapper end";

    /// <summary>
    /// Puts <see cref="LayoutSettings.PluginSettings"/> into "&lt;name&gt;SettingsLocal.txt" beside each
    /// plug-in DLL the profiles load, as a block before the first airport section that EW replaces each time; a plug-in with no
    /// settings loses its block. Plug-ins read these files when they load, so only windows started after this get them.
    /// </summary>
    public static void WritePluginSettings(LayoutSettings s, IProgress<string> progress)
    {
        var dlls = new[] { s.Profile, s.EffectiveMainProfile }
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(InFull)
            .Select(l => PluginDll().Match(l))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var settings = new Dictionary<string, IReadOnlyDictionary<string, string>>(s.PluginSettings, StringComparer.OrdinalIgnoreCase);

        foreach (var name in settings.Keys.Where(k => !dlls.Any(d => Path.GetFileNameWithoutExtension(d).Equals(k, StringComparison.OrdinalIgnoreCase))))
            progress.Report($"PluginSettings: no plug-in {name}.dll in {Path.GetFileName(s.Profile)}; its settings are left out.");

        foreach (var dll in dlls)
        {
            var name = Path.GetFileNameWithoutExtension(dll);
            var file = Path.Combine(Path.GetDirectoryName(dll)!, $"{name}SettingsLocal.txt");
            var values = settings.GetValueOrDefault(name) ?? new Dictionary<string, string>();
            var old = File.Exists(file) ? Latin1.ReadAllLines(file) : null;
            if (old is null && (values.Count == 0 || !Directory.Exists(Path.GetDirectoryName(file)))) continue;

            var kept = WithoutPluginBlock(old ?? []).ToList();
            // Lines after a "[ICAO]" header belong to that airport, so the block goes after the
            // global settings, before the first section.
            var at = kept.FindIndex(l => SectionHeader().IsMatch(l));
            if (at < 0) at = kept.Count;
            string[] lines = [
                .. kept[..at],
                .. values.Count == 0 ? Array.Empty<string>() : [PluginBlockStart, .. values.Select(v => $"{v.Key}={v.Value}"), PluginBlockEnd],
                .. kept[at..]];
            if (old is not null && old.SequenceEqual(lines, StringComparer.Ordinal)) continue;
            Latin1.WriteAllLines(file, lines);
            progress.Report(values.Count == 0 ? $"Removed EuroWrapper's settings from {file}" : $"Set {string.Join(", ", values.Keys)} in {file}");
        }
    }

    private static IEnumerable<string> WithoutPluginBlock(string[] lines)
    {
        var inBlock = false;
        foreach (var l in lines)
        {
            if (l.StartsWith("// EuroWrapper start", StringComparison.Ordinal)) inBlock = true;
            else if (inBlock && l == PluginBlockEnd) inBlock = false;
            else if (!inBlock) yield return l;
        }
    }

    /// <summary>"&lt;lat&gt; &lt;lon&gt; &lt;px per metre&gt; &lt;top&gt; &lt;bottom&gt;" for ".ew view" and the ASR's EuroWrapper:View.</summary>
    public static string FormatView(LayoutSettings s, Frame f, double scale) =>
        string.Format(CultureInfo.InvariantCulture, "{0:F6} {1:F6} {2:F6} 0 {3}", f.Lat, f.Lon, scale, s.AirportChatTabsHeight);

    /// <summary>The plug-in's word for a status line (".ew statusline shown|chatonly|hidden").</summary>
    public static string StatusLineWord(StatusLine mode) => mode.ToString().ToLowerInvariant();

    private static string InstalledPluginPath(LayoutSettings s) => Path.Combine(s.DataFolder, Prefix, "EWPlugin.dll");

    /// <summary>
    /// Copies the plug-in to "&lt;profile folder&gt;\EW\EWPlugin.dll" and returns that path. Running EW
    /// windows lock the copy; it is then kept if unchanged, and a newer build waits until they are closed.
    /// </summary>
    internal static string InstallPlugin(LayoutSettings s, IProgress<string> progress)
    {
        var target = InstalledPluginPath(s);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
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
        return target;
    }

    /// <summary>Profile lines that load the installed plug-in for the ASR's display type.</summary>
    private static string[] PluginLines(LayoutSettings s, string target, string[] asrLines, string[] profileLines)
    {
        const string displayKey = "DisplayTypeName:";
        var display = asrLines.FirstOrDefault(l => l.StartsWith(displayKey, StringComparison.OrdinalIgnoreCase))?[displayKey.Length..];
        if (string.IsNullOrEmpty(display)) display = "Standard ES radar screen";
        var used = profileLines.Select(l => PluginNumber().Match(l)).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        var n = used.Count > 0 ? used.Max() + 1 : 0;
        return [$"Plugins\tPlugin{n}\t{target}", $"Plugins\tPlugin{n}Display0\t{display}"];
    }

    private static readonly string[] ListFileKeys = ["ARR", "CONFLICT", "DEP", "FP", "PILOTING", "SEL", "SIL"];

    private static readonly (string Panel, string Flag)[] ScreenPanels =
        [("METAR", "m_METARList"), ("CONTROLLERS", "m_ShowControllers"), ("AIRCRAFT", "m_ShowAircraft")];

    /// <summary>The plain "Settingsfile" line, named in <see cref="LayoutSettings.AirportSettings"/>.</summary>
    private const string GeneralKey = "GENERAL";

    /// <summary>
    /// The settings an airport window changes, by settings file key: "*" overlaid with the
    /// airport's own entry, whose nulls drop a "*" value. Copy is the name its settings copies
    /// carry: "airport" when shared by every airport without an entry, else the ICAO.
    /// </summary>
    internal static (string Copy, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Overrides) AirportOverrides(LayoutSettings s, string icao)
    {
        var merged = new Dictionary<string, Dictionary<string, string?>>(StringComparer.OrdinalIgnoreCase);
        void Overlay(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> files)
        {
            foreach (var (file, values) in files)
            {
                if (!merged.TryGetValue(file, out var target)) merged[file] = target = new(StringComparer.OrdinalIgnoreCase);
                foreach (var (name, value) in values) target[name] = value;
            }
        }

        var all = s.AirportSettings.FirstOrDefault(e => e.Key == "*").Value;
        var own = s.AirportSettings.FirstOrDefault(e => e.Key.Equals(icao, StringComparison.OrdinalIgnoreCase)).Value;
        if (all is not null) Overlay(all);
        if (own is not null) Overlay(own);
        var overrides = merged.ToDictionary(
            f => f.Key,
            f => (IReadOnlyDictionary<string, string>)f.Value.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value!, StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
        return (own is null ? "airport" : icao.ToUpperInvariant(), overrides);
    }

    /// <summary>
    /// Writes "EW &lt;name&gt; ..." copies of the profile's settings files and returns the profile lines
    /// that use them. The SDK can't show or hide lists or change settings, so the copies do. Only the
    /// lists named in <paramref name="show"/> are visible: EuroScope's lists have "m_Visible" inside
    /// each list section (SIL, DEP, ...) of the Settingsfile&lt;LIST&gt; files; plug-in lists are
    /// "&lt;plug-in&gt;:ACList/&lt;title&gt;/m_Visible" in SettingsfilePLUGINS; screen panels are flags in
    /// SettingsfileSCREEN. Each of <paramref name="overrides"/> replaces a top-level "name:value"
    /// line of its file, or is added at the top when the file has none.
    /// </summary>
    internal static string[] WriteSettingsCopies(LayoutSettings s, string[] profileLines, string name, IEnumerable<string> show,
                                                 IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> overrides, IProgress<string> progress)
    {
        var visible = show.Select(l => l.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in profileLines.Select(l => SettingsFile().Match(l)).Where(m => m.Success))
            sources[m.Groups[1].Value.Length == 0 ? GeneralKey : m.Groups[1].Value] = m.Groups[2].Value;

        IEnumerable<string> Lists(string[] lines) => WithSections(lines).Select(x =>
            x.Section is not null && x.Line.StartsWith("m_Visible:", StringComparison.OrdinalIgnoreCase)
                ? $"m_Visible:{Flag(visible.Contains(x.Section))}"
                : x.Line);

        IEnumerable<string> Plugins(string[] lines) => lines.Select(l =>
            PluginList().Match(l) is { Success: true } m ? $"{m.Groups[1].Value}{Flag(visible.Contains(m.Groups[2].Value))}" : l);

        IEnumerable<string> Screen(string[] lines) => lines.Select(l =>
        {
            foreach (var (panel, flag) in ScreenPanels)
                if (Regex.IsMatch(l, $@"^{flag}:\d+$", RegexOptions.IgnoreCase)) return $"{flag}:{Flag(visible.Contains(panel))}";
            return l;
        });

        // Several keys may name one file (lists often share one), so each file is written once with every edit its keys need.
        var edits = new Dictionary<string, List<Func<string[], IEnumerable<string>>>>(StringComparer.OrdinalIgnoreCase);
        void Edit(string key, Func<string[], IEnumerable<string>> edit)
        {
            if (!sources.TryGetValue(key, out var rel)) return;
            if (!edits.TryGetValue(rel, out var list)) edits[rel] = list = [];
            list.Add(edit);
        }
        foreach (var key in ListFileKeys) Edit(key, Lists);
        Edit("PLUGINS", Plugins);
        Edit("SCREEN", Screen);
        foreach (var (key, values) in overrides)
        {
            if (values.Count == 0) continue;
            if (sources.ContainsKey(key)) Edit(key, lines => Override(lines, values));
            else progress.Report($"AirportSettings: {Path.GetFileName(s.Profile)} has no Settingsfile line for {key}; its settings are left out.");
        }

        var copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rel, fileEdits) in edits)
        {
            var src = Path.Combine(s.DataFolder, rel.TrimStart('\\'));
            var dir = Path.Combine(Path.GetDirectoryName(src)!, Prefix);
            Directory.CreateDirectory(dir);
            var dst = Path.Combine(dir, $"{Prefix} {name} {Path.GetFileName(src)}");
            Latin1.WriteAllLines(dst, fileEdits.Aggregate(Latin1.ReadAllLines(src), (lines, edit) => [.. edit(lines)]));
            copies[rel] = dst;
        }

        return [.. sources.Where(e => copies.ContainsKey(e.Value))
                          .Select(e => $"Settings\tSettingsfile{(e.Key == GeneralKey ? "" : e.Key)}\t{copies[e.Value]}")];
    }

    private static IEnumerable<string> Override(string[] lines, IReadOnlyDictionary<string, string> values)
    {
        var missing = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
        var result = WithSections(lines).Select(x =>
        {
            var colon = x.Line.IndexOf(':', StringComparison.Ordinal);
            if (x.Section is not null || colon <= 0 || !values.TryGetValue(x.Line[..colon], out var value)) return x.Line;
            missing.Remove(x.Line[..colon]);
            return $"{x.Line[..colon]}:{value}";
        }).ToList();
        return [.. missing.Select(v => $"{v.Key}:{v.Value}"), .. result];
    }

    /// <summary>Each line with the section it is in ("DEP" ... "END"), null at the top level.</summary>
    private static IEnumerable<(string Line, string? Section)> WithSections(IEnumerable<string> lines)
    {
        string? section = null;
        foreach (var l in lines)
        {
            if (l.Equals("END", StringComparison.OrdinalIgnoreCase))
            {
                yield return (l, section);
                section = null;
                continue;
            }
            if (SectionName().IsMatch(l)) section = l;
            yield return (l, section);
        }
    }

    private static string Flag(bool on) => on ? "1" : "0";

    /// <summary>
    /// The profile's lines with its paths in full. Its paths with a leading backslash are relative to its
    /// folder, and EW's profiles sit one folder down, in EW.
    /// </summary>
    private static string[] InFull(string profile)
    {
        var folder = Path.GetDirectoryName(profile)!;
        return [.. Latin1.ReadAllLines(profile).Select(l =>
        {
            var tab = l.LastIndexOf('\t');
            var value = l[(tab + 1)..];
            return tab >= 0 && value.StartsWith('\\') && !value.StartsWith(@"\\", StringComparison.Ordinal) ? l[..(tab + 1)] + folder + value : l;
        })];
    }

    [GeneratedRegex(@"^Settings\t(\w+)\t", RegexOptions.IgnoreCase)]
    private static partial Regex SettingKey();

    [GeneratedRegex(@"^Settings\tSettingsfile(\w*)\t(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SettingsFile();

    [GeneratedRegex(@"^(RecentFiles\tRecent1|ASRFastKeys\t1)\t", RegexOptions.IgnoreCase)]
    private static partial Regex StartupAsr();

    [GeneratedRegex(@"^Plugins\tPlugin(\d+)\t", RegexOptions.IgnoreCase)]
    private static partial Regex PluginNumber();

    [GeneratedRegex(@"^\s*\[.*\]\s*$")]
    private static partial Regex SectionHeader();

    [GeneratedRegex(@"^Plugins\tPlugin\d+\t(.+\.dll)$", RegexOptions.IgnoreCase)]
    private static partial Regex PluginDll();

    [GeneratedRegex(@"^[A-Z]+$", RegexOptions.IgnoreCase)]
    private static partial Regex SectionName();

    [GeneratedRegex(@"^(.+?:ACList/(.+?)/m_Visible:)\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex PluginList();
}
