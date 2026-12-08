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
        // A patch may re-patch a site of the patch it requires; those count once.
        var sites = EverySite.DistinctBy(s => s.Offset).OrderBy(s => s.Offset).ToList();
        for (var i = 1; i < sites.Count; i++)
        {
            var previous = sites[i - 1];
            Assert.True(previous.Offset + Math.Max(previous.Original.Length, previous.Patched.Length) <= sites[i].Offset,
                $"{previous.Name} runs into {sites[i].Name}");
        }
    }

    [Fact]
    public void OnlyAPatchItRequiresSharesASite()
    {
        var shared = PatchSites.Patches.SelectMany(p => p.Sites, (p, s) => (Patch: p, Site: s)).GroupBy(x => x.Site.Offset).Where(g => g.Count() > 1);
        foreach (var group in shared)
        {
            var (first, later) = (group.First(), group.Skip(1).ToList());
            Assert.All(later, x => Assert.True(x.Patch.Requires.HasFlag(first.Patch.Flag), $"{x.Patch.Flag} shares {x.Site.Name} with {first.Patch.Flag}"));
            Assert.All(later, x => Assert.Equal(first.Site.Original, x.Site.Original));
        }
    }

    [Fact]
    public void ARequiredPatchComesFirst()
    {
        var patches = PatchSites.Patches.ToList();
        foreach (var patch in patches)
            Assert.All(patches.Where(p => patch.Requires.HasFlag(p.Flag)), required => Assert.True(patches.IndexOf(required) < patches.IndexOf(patch)));
    }

    [Theory]
    [InlineData(Patches.HideableStatusLine)]
    [InlineData(Patches.HideableStatusLine | Patches.Stereographic)]
    public void ACombinationWithoutARequiredPatchIsRefused(Patches patches)
    {
        Assert.DoesNotContain(patches, EuroScopeImage.Combinations());
        Assert.Throws<ArgumentException>(() => PatchSites.Write(new byte[PatchSites.OriginalSize], patches));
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
    [InlineData(Patches.Borderless | Patches.HideableStatusLine, 0x400)]
    [InlineData(Patches.Stereographic, 0x1000)]
    [InlineData(Patches.All & ~Patches.LoadingNotification, 0x1000)]
    [InlineData(Patches.LoadingNotification, 0x800)]
    [InlineData(Patches.All, 0x1000)]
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
        var all = PatchSites.Write((byte[])baseline.Clone(), Patches.All);

        // Together, each patch's bytes are what it writes with just the patches it requires, except
        // where a later patch re-patches its site; only the shared section's size differs.
        foreach (var patch in PatchSites.Patches)
        {
            var alone = PatchSites.Write((byte[])baseline.Clone(), patch.Flag | patch.Requires);
            foreach (var site in patch.Sites)
            {
                var last = EverySite.Last(s => s.Offset == site.Offset);
                Assert.Equal(site.Patched, alone.AsSpan(site.Offset, site.Patched.Length).ToArray());
                Assert.Equal(last.Patched, all.AsSpan(site.Offset, site.Patched.Length).ToArray());
            }
            var code = PatchSection.FileOffset + patch.SectionOffset;
            Assert.Equal(patch.SectionCode, all.AsSpan(code, patch.SectionCode.Length).ToArray());
            Assert.Equal(patch.SectionCode, alone.AsSpan(code, patch.SectionCode.Length).ToArray());
        }
    }

    [Theory]
    [InlineData(Patches.Borderless, "00D07800")]
    [InlineData(Patches.Borderless | Patches.HideableStatusLine, "A0D37800")]
    [InlineData(Patches.All, "A0D37800")]
    public void TheWindowProcSlotPointsAtTheOutermostHook(Patches patches, string slot)
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], patches);
        Assert.Equal(Convert.FromHexString(slot), bytes.AsSpan(0x17A110, 4).ToArray());
    }

    [Fact]
    public void StatusLineHooksCallTheirCaves()
    {
        // .text maps file offset + 0x400C00 to its VA; .esrsz starts at VA 0x78D000.
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Borderless | Patches.HideableStatusLine);
        foreach (var (offset, cave) in new[] { (0x48489, 0x310), (0x3CEB0, 0x340), (0x34C26, 0x370) })
        {
            Assert.Equal(0xE8, bytes[offset]);
            var target = offset + 0x400C00 + 5 + BitConverter.ToInt32(bytes, offset + 1);
            Assert.Equal(PatchSection.Va + cave, target);
            Assert.NotEqual(0, bytes[PatchSection.FileOffset + cave]);
        }
    }

    [Fact]
    public void StatusLineEntryChainsToTheBorderlessPreHook()
    {
        // jne rel32 at +0x3A8 goes on to the pre-hook at +0x000 for every message but 0xBE57.
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Borderless | Patches.HideableStatusLine);
        var jne = PatchSection.FileOffset + 0x3A8;
        Assert.Equal([0x0F, 0x85], bytes[jne..(jne + 2)]);
        Assert.Equal(0, 0x3A8 + 6 + BitConverter.ToInt32(bytes, jne + 2));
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
