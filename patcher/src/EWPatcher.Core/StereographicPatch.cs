using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  The map drawn with a stereographic projection centred on the .dcenter point (docs/EuroScope.md,
  "EuroWrapper's stereographic projection"). CEuroScopeCoord::GetAsChxCoord (0x440700) and
  LoadFromScreenCoord (0x440940) are the only functions that turn positions into the map plane
  and back; each starts with a jmp to caves/Stereographic.asm, kept in .esrsz (PatchSection) at
  +0x400. The 5-byte jumps stay clear of the relocated operands further into both functions, and
  the caves reach everything relative to their own code, so the patch is ASLR-safe.
  plugin/src/ExeProjection.cpp recognises these jumps to frame views in the same plane.
*/
internal static class StereographicPatch
{
    private const int SectionOffset = 0x400;
    private const int TextFileToVa = 0x400C00;

    // caves/Stereographic.asm as `mise run caves` prints it: toPlane at +0x00, fromPlane at +0xB0.
    private static readonly byte[] SectionCode = Hex(
        "8B44240433D2891089500489500889500C807910000F8492000000558BEC83EC30E8000000005ADD4108DC8A7A010000D9FBDD5DF0DD5DF8DD01DCA28A24E3FFDC8A7A010000D9FBDD5DE0DD5DE8DD829224E3FFDC8A7A010000D9FBDD5DD0DD5DD8DD45F0DC4DE0DD45D8DC4DF8DD45D0D8CADEC1D9E8DEC1DD828A010000DBF1DAC1DDD9DCBA82010000D9C9DC4DD8DD45D0DC4DF8DEE1D8C98B4508DD5808DD45F0DC4DE8DEC9DD188BE55DC20400" +
        "558BEC83EC30E8000000005A8B4508DD00D8C8DD4008D8C8DEC1D9FADD820D010000DFF17218DDD8DD82F523E3FFDD19DD82FD23E3FFDD5908E9A4000000DD55F8DD82ED000000D9F3D8C0D9FBDD5DF0DD5DE8DD82FD23E3FFDC8AE5000000D9FBDD5DE0DD5DD8DD45F0DC4DD8DD4008DC4DE8DC4DE0DC75F8DEC1D9C0D8C8D9E8DEE1D9EEDBF1DAC1DDD9D9FAD9F3DCB2E5000000DD5908DD00DC4DE8DD45F8DC4DE0DC4DF0DD4008DC4DD8DC4DE8DEE9D9F3DCB2E5000000DC82F523E3FFDD82FD000000D9C9D9F5DFE0F6C40475F7DDD9DD8205010000DFF175047A02D9E0DD19C64110018B45088BE55DC20400" +
        "90399D52A246DF913FD985BD587EDBBA4040FAB8DF1C1D8F3F000000000080764000000000008066C011EA2D819997713D");

    public static readonly Patch Patch = new(Patches.Stereographic,
    [
        new("GetAsChxCoord -> stereographic", 0x3FB00, Hex("558BEC8079"), JumpToCave(0x3FB00, entry: 0x00)),
        new("LoadFromScreenCoord -> stereographic", 0x3FD40, Hex("558BEC8B45"), JumpToCave(0x3FD40, entry: 0xB0)),
    ], SectionOffset, SectionCode);

    /// <summary>`jmp` from the function at file offset <paramref name="offset"/> to the cave's <paramref name="entry"/>.</summary>
    private static byte[] JumpToCave(int offset, int entry) =>
        [0xE9, .. BitConverter.GetBytes(PatchSection.Va + SectionOffset + entry - (offset + TextFileToVa + 5))];
}
