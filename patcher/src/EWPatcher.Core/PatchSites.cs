namespace EWPatcher.Core;

/// <summary>Writes any combination of the patches; each patch keeps its own sites and section range.</summary>
internal static class PatchSites
{
    public const int OriginalSize = PatchSection.FileOffset;

    public static readonly IReadOnlyList<Patch> Patches = [BorderlessPatch.Patch, StereographicPatch.Patch];

    /// <summary>Every site <paramref name="applied"/> writes: each patch's, then the section's.</summary>
    public static IEnumerable<(Site Site, byte[] Bytes)> For(Patches applied)
    {
        var patches = Patches.Where(p => applied.HasFlag(p.Flag)).ToList();
        foreach (var patch in Patches)
        foreach (var site in patch.Sites)
            yield return (site, applied.HasFlag(patch.Flag) ? site.Patched : site.Original);
        foreach (var site in PatchSection.Sites(patches))
            yield return (site, patches.Count > 0 ? site.Patched : site.Original);
    }

    /// <summary>Writes every site for <paramref name="applied"/>, growing the buffer when a site lies past its end.</summary>
    public static byte[] Write(byte[] bytes, Patches applied)
    {
        foreach (var (site, b) in For(applied))
        {
            if (b.Length == 0) continue;
            if (bytes.Length < site.Offset + b.Length) Array.Resize(ref bytes, site.Offset + b.Length);
            b.CopyTo(bytes, site.Offset);
        }
        return bytes;
    }
}
