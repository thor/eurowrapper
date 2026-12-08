using EWPatcher.Core;

namespace EWPatcher.Tests;

public class EuroScopeImageTests
{
    [Fact]
    public void OriginalIsDetectedAsUnpatched() =>
        Assert.Equal(ImageState.With(Patches.None), EuroScopeImage.Detect(RealImage.Require()));

    [Theory]
    [MemberData(nameof(PatchSitesTests.AllCombinations), MemberType = typeof(PatchSitesTests))]
    public void EachCombinationIsDetectedAndUndone(Patches patches)
    {
        var original = RealImage.Require();
        var patched = EuroScopeImage.Apply(original, patches);

        Assert.Equal(ImageState.With(patches), EuroScopeImage.Detect(patched));
        Assert.Equal(original, EuroScopeImage.ToOriginal(patched));
    }

    [Fact]
    public void FileFromTheRetiredFramedModeIsRepairable()
    {
        // Framed was Borderless with a captioned dialog style and the vtable left alone.
        var original = RealImage.Require();
        var framed = EuroScopeImage.Apply(original, Patches.Borderless);
        Convert.FromHexString("4000CF80").CopyTo(framed, 0x357CF4);
        Convert.FromHexString("3AC05300").CopyTo(framed, 0x17A110);

        Assert.Equal(ImageState.Modified, EuroScopeImage.Detect(framed));
        Assert.Equal(original, EuroScopeImage.ToOriginal(framed));
    }

    [Fact]
    public void FileFromTheEarlierBorderlessPatchIsRepairable()
    {
        // Before the WM_NCACTIVATE redraw lock the section was 0x200 bytes and the pre-hook passed
        // WM_NCACTIVATE straight on to the WindowProc hook.
        var original = RealImage.Require();
        var earlier = EuroScopeImage.Apply(original, Patches.Borderless)[..(PatchSites.OriginalSize + 0x200)];
        Convert.FromHexString("2E657372737A00000002000000D03800000200000098370000000000000000000000000020000060").CopyTo(earlier, 0x2D8);
        Convert.FromHexString("E9191DDDFF").CopyTo(earlier, PatchSites.OriginalSize + 0x12);

        Assert.Equal(ImageState.Modified, EuroScopeImage.Detect(earlier));
        Assert.Equal(original, EuroScopeImage.ToOriginal(earlier));
    }

    [Fact]
    public void StatusLineComesOffWithoutTouchingBorderless()
    {
        var original = RealImage.Require();
        var hideable = EuroScopeImage.Apply(original, Patches.Borderless | Patches.HideableStatusLine);
        var borderless = EuroScopeImage.Apply(EuroScopeImage.ToOriginal(hideable)!, Patches.Borderless);

        Assert.Equal(EuroScopeImage.Apply(original, Patches.Borderless), borderless);
        Assert.Equal(hideable.Length, borderless.Length);
    }

    [Fact]
    public void ApplyRefusesAStatusLineWithoutBorderless() =>
        Assert.Throws<ArgumentException>(() => EuroScopeImage.Apply(RealImage.Require(), Patches.HideableStatusLine));

    [Fact]
    public void PartlyPatchedFileIsModified()
    {
        var bytes = EuroScopeImage.Apply(RealImage.Require(), Patches.Borderless);
        var site = BorderlessPatch.Patch.Sites.Single(s => s.Name == "Preset uses client width");
        site.Original.CopyTo(bytes, site.Offset);

        Assert.Equal(ImageState.Modified, EuroScopeImage.Detect(bytes));
        Assert.NotNull(EuroScopeImage.ToOriginal(bytes));
    }

    [Fact]
    public void ChangeOutsideThePatchSitesIsUnsupported()
    {
        var bytes = EuroScopeImage.Apply(RealImage.Require(), Patches.Borderless);
        bytes[0x1000] ^= 0xFF;

        Assert.Equal(ImageState.Unsupported, EuroScopeImage.Detect(bytes));
        Assert.Null(EuroScopeImage.ToOriginal(bytes));
    }

    [Fact]
    public void ArbitraryBytesAreUnsupported() =>
        Assert.Equal(ImageState.Unsupported, EuroScopeImage.Detect(new byte[1234]));

    [Fact]
    public void ApplyRefusesAnythingButTheOriginal() =>
        Assert.Throws<ArgumentException>(() => EuroScopeImage.Apply(new byte[PatchSites.OriginalSize], Patches.Borderless));
}
