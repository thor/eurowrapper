using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  The stereographic centre follows the view while the map is dragged (docs/EuroScope.md, "The
  centre follows a drag"): the drag's mouse move, after it has shifted the bitmap, jumps to
  followDrag in StereographicPatch's code, which re-centres at most every 100 ms. Without this
  patch that code is never reached and the centre moves only on release. Its own section range is
  empty, right after StereographicPatch's. The replaced `jmp` isn't relocated.
*/
internal static class FollowDragPatch
{
    public static readonly Patch Patch = new(Patches.FollowDrag,
    [
        new("Drag: centre follows the view", 0x41FE7, Hex("E93D070000"),
            JumpToCave(0x41FE7, StereographicPatch.SectionOffset, StereographicPatch.FollowDrag)),
    ], StereographicPatch.Patch.SectionEnd, [], Requires: Patches.Stereographic);
}
