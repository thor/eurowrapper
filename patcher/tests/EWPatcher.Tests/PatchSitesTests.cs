using EWPatcher.Core;

namespace EWPatcher.Tests;

public class PatchSitesTests
{
    [Fact]
    public void SitesDoNotOverlap()
    {
        var sites = PatchSites.All.OrderBy(s => s.Offset).ToList();
        for (var i = 1; i < sites.Count; i++)
        {
            var previous = sites[i - 1];
            var end = previous.Offset + Enum.GetValues<PatchMode>().Max(m => previous.BytesFor(m).Length);
            Assert.True(end <= sites[i].Offset, $"{previous.Name} runs into {sites[i].Name}");
        }
    }

    [Fact]
    public void EveryInPlaceSiteKeepsItsLength()
    {
        foreach (var site in PatchSites.All.Where(s => s.Offset < PatchSites.OriginalSize))
        {
            Assert.Equal(site.Original.Length, site.BytesFor(PatchMode.Borderless).Length);
            Assert.Equal(site.Original.Length, site.BytesFor(PatchMode.Framed).Length);
        }
    }

    [Fact]
    public void AppendedSectionIsTheOnlyGrowth()
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], PatchMode.Borderless);
        Assert.Equal(PatchSites.OriginalSize + PatchSites.SectionSize, bytes.Length);
    }

    [Theory]
    [InlineData(PatchMode.Borderless)]
    [InlineData(PatchMode.Framed)]
    public void ResettingSitesUndoesAMode(PatchMode mode)
    {
        var random = new byte[PatchSites.OriginalSize];
        new Random(3232).NextBytes(random);
        var baseline = PatchSites.Write(random, PatchMode.Original);

        var patched = PatchSites.Write((byte[])baseline.Clone(), mode);
        var reset = PatchSites.Write(patched[..PatchSites.OriginalSize], PatchMode.Original);

        Assert.NotEqual(baseline, patched);
        Assert.Equal(baseline, reset);
    }
}
