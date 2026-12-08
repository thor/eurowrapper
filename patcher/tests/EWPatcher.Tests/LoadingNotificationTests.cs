using EWPatcher.Core;

namespace EWPatcher.Tests;

public class LoadingNotificationTests
{
    [Fact]
    public void HooksCallTheirCaves()
    {
        var bytes = PatchSites.Write(new byte[PatchSites.OriginalSize], Patches.LoadingNotification);
        // createNotification, restoreIfShown, showAfterPlacing, paintText in caves/LoadingNotification.asm.
        foreach (var (offset, cave) in new[] { (0x446FF, 0x600), (0x3BA28, 0x713), (0x44DDE, 0x730), (0x103E65, 0x75D) })
        {
            Assert.Equal(0xE8, bytes[offset]);
            Assert.Equal(PatchSection.Va + cave, offset + Patch.TextFileToVa + 5 + BitConverter.ToInt32(bytes, offset + 1));
            Assert.NotEqual(0, bytes[PatchSection.FileOffset + cave]);
        }
    }

    [Fact]
    public void CavesCallEuroScopeWhereItIsAtAnyBase()
    {
        // rel32 from .esrsz to .text: restoreIfShown tail-calls CWnd::ShowWindow; showAfterPlacing
        // calls MoveScreenToNewPosition and the module-state thunk.
        var code = LoadingNotificationPatch.Patch.SectionCode;
        foreach (var (at, target) in new[] { (0x128, 0x53C310), (0x130, 0x43C5B0), (0x135, 0x53C1D8) })
            Assert.Equal(target, PatchSection.Va + 0x600 + at + 5 + BitConverter.ToInt32(code, at + 1));
    }
}
