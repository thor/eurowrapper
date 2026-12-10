namespace EWPatcher.Core;

/// <summary>Writes any valid combination of the patches; each patch keeps its own sites and section range.</summary>
internal static class PatchSites
{
    public const int OriginalSize = PatchSection.FileOffset;

    // A patch comes after the patch it requires, so its bytes win the sites they share.
    public static readonly IReadOnlyList<Patch> Patches = [BorderlessPatch.Patch, StereographicPatch.Patch, MagneticPatch.Patch, DistanceLabelPatch.Patch, SectorRebuildPatch.Patch, HideableStatusLinePatch.Patch, LoadingNotificationPatch.Patch, FollowDragPatch.Patch];

    /// <summary>Every patch in <paramref name="applied"/> has the patches it requires.</summary>
    public static bool IsValid(Patches applied) =>
        Core.Patches.All.HasFlag(applied) && Patches.All(p => !applied.HasFlag(p.Flag) || applied.HasFlag(p.Requires));

    /// <summary>Every site <paramref name="applied"/> writes: each patch's, then the section's.</summary>
    public static IEnumerable<(Site Site, byte[] Bytes)> For(Patches applied)
    {
        if (!IsValid(applied)) throw new ArgumentException($"{applied} lacks a patch it requires.", nameof(applied));
        var patches = Patches.Where(p => applied.HasFlag(p.Flag)).ToList();
        foreach (var shared in Patches.SelectMany(p => p.Sites, (p, s) => (Patch: p, Site: s)).GroupBy(x => x.Site.Offset))
        {
            var last = shared.LastOrDefault(x => applied.HasFlag(x.Patch.Flag)).Site;
            yield return last is { } site ? (site, site.Patched) : (shared.First().Site, shared.First().Site.Original);
        }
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
