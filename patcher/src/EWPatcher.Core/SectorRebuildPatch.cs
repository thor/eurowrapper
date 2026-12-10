using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  Sector polygons that stay correct after a re-centre (docs/euroscope/stereographic.md, "Lines along
  parallels"). CAirspaceSectors::RebuildChxElements (0x422820) and
  CSectorFileRadarSection::RebuildChxElements (0x4C3EC0) refill each sector polygon by index, which
  assumes one point per position; curveAddCoord adds points, so later rebuilds left stale points
  behind. The first 6 bytes of each (push ebp; mov ebp, esp; sub esp, 4Ch) become a jmp into
  caves/SectorRebuild.asm (.esrsz + 0x590), which empties those polygons, runs the 6 bytes and jumps
  back. Part of the Stereographic patch: it applies with it. No branch lands inside the replaced
  bytes (both are function entries), and none of them is relocated.
*/
internal static class SectorRebuildPatch
{
    public const int SectionOffset = 0x590;

    // caves/SectorRebuild.asm as `mise run caves` prints it.
    private const int RebuildSectors = 0x000, RebuildRadar = 0x030;
    private static readonly byte[] SectionCode = Hex(
        "6A2458BAEC000000E83B000000B038BA1C020000E82F000000B04CBAF4000000E823000000558BEC83EC4CE96652C9FF6A2458BAF4000000E80B000000558BEC83EC4CE9EE68D3FF56578B34018B7C01044F78098B04BE83241000EBF45F5E33C0C3");

    public static readonly Patch Patch = new(Patches.Stereographic,
    [
        new("Airspace sectors rebuilt: polygons emptied first", 0x21C20, Hex("558BEC83EC4C"),
            [.. JumpToCave(0x21C20, SectionOffset, RebuildSectors), 0x90]),
        new("Sector file regions rebuilt: polygons emptied first", 0xC32C0, Hex("558BEC83EC4C"),
            [.. JumpToCave(0xC32C0, SectionOffset, RebuildRadar), 0x90]),
    ], SectionOffset, SectionCode);
}