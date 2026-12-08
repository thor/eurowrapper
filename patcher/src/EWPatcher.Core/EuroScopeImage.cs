using System.Security.Cryptography;

namespace EWPatcher.Core;

public enum ImageKind
{
    /// <summary>EuroScope 3.2.3.2 with <see cref="ImageState.Patches"/> applied (possibly none).</summary>
    EuroScope3232,
    /// <summary>
    /// EuroScope 3.2.3.2, but its patch sites match no combination of patches: an interrupted
    /// write, another tool, or a patch earlier versions wrote.
    /// </summary>
    Modified,
    /// <summary>Not EuroScope 3.2.3.2, original or patched.</summary>
    Unsupported,
}

/// <summary>What a file turned out to be.</summary>
public readonly record struct ImageState(ImageKind Kind, Patches Patches = Patches.None)
{
    public static ImageState With(Patches patches) => new(ImageKind.EuroScope3232, patches);
    public static readonly ImageState Modified = new(ImageKind.Modified);
    public static readonly ImageState Unsupported = new(ImageKind.Unsupported);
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
        var bytes = PatchSites.Write(file[..Math.Min(file.Length, PatchSites.OriginalSize)].ToArray(), Patches.None);
        return IsOriginal(bytes) ? bytes : null;
    }

    /// <param name="original">Bytes for which <see cref="IsOriginal"/> holds; left unchanged.</param>
    public static byte[] Apply(ReadOnlySpan<byte> original, Patches patches)
    {
        if (!IsOriginal(original)) throw new ArgumentException("Not the original EuroScope 3.2.3.2 image.", nameof(original));
        if (!IsValid(patches)) throw new ArgumentException($"{patches} lacks a patch it requires.", nameof(patches));
        return PatchSites.Write(original.ToArray(), patches);
    }

    public static ImageState Detect(ReadOnlySpan<byte> file)
    {
        if (ToOriginal(file) is not { } original) return ImageState.Unsupported;
        foreach (var patches in Combinations())
            if (file.SequenceEqual(PatchSites.Write((byte[])original.Clone(), patches))) return ImageState.With(patches);
        return ImageState.Modified;
    }

    /// <summary>Every combination of patches that can be applied: each with the patches it requires.</summary>
    public static IEnumerable<Patches> Combinations() =>
        Enumerable.Range(0, (int)Patches.All + 1).Select(i => (Patches)i).Where(IsValid);

    public static bool IsValid(Patches patches) => PatchSites.IsValid(patches);
}
