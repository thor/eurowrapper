using System.Text.Json;
using System.Text.Json.Serialization;

namespace EWLayout.Core;

public enum LayoutMode
{
    /// <summary>The main window takes all width the airports don't need; airport windows tile the side columns.</summary>
    Fill,
    /// <summary>Fixed main width (MainWidthFraction); each window only as large as its airport.</summary>
    Compact,
}

/// <summary>EuroScope's status line below the radar: the command row, the chat lines and the handler tabs.</summary>
public enum StatusLine
{
    Shown,
    /// <summary>No command row; the chat lines and tabs stay. Typed and sent commands still work.</summary>
    ChatOnly,
    /// <summary>No command row, chat lines or tabs. Typed and sent commands still work.</summary>
    Hidden,
}

/// <summary>
/// Everything a layout depends on. "EW\settings.json" in the EuroScope profile folder overrides any
/// default. Only <see cref="Profile"/> has none: <see cref="Load"/> works out the other files from it.
/// </summary>
public sealed record LayoutSettings
{
    public static string EuroScopeData { get; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EuroScope");

    public static string DefaultFile => OwnFiles.In(EuroScopeData, "settings.json");

    /// <summary>The profile airport windows start from. Its folder holds every generated file. Required.</summary>
    public string Profile { get; init; } = "";
    /// <summary>The profile whose sector file the airports are measured with. Default: <see cref="Profile"/>.</summary>
    public string SectorProfile { get; init; } = "";
    /// <summary>The ASR airport windows start from. Default: <see cref="MainASR"/>.</summary>
    public string FallbackGroundASR { get; init; } = "";
    /// <summary>The main window's profile; null means <see cref="Profile"/>. It is started as "EW\main.prf", a copy opening <see cref="MainASR"/>.</summary>
    public string? MainProfile { get; init; }
    /// <summary>The main window's ASR. Default: the ASR on the main profile's first fast key, else the one it opened last.</summary>
    public string MainASR { get; init; } = "";
    public bool NoMain { get; init; }
    /// <summary>Also send ".center ICAO", framing each airport symmetrically around its reference point.</summary>
    public bool CenterCommand { get; init; }
    public LayoutMode Mode { get; init; } = LayoutMode.Fill;
    public string EuroScope { get; init; } = @"C:\Program Files (x86)\EuroScope\EuroScope.exe";
    /// <summary>The main window's width in Compact, and its minimum width in Fill.</summary>
    public double MainWidthFraction { get; init; } = 0.4;
    public double MarginMeters { get; init; } = 100;
    public int Gap { get; init; }
    public int MinWidth { get; init; } = 300;
    public int MinHeight { get; init; } = 200;
    /// <summary>EuroScope's toolbar row, drawn over the top of the radar view.</summary>
    public int ToolbarHeight { get; init; } = 24;
    /// <summary>The message panel (and plug-in lines) drawn over the bottom of the radar view.</summary>
    public int MessageAreaHeight { get; init; } = 95;
    /// <summary>The command line strip below the radar view.</summary>
    public int CommandBarHeight { get; init; } = 21;
    /// <summary>Pixels kept free above the main window.</summary>
    public int TopReserve { get; init; }
    public int StartupTimeoutSeconds { get; init; } = 120;
    /// <summary>
    /// The EuroWrapper plug-in. When it exists, airport windows load it and are framed through it
    /// instead of reopening their ASR through the fast key.
    /// </summary>
    public string PluginPath { get; init; } = System.IO.Path.Combine(AppContext.BaseDirectory, "EWPlugin.dll");
    /// <summary>
    /// With the plug-in, EuroScope's radar area already excludes the toolbar and chat lines, but the
    /// chat tab labels (one row per message handler) are drawn over its bottom.
    /// </summary>
    public int ChatTabsHeight { get; init; } = 40;
    /// <summary>
    /// Lists airport windows show; every other is hidden. EuroScope's lists (SIL, SEL, DEP, ARR, FP,
    /// CONFLICT, PILOTING), screen panels (METAR, CONTROLLERS, AIRCRAFT), and plug-in lists by title
    /// (such as "SECTOR LIST").
    /// </summary>
    public IReadOnlyList<string> AirportLists { get; init; } = ["METAR"];
    /// <summary>
    /// Settings airport windows change in their copies of the profile's settings files. Keyed by
    /// airport: "*" applies to every airport window; an ICAO adds to it, and null there keeps the
    /// profile's own value. Inside, the file by the profile's Settingsfile key ("GENERAL" for the
    /// plain Settingsfile line, "SCREEN", "PLUGINS", ...), then "name": "value" for each
    /// top-level "name:value" line. An airport with its own entry gets its own copies.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>> AirportSettings { get; init; } = DefaultAirportSettings;
    public bool NoPlugin { get; init; }
    /// <summary>
    /// Settings for the other plug-ins EW windows load, by DLL name without ".dll" ("TopSky",
    /// "GRplugin"), then "name": "value". These plug-ins read their settings only from files beside
    /// their DLL, so EW keeps its own block in "&lt;name&gt;SettingsLocal.txt" there, after the global
    /// settings and before the first "[ICAO]" section, whose lines apply to that airport only.
    /// Windows outside EW that load the same DLL get them too.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> PluginSettings { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>();
    /// <summary>
    /// EuroScope's status line in airport windows; the main window keeps its own, where messages
    /// arrive. Hiding it gives the radar its height. Needs the plug-in and EuroScope.exe patched with
    /// EWPatcher's "Hideable status line"; without the patch it stays.
    /// </summary>
    public StatusLine AirportStatusLine { get; init; } = StatusLine.Shown;

    // Every chat handler's display level (General settings, "Chat handlers display levels").
    private static readonly string[] MessageLevels =
    [
        "m_MessageInfoLevel", "m_MessageWarningLevel", "m_MessageErrorLevel", "m_ServerMessageLevel",
        "m_AtcMessageLevel", "m_BroadcastMessageLevel", "m_SupMessageLevel", "m_AtisMessageLevel",
        "m_PrivateMessageLevel", "m_FreqMessageLevel", "m_PointOutLevel", "m_HandoffRequestLevel",
        "m_HandoffAcceptLevel", "m_HandoffRefuseLevel", "m_CoordinationRequestLevel",
        "m_CoordinationAcceptLevel", "m_CoordinationRefuseLevel",
    ];

    /// <summary>
    /// Airport windows set every chat handler to level 0 (no confirmation, no flashing; the main
    /// window keeps the user's levels). Tested live: this doesn't keep the chat area closed, which
    /// opens at startup on the selected "Message" handler whatever the levels. Their METAR panel sits in the
    /// top right corner, just below EuroScope's toolbar; EuroScope keeps a panel inside the window,
    /// so a large X puts it against the right edge.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>> DefaultAirportSettings { get; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>>
        {
            ["*"] = new Dictionary<string, IReadOnlyDictionary<string, string?>>
            {
                ["GENERAL"] = MessageLevels.Select(k => (k, (string?)"0")).Append(("m_NeverCloseFreqChat", "0")).ToDictionary(),
                ["SCREEN"] = new Dictionary<string, string?> { ["m_MetarListX"] = "10000", ["m_MetarListY"] = "24" },
            },
        };

    [JsonIgnore] public string DataFolder => System.IO.Path.GetDirectoryName(Profile)!;
    [JsonIgnore] public string EffectiveMainProfile => MainProfile ?? Profile;
    [JsonIgnore] public bool UsePlugin => !NoPlugin && File.Exists(PluginPath);
    /// <summary>The status line airport windows get: only the plug-in can hide it.</summary>
    [JsonIgnore] public StatusLine EffectiveAirportStatusLine => UsePlugin ? AirportStatusLine : StatusLine.Shown;
    [JsonIgnore] public int AirportCommandBarHeight => EffectiveAirportStatusLine == StatusLine.Shown ? CommandBarHeight : 0;
    [JsonIgnore] public int AirportChatTabsHeight => EffectiveAirportStatusLine == StatusLine.Hidden ? 0 : ChatTabsHeight;
    [JsonIgnore] public PackOptions Pack => new(AirportCommandBarHeight, MinWidth, MinHeight, Gap);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// The defaults, overridden by <paramref name="path"/> when it exists. Paths may use %VARIABLES%.
    /// Throws <see cref="NoProfileException"/> when no <see cref="Profile"/> is set.
    /// </summary>
    public static LayoutSettings Load(string? path = null)
    {
        path ??= DefaultFile;
        LayoutSettings settings;
        try
        {
            settings = File.Exists(path) ? JsonSerializer.Deserialize<LayoutSettings>(File.ReadAllText(path), Json) ?? new() : new();
        }
        catch (JsonException ex)
        {
            throw new LayoutException($"{path}: {ex.Message}");
        }
        if (settings.MainWidthFraction is < 0.1 or > 0.9)
            throw new LayoutException($"{path}: MainWidthFraction must be between 0.1 and 0.9.");
        if (string.IsNullOrEmpty(settings.Profile)) throw new NoProfileException(path);
        var profile = Expand(settings.Profile);
        CheckProfile(profile);
        var mainProfile = string.IsNullOrEmpty(settings.MainProfile) ? null : Expand(settings.MainProfile);
        var mainAsr = string.IsNullOrEmpty(settings.MainASR) ? LastAsr(mainProfile ?? profile, path) : Expand(settings.MainASR);
        return settings with
        {
            Profile = profile,
            SectorProfile = string.IsNullOrEmpty(settings.SectorProfile) ? profile : Expand(settings.SectorProfile),
            FallbackGroundASR = string.IsNullOrEmpty(settings.FallbackGroundASR) ? mainAsr : Expand(settings.FallbackGroundASR),
            MainProfile = mainProfile,
            MainASR = mainAsr,
            EuroScope = Expand(settings.EuroScope),
            PluginPath = Expand(settings.PluginPath),
        };
    }

    /// <summary>
    /// Sets <see cref="Profile"/> in the settings file at <paramref name="path"/>, creating the file if
    /// it doesn't exist. An existing file keeps its text and comments: the setting goes in after its "{".
    /// </summary>
    public static void SaveProfile(string path, string profile)
    {
        CheckProfile(profile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + System.IO.Path.DirectorySeparatorChar;
        if (profile.StartsWith(appData, StringComparison.OrdinalIgnoreCase))
            profile = System.IO.Path.Combine("%APPDATA%", profile[appData.Length..]);
        var entry = $"\"Profile\": {JsonSerializer.Serialize(profile)}";
        if (!File.Exists(path))
        {
            File.WriteAllText(path, $"{{\n  {entry}\n}}\n");
            return;
        }
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
        var reader = new Utf8JsonReader(bytes.AsSpan(bom), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                throw new LayoutException($"{path}: expected a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new LayoutException($"{path}: {ex.Message}");
        }
        var at = bom + (int)reader.TokenStartIndex + 1;
        File.WriteAllBytes(path, [.. bytes[..at], .. System.Text.Encoding.UTF8.GetBytes($"\n  {entry},"), .. bytes[at..]]);
    }

    // EuroWrapper rewrites every EW file on Apply, so one can't be the profile it starts from.
    private static void CheckProfile(string profile)
    {
        if (System.IO.Path.GetFileName(profile).StartsWith(ProfileFiles.Prefix + " ", StringComparison.OrdinalIgnoreCase)
            || ProfileFiles.Prefix.Equals(System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(profile)), StringComparison.OrdinalIgnoreCase))
            throw new LayoutException($"{System.IO.Path.GetFileName(profile)} is one of EuroWrapper's own files; choose one of your own profiles.");
    }

    private static readonly string[] AsrKeys = ["ASRFastKeys\t1\t", "RecentFiles\tRecent1\t"];

    /// <summary>The ASR on the profile's first fast key, else the one it opened last.</summary>
    private static string LastAsr(string profile, string settingsFile)
    {
        var lines = Latin1.ReadAllLines(profile);
        var rel = AsrKeys
            .Select(key => lines.FirstOrDefault(l => l.StartsWith(key, StringComparison.OrdinalIgnoreCase))?[key.Length..])
            .FirstOrDefault(r => !string.IsNullOrWhiteSpace(r))
            ?? throw new LayoutException($"{System.IO.Path.GetFileName(profile)} has opened no ASR yet: open one in EuroScope with it, or set MainASR in {settingsFile}.");
        return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(profile)!, rel.TrimStart('\\'));
    }

    private static string Expand(string path) => System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
}

/// <summary>No <see cref="LayoutSettings.Profile"/> is set: the user hasn't chosen one yet.</summary>
public sealed class NoProfileException(string settingsFile) : LayoutException(
    $"Choose the EuroScope profile EuroWrapper starts its windows from: open EWToolbar.exe, or set \"Profile\" in {settingsFile}.")
{
    public string SettingsFile { get; } = settingsFile;
}
