using System.Security.Cryptography;

namespace EWPatcher.Core;

/// <summary>What the patcher can write.</summary>
public enum PatchMode { Original, Borderless, Framed }

/// <summary>What a file turned out to be.</summary>
public enum ImageState
{
    Original,
    Borderless,
    Framed,
    /// <summary>EuroScope 3.2.3.2, but its patch sites match no mode (an interrupted write, or another tool).</summary>
    Modified,
    /// <summary>Not EuroScope 3.2.3.2, original or patched.</summary>
    Unsupported,
}

public static class EuroScopeImage
{
    private static readonly byte[] OriginalSha256 =
        Convert.FromHexString("E61551C65BDD37F393733533EA8CAAAB9B310CBE08C8B63D486AD18128BA6B9E");

    public static bool IsOriginal(ReadOnlySpan<byte> file) =>
        file.Length == PatchSites.OriginalSize && SHA256.HashData(file).AsSpan().SequenceEqual(OriginalSha256);

    /// <summary>
    /// Resets every patch site and drops the appended section. The result hashing to the original
    /// validates the input whatever state it is in, so a file is never patched on a guess.
    /// </summary>
    /// <returns>The original 3.2.3.2 bytes, or null when the file is anything else.</returns>
    public static byte[]? ToOriginal(ReadOnlySpan<byte> file)
    {
        var bytes = PatchSites.Write(file[..Math.Min(file.Length, PatchSites.OriginalSize)].ToArray(), PatchMode.Original);
        return IsOriginal(bytes) ? bytes : null;
    }

    /// <param name="original">Bytes for which <see cref="IsOriginal"/> holds; left unchanged.</param>
    public static byte[] Apply(ReadOnlySpan<byte> original, PatchMode mode)
    {
        if (!IsOriginal(original)) throw new ArgumentException("Not the original EuroScope 3.2.3.2 image.", nameof(original));
        return PatchSites.Write(original.ToArray(), mode);
    }

    public static ImageState Detect(ReadOnlySpan<byte> file)
    {
        if (ToOriginal(file) is not { } original) return ImageState.Unsupported;
        foreach (var mode in Enum.GetValues<PatchMode>())
            if (file.SequenceEqual(PatchSites.Write((byte[])original.Clone(), mode))) return ToState(mode);
        return ImageState.Modified;
    }

    public static ImageState ToState(PatchMode mode) => mode switch
    {
        PatchMode.Original => ImageState.Original,
        PatchMode.Borderless => ImageState.Borderless,
        PatchMode.Framed => ImageState.Framed,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}
