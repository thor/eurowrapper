using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  The stereographic centre follows the view while the map is dragged (docs/EuroScope.md, "The
  centre follows a drag"): the drag's mouse move, after it has shifted the bitmap, jumps to
  followDrag in StereographicPatch's code, which re-centres at most every 100 ms. Without this
  patch that code is never reached and the centre moves only on release.

  Each re-centre redraws the map during the drag, which left the bitmap's offset behind and drew the
  map that far from aircraft and plug-in drawings. caves/FollowDrag.asm's rebaseDrag, in .esrsz
  (PatchSection) at +0x500, runs where EuroScope's view starts a new bitmap and moves the drag onto
  it. None of the replaced bytes is relocated.
*/
internal static class FollowDragPatch
{
    private const int SectionOffset = 0x500;

    // caves/FollowDrag.asm as `mise run caves` prints it.
    private const int RebaseDrag = 0x000;
    private static readonly byte[] SectionCode = Hex(
        "E8000000005A83BA3724E3FF0575258B413085C0741E5133C9878804010000018A1324E3FF33C9878808010000018A1724E3FF59558BEC83EC58E9A7E8CAFF");

    public static readonly Patch Patch = new(Patches.FollowDrag,
    [
        new("Drag: centre follows the view", 0x41FE7, Hex("E93D070000"),
            JumpToCave(0x41FE7, StereographicPatch.SectionOffset, StereographicPatch.FollowDrag)),
        // EuroScope's CChxView::DrawSpecialElementsOnBitmapBeforeMap override (0x43BDE0): push ebp,
        // mov ebp, esp, sub esp, 58h.
        new("Map redrawn: the drag goes on from the new bitmap", 0x3B1E0, Hex("558BEC83EC58"),
            [.. JumpToCave(0x3B1E0, SectionOffset, RebaseDrag), 0x90]),
    ], SectionOffset, SectionCode, Requires: Patches.Stereographic);
}
