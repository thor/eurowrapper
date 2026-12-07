using EWPatcher.Core;

namespace EWPatcher.Tests;

public class PatchSitesTests
{
    public static TheoryData<Patches> AllCombinations => [.. EuroScopeImage.Combinations()];

    private static IEnumerable<Site> EverySite =>
        PatchSites.Patches.SelectMany(p => p.Sites).Concat(PatchSection.Sites(PatchSites.Patches));

    [Fact]
    public void SitesDoNotOverlap()
    {
        var sites = EverySite.OrderBy(s => s.Offset).ToList();
        for (var i = 1; i < sites.Count; i++)
        {
            var previous = sites[i - 1];
            Assert.True(previous.Offset + Math.Max(previous.Original.Length, previous.Patched.Length) <= sites[i].Offset,
                $"{previous.Name} runs into {sites[i].Name}");
        }
    }

    [Fact]
    public void EveryInPlaceSiteKeepsItsLength()
    {
        foreach (var site in EverySite.Where(s => s.Offset < PatchSites.OriginalSize))
            Assert.True(site.Original.Length == site.Patched.Length, site.Name);
    }

    [Fact]
    public void PatchesKeepToTheirOwnSectionRanges()
    {
        var ranges = PatchSites.Patches.OrderBy(p => p.SectionOffset).ToList();
        for (var i = 1; i < ranges.Count; i++)
            Assert.True(ranges[i - 1].SectionEnd <= ranges[i].SectionOffset, $"{ranges[i - 1].Flag} runs into {ranges[i].Flag}");
    }

    [Theory]
    [InlineData(Patches.None, 0)]
    [InlineData(Patches.Borderless, 0x400)]
    [InlineData(Patches.Stereographic, 0x600)]
    [InlineData(Patches.All, 0x600)]
    public void AppendedSectionIsTheOnlyGrowth(Patches patches, int sectionSize)
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], patches);
        Assert.Equal(PatchSites.OriginalSize + sectionSize, bytes.Length);
    }

    [Fact]
    public void BorderlessAloneKeepsTheSectionItAlwaysHad()
    {
        // Files patched before the patches could be combined still read as Borderless.
        var header = PatchSection.Sites([BorderlessPatch.Patch]).Single(s => s.Name == "Section header .esrsz");
        Assert.Equal(Convert.FromHexString("2E657372737A00000004000000D03800000400000098370000000000000000000000000020000060"), header.Patched);
    }

    [Fact]
    public void EachPatchWritesOnlyItsOwnSitesAndCode()
    {
        var baseline = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.None);
        var both = PatchSites.Write((byte[])baseline.Clone(), Patches.All);
        var borderless = PatchSites.Write((byte[])baseline.Clone(), Patches.Borderless);
        var stereographic = PatchSites.Write((byte[])baseline.Clone(), Patches.Stereographic);

        // Together, each patch's bytes are what it writes alone; only the shared section's size differs.
        foreach (var patch in PatchSites.Patches)
        {
            var alone = patch.Flag == Patches.Borderless ? borderless : stereographic;
            foreach (var site in patch.Sites)
                Assert.Equal(alone.AsSpan(site.Offset, site.Patched.Length).ToArray(), both.AsSpan(site.Offset, site.Patched.Length).ToArray());
            var code = PatchSection.FileOffset + patch.SectionOffset;
            Assert.Equal(patch.SectionCode, both.AsSpan(code, patch.SectionCode.Length).ToArray());
            Assert.Equal(patch.SectionCode, alone.AsSpan(code, patch.SectionCode.Length).ToArray());
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void ResettingSitesUndoesAnyCombination(Patches patches)
    {
        var random = new byte[PatchSites.OriginalSize];
        new Random(3232).NextBytes(random);
        var baseline = PatchSites.Write(random, Patches.None);

        var patched = PatchSites.Write((byte[])baseline.Clone(), patches);
        var reset = PatchSites.Write(patched[..PatchSites.OriginalSize], Patches.None);

        Assert.Equal(patches == Patches.None, baseline.SequenceEqual(patched));
        Assert.Equal(baseline, reset);
    }
}
