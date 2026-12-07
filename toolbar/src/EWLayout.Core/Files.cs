using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EWLayout.Core;

/// <summary>EuroScope's files are ANSI; Latin-1 round-trips every byte unchanged.</summary>
public static class Latin1
{
    public static IEnumerable<string> ReadLines(string path) => File.ReadLines(path, Encoding.Latin1);
    public static string[] ReadAllLines(string path) => File.ReadAllLines(path, Encoding.Latin1);
    public static void WriteAllLines(string path, IEnumerable<string> lines) => File.WriteAllLines(path, lines, Encoding.Latin1);

    /// <summary>
    /// SHA-256 of a file another process may hold open, such as a plug-in EuroScope has loaded:
    /// a plain read refuses those.
    /// </summary>
    public static byte[] Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return SHA256.HashData(stream);
    }
}

public static class Icao
{
    /// <summary>Normalises "ENGM, enbr;ENZV" or lists of them to unique upper-case identifiers, in order.</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string> airports) =>
        [.. airports.SelectMany(a => a.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
                    .Select(a => a.ToUpperInvariant())
                    .Distinct()];
}

/// <summary>EuroWrapper's own files (settings.json, state.json, airports.txt), in the profile folder's "EW" subfolder.</summary>
public static class OwnFiles
{
    /// <summary>The file's path; creates the folder, so the file can be written.</summary>
    public static string In(string dataFolder, string name) =>
        System.IO.Path.Combine(Directory.CreateDirectory(System.IO.Path.Combine(dataFolder, ProfileFiles.Prefix)).FullName, name);
}

/// <summary>"EW\airports.txt": the airports the user wants, shared by the toolbar and the command line.</summary>
public sealed class AirportList(string dataFolder)
{
    public string Path { get; } = OwnFiles.In(dataFolder, "airports.txt");

    /// <summary>The saved list, or null if none was saved yet.</summary>
    public IReadOnlyList<string>? Load() => File.Exists(Path) ? Icao.Normalize(Latin1.ReadAllLines(Path)) : null;

    public void Save(IEnumerable<string> airports) => Latin1.WriteAllLines(Path, Icao.Normalize(airports));
}

/// <summary>
/// The contents of "EW\state.json". Every value is optional: the file is shared by the toolbar
/// and the layout, and older versions wrote keys this one no longer reads, which are kept.
/// </summary>
public sealed record EWState
{
    /// <summary>Where the toolbar docks: the strip above the main window as last laid out.</summary>
    public int? StripX { get; init; }
    public int? StripY { get; init; }
    public int? StripW { get; init; }

    public bool? Expanded { get; init; }
    /// <summary>The toolbar's position after the user dragged it; null when docked.</summary>
    public int? ToolbarX { get; init; }
    public int? ToolbarY { get; init; }
    public bool? StartMain { get; init; }
    public bool? CenterCommand { get; init; }
    public LayoutMode? LayoutMode { get; init; }
    public StatusLine? AirportStatusLine { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Other { get; set; }
}

public sealed class StateStore(string dataFolder)
{
    // The toolbar writes its options while a layout in the background records the strip.
    private static readonly Lock Gate = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Path { get; } = OwnFiles.In(dataFolder, "state.json");

    public EWState Load()
    {
        lock (Gate) return Read();
    }

    public void Update(Func<EWState, EWState> change)
    {
        lock (Gate)
        {
            var json = JsonSerializer.Serialize(change(Read()), Json);
            File.WriteAllText(Path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    private EWState Read()
    {
        try
        {
            return File.Exists(Path) ? JsonSerializer.Deserialize<EWState>(File.ReadAllText(Path), Json) ?? new() : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }
}
