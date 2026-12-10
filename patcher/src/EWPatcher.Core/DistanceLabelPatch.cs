using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  The distance tool's heading labels turned with their line on screen (docs/euroscope/stereographic.md,
  "Lines drawn outside the cache"): EuroScope turns them by the true heading, as if north were straight
  up, which the stereographic map's leaning north puts off the line. The label's `divsd xmm1, xmm6;
  subsd xmm0, xmm1` (0x434643) becomes `call labelAngle` + 3 nops into caves/DistanceLabel.asm, in its
  own range of .esrsz (+0x540). Part of the Stereographic patch: it applies with it. No branch lands in
  the replaced bytes, and none of them is relocated.
*/
internal static class DistanceLabelPatch
{
    public const int SectionOffset = 0x540;

    // caves/DistanceLabel.asm as `mise run caves` prints it.
    private const int LabelAngle = 0x000;
    private static readonly byte[] SectionCode = Hex(
        "50528B46402B46388B56442B563C500BC2587424F7DA5250DB0424DB442404D9F3E80000000058DC7022DD1C24F20F10042483C4085A58C3F20F5ECEF20F5CC15A58C3EB03CCCCCC399D52A246DF913F");

    public static readonly Patch Patch = new(Patches.Stereographic,
    [
        new("Distance tool's labels: turned with the line on screen", 0x33A43, Hex("F20F5ECEF20F5CC1"),
            [.. CallToCave(0x33A43, SectionOffset, LabelAngle), 0x90, 0x90, 0x90]),
    ], SectionOffset, SectionCode);
}
