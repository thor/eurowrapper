using EWPatcher.Core;

namespace EWPatcher.Tests;

/// <summary>
/// The installed EuroScope.exe, or the one in EUROSCOPE_DIR (CI unpacks the installer there),
/// normalised to the original 3.2.3.2 bytes in memory. It is only read; tests that write work on
/// copies in a temp folder.
/// </summary>
internal static class RealImage
{
    private static readonly string ExePath = Environment.GetEnvironmentVariable("EUROSCOPE_DIR") is { Length: > 0 } dir
        ? Path.Combine(dir, "EuroScope.exe")
        : PatchFile.DefaultPath;

    private static readonly Lazy<byte[]?> Original = new(() =>
        File.Exists(ExePath) ? EuroScopeImage.ToOriginal(File.ReadAllBytes(ExePath)) : null);

    public static byte[] Require()
    {
        Assert.SkipWhen(Original.Value is null, $"Needs EuroScope 3.2.3.2 at {ExePath}.");
        return Original.Value!;
    }
}

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"EWPatcherTests-{Guid.NewGuid():N}");

    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
