using System.Diagnostics;
using EWPatcher.Core;

namespace EWPatcher.Tests;

/// <summary>
/// Runs the projection code of a patched copy in a 32-bit process: the plug-in's test program loads
/// the copy as an image and compares both functions with the plug-in's own projection, which frames
/// views in the same plane. Needs the plug-in's tests built (`mise run test:plugin`).
/// </summary>
public class StereographicCaveTests
{
    [Theory]
    [InlineData(Patches.Stereographic, "stereographic")]
    [InlineData(Patches.All, "stereographic")]
    [InlineData(Patches.Borderless, "flat")]
    [InlineData(Patches.None, "flat")]
    public async Task ProjectionMatchesThePlugin(Patches patches, string kind)
    {
        var original = RealImage.Require();
        var runner = PluginTests();
        Assert.SkipWhen(runner is null, "Needs toolbar/plugin/bin/EWPluginTests.exe: run `mise run test:plugin` first.");

        using var temp = new TempFolder();
        var exe = temp.File("EuroScope.exe");
        File.WriteAllBytes(exe, EuroScopeImage.Apply(original, patches));

        var start = new ProcessStartInfo(runner!) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "--exe", exe, kind }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var cancel = TestContext.Current.CancellationToken;
        var output = process.StandardOutput.ReadToEndAsync(cancel);
        var errors = process.StandardError.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);

        Assert.True(process.ExitCode == 0, $"{await output}{await errors}");
    }

    [Fact]
    public void HooksJumpToTheirCaves()
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic | Patches.FollowDrag);
        // toPlane, fromPlane, followRelease, magneticOutHook, magneticBackHook in caves/Stereographic.asm, and followDrag from FollowDrag.
        foreach (var (offset, cave) in new[] { (0x3FB00, 0x800), (0x3FD40, 0x8B0), (0x436B1, 0xA60), (0x33A9E, 0xCB0), (0x33AC1, 0xCF0), (0x41FE7, 0x9D8) })
        {
            Assert.Equal(0xE9, bytes[offset]);
            Assert.Equal(PatchSection.Va + cave, offset + Patch.TextFileToVa + 5 + BitConverter.ToInt32(bytes, offset + 1));
        }
    }

    [Fact]
    public void AddCoordCallsGoToTheCurvingCave()
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic);
        foreach (var site in StereographicPatch.Patch.Sites.Where(s => s.Name.EndsWith("-> curveAddCoord", StringComparison.Ordinal)))
        {
            Assert.Equal(0xE8, bytes[site.Offset]);
            Assert.Equal(PatchSection.Va + 0xB51, site.Offset + Patch.TextFileToVa + 5 + BitConverter.ToInt32(bytes, site.Offset + 1));
            Assert.Equal(0x90, bytes[site.Offset + 5]);
        }
    }
    [Fact]
    public void MagneticSitesCallTheirStubs()
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic);
        // The stubs in caves/Magnetic.asm, by site, at .esrsz + 0x400.
        var stubs = new[] { 0x85, 0x93, 0x9E, 0xAE, 0xC3, 0xB2, 0xDC, 0xE7, 0xB6, 0xF2, 0xCA };
        Assert.Equal(stubs.Length, MagneticPatch.Patch.Sites.Count);
        foreach (var (site, stub) in MagneticPatch.Patch.Sites.Zip(stubs))
        {
            Assert.Equal(0xE8, bytes[site.Offset]);
            Assert.Equal(PatchSection.Va + 0x400 + stub, site.Offset + Patch.TextFileToVa + 5 + BitConverter.ToInt32(bytes, site.Offset + 1));
            Assert.Equal([0x90, 0x90, 0x90], bytes[(site.Offset + 5)..(site.Offset + 8)]);
        }
    }

    [Fact]
    public void MagneticStubsCallStereographicsCorrection()
    {
        // correction's call to magneticCorrection, at .esrsz + 0x800 + 0x5A1.
        var code = MagneticPatch.Patch.SectionCode;
        Assert.Equal(0xE8, code[0x49]);
        Assert.Equal(PatchSection.Va + 0xDA1, PatchSection.Va + 0x400 + 0x49 + 5 + BitConverter.ToInt32(code, 0x4A));
    }

    [Fact]
    public void DistanceLabelCallsItsCaveOnlyWithStereographic()
    {
        // The label's angle (0x434643, file offset 0x33A43) calls labelAngle at .esrsz + 0x540.
        var with = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic);
        Assert.Equal(0xE8, with[0x33A43]);
        Assert.Equal(PatchSection.Va + 0x540, 0x434643 + 5 + BitConverter.ToInt32(with, 0x33A44));
        Assert.Equal([0x90, 0x90, 0x90], with[0x33A48..0x33A4B]);
        Assert.True(DistanceLabelPatch.Patch.SectionEnd <= 0x600, "stays clear of LoadingNotification's range");

        var without = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Borderless);
        Assert.Equal(Convert.FromHexString("F20F5ECEF20F5CC1"), without.AsSpan(0x33A43, 8).ToArray());
    }

    [Fact]
    public void RebuildsEmptyTheirPolygonsFirst()
    {
        // Each rebuild's entry (0x422820, 0x4C3EC0) jumps to its cave at .esrsz + 0x590, which jumps
        // back after the 6 bytes it replaced.
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic);
        var code = SectorRebuildPatch.Patch.SectionCode;
        foreach (var (offset, entry, back, jumpBack) in new[] { (0x21C20, 0x000, 0x422826, 0x63), (0xC32C0, 0x029, 0x4C3EC6, 0x40) })
        {
            Assert.Equal(0xE9, bytes[offset]);
            Assert.Equal(PatchSection.Va + 0x590 + entry, offset + Patch.TextFileToVa + 5 + BitConverter.ToInt32(bytes, offset + 1));
            Assert.Equal(0x90, bytes[offset + 5]);
            Assert.Equal(0xE9, code[jumpBack]);
            Assert.Equal(back, PatchSection.Va + 0x590 + jumpBack + 5 + BitConverter.ToInt32(code, jumpBack + 1));
        }
        Assert.True(SectorRebuildPatch.Patch.SectionEnd <= 0x600, "stays clear of LoadingNotification's range");
    }

    [Fact]
    public void PolygonsInDegreesKeepEuroScopesAddCoord()
    {
        // These three fill polygons with longitude and latitude, not plane coordinates.
        var bytes = EuroScopeImage.Apply(RealImage.Require(), Patches.Stereographic);
        foreach (var offset in new[] { 0x21EF2, 0x220C7, 0xC3442 })
            Assert.Equal(Convert.FromHexString("FF1564F15500"), bytes.AsSpan(offset, 6).ToArray());
    }

    [Fact]
    public void FollowDragRebasesTheDragWhereTheMapIsRedrawn()
    {
        // EuroScope's DrawSpecialElementsOnBitmapBeforeMap override (0x43BDE0, file offset 0x3B1E0)
        // jumps to rebaseDrag at .esrsz + 0x500, which jumps back after the 6 bytes it replaced.
        var with = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic | Patches.FollowDrag);
        Assert.Equal(0xE9, with[0x3B1E0]);
        Assert.Equal(PatchSection.Va + 0x500, 0x43BDE0 + 5 + BitConverter.ToInt32(with, 0x3B1E1));
        var code = FollowDragPatch.Patch.SectionCode;
        var back = code.Length - 5;
        Assert.Equal(0xE9, code[back]);
        Assert.Equal(0x43BDE6, PatchSection.Va + 0x500 + back + 5 + BitConverter.ToInt32(code, back + 1));

        var without = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic);
        Assert.Equal(Convert.FromHexString("558BEC83EC58"), without.AsSpan(0x3B1E0, 6).ToArray());
    }

    [Fact]
    public void WithoutFollowDragTheDragIsUntouched()
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.Stereographic);
        Assert.Equal(Convert.FromHexString("E93D070000"), bytes.AsSpan(0x41FE7, 5).ToArray());
    }

    [Fact]
    public void FollowingCavesBranchToEuroScopeWhereItIsAtAnyBase()
    {
        // rel32 from .esrsz to .text: back into the mouse move and the release, then .dcenter's sequence.
        var code = StereographicPatch.Patch.SectionCode;
        foreach (var (at, target) in new[]
                 {
                     (0x25B, 0x443329), (0x279, 0x4442B7), (0x2FB, 0x467E90), (0x302, 0x440E70),
                     (0x313, 0x422820), (0x324, 0x4C3EC0), (0x331, 0x467710), (0x33C, 0x466630),
                     (0x564, 0x4346C6), (0x59C, 0x4346A6), (0x5F0, 0x440480),
                 })
            Assert.Equal(target, PatchSection.Va + 0x800 + at + 5 + BitConverter.ToInt32(code, at + 1));
    }

    private static string? PluginTests()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "toolbar", "plugin", "bin", "EWPluginTests.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
