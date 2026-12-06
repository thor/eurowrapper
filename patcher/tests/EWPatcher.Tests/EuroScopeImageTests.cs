using EWPatcher.Core;

namespace EWPatcher.Tests;

public class EuroScopeImageTests
{
    [Fact]
    public void OriginalIsDetectedAsOriginal() =>
        Assert.Equal(ImageState.Original, EuroScopeImage.Detect(RealImage.Require()));

    [Theory]
    [InlineData(PatchMode.Original)]
    [InlineData(PatchMode.Borderless)]
    [InlineData(PatchMode.Framed)]
    public void EachModeIsDetectedAndUndone(PatchMode mode)
    {
        var original = RealImage.Require();
        var patched = EuroScopeImage.Apply(original, mode);

        Assert.Equal(EuroScopeImage.ToState(mode), EuroScopeImage.Detect(patched));
        Assert.Equal(original, EuroScopeImage.ToOriginal(patched));
    }

    [Fact]
    public void ModesSwitchWithoutPassingThroughOriginal()
    {
        var original = RealImage.Require();
        var framed = EuroScopeImage.Apply(EuroScopeImage.ToOriginal(EuroScopeImage.Apply(original, PatchMode.Borderless))!, PatchMode.Framed);
        Assert.Equal(EuroScopeImage.Apply(original, PatchMode.Framed), framed);
    }

    [Fact]
    public void PartlyPatchedFileIsModified()
    {
        var bytes = EuroScopeImage.Apply(RealImage.Require(), PatchMode.Borderless);
        var site = PatchSites.All.Single(s => s.Name == "Preset uses client width");
        site.Original.CopyTo(bytes, site.Offset);

        Assert.Equal(ImageState.Modified, EuroScopeImage.Detect(bytes));
        Assert.NotNull(EuroScopeImage.ToOriginal(bytes));
    }

    [Fact]
    public void ChangeOutsideThePatchSitesIsUnsupported()
    {
        var bytes = EuroScopeImage.Apply(RealImage.Require(), PatchMode.Borderless);
        bytes[0x1000] ^= 0xFF;

        Assert.Equal(ImageState.Unsupported, EuroScopeImage.Detect(bytes));
        Assert.Null(EuroScopeImage.ToOriginal(bytes));
    }

    [Fact]
    public void ArbitraryBytesAreUnsupported() =>
        Assert.Equal(ImageState.Unsupported, EuroScopeImage.Detect(new byte[1234]));

    [Fact]
    public void ApplyRefusesAnythingButTheOriginal() =>
        Assert.Throws<ArgumentException>(() => EuroScopeImage.Apply(new byte[PatchSites.OriginalSize], PatchMode.Borderless));
}
