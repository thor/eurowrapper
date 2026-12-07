using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  The map drawn with a stereographic projection centred on the .dcenter point (docs/EuroScope.md,
  "EuroWrapper's stereographic projection"). CEuroScopeCoord::GetAsChxCoord (0x440700) and
  LoadFromScreenCoord (0x440940) are the only functions that turn positions into the map plane
  and back; each starts with a jmp to caves/Stereographic.asm, kept in .esrsz (PatchSection) at
  +0x800. The 5-byte jumps stay clear of the relocated operands further into both functions, and
  the caves reach everything relative to their own code, so the patch is ASLR-safe.
  plugin/src/ExeProjection.cpp recognises these jumps to frame views in the same plane.

  The centre follows a drag: its release, before the redraw, jumps to a cave that runs .dcenter's
  sequence on the view's centre and keeps the view's size. followDrag does the same while the map
  is dragged, at most every 100 ms, timed in the last dword of .data's last page (0x5CFFFC), mapped
  but past .data's VirtualSize; only FollowDragPatch hooks it. The replaced instructions aren't
  relocated.

  Lines along parallels: EuroScope's 21 `call [CChxLine::AddCoord]` as it builds the map become
  `call curveAddCoord`, which adds points along the parallel between two points on it. Those calls'
  operands were relocated, so the patch also turns their .reloc entries into padding (type 0).
*/
internal static class StereographicPatch
{
    public const int SectionOffset = 0x800;

    // caves/Stereographic.asm as `mise run caves` prints it.
    private const int ToPlane = 0x000, FromPlane = 0x0B0, FollowRelease = 0x260, CurveAddCoord = 0x351;
    /// <summary>followDrag, which <see cref="FollowDragPatch"/> hooks.</summary>
    public const int FollowDrag = 0x1D8;
    private static readonly byte[] SectionCode = Hex(
        "8B44240433D2891089500489500889500C807910000F8492000000558BEC83EC30E8000000005ADD4108DC8A7A010000D9FBDD5DF0DD5DF8DD01DCA28A20E3FFDC8A7A010000D9FBDD5DE0DD5DE8DD829220E3FFDC8A7A010000D9FBDD5DD0DD5DD8DD45F0DC4DE0DD45D8DC4DF8DD45D0D8CADEC1D9E8DEC1DD828A010000DBF1DAC1DDD9DCBA82010000D9C9DC4DD8DD45D0DC4DF8DEE1D8C98B4508DD5808DD45F0DC4DE8DEC9DD188BE55DC20400" +
        "558BEC83EC30E8000000005A8B4508DD00D8C8DD4008D8C8DEC1D9FADD820D010000DFF17218DDD8DD82F51FE3FFDD19DD82FD1FE3FFDD5908E9A4000000DD55F8DD82ED000000D9F3D8C0D9FBDD5DF0DD5DE8DD82FD1FE3FFDC8AE5000000D9FBDD5DE0DD5DD8DD45F0DC4DD8DD4008DC4DE8DC4DE0DC75F8DEC1D9C0D8C8D9E8DEE1D9EEDBF1DAC1DDD9D9FAD9F3DCB2E5000000DD5908DD00DC4DE8DD45F8DC4DE0DC4DF0DD4008DC4DD8DC4DE8DEE9D9F3DCB2E5000000DC82F51FE3FFDD82FD000000D9C9D9F5DFE0F6C40475F7DDD9DD8205010000DFF175047A02D9E0DD19C64110018B45088BE55DC2040090" +
        "399D52A246DF913FD985BD587EDBBA4040FAB8DF1C1D8F3F000000000080764000000000008066C011EA2D819997713D000000000000E03F" +
        "8BC70FAFC08BCE0FAFC903C13D00010000727053E8000000005B81EBF1010000A10800FE7F2B83FC27E4FF3D40420F0072508BB55CFFFFFFE8690000008BBD54FFFFFF8B8544FFFFFF894720DB8544FFFFFFDD5F108B8548FFFFFF894724DB8548FFFFFFDD5F188D4710508D8E08020000FF931019DDFFA10800FE7F8983FC27E4FF5BE9C958CBFF" +
        "53E8000000005B81EB66020000E80C0000005B0F1046706A00E93968CBFF" +
        "8B83F4A1E3FF85C00F84C400000083EC48DD4670DC8680000000DC8BD0010000DD5C2418DD4678DC8688000000DC8BD0010000DD5C2420DD8680000000DC6670DC8BD0010000DD542438D9E0DD5C2428DD8688000000DC6678DC8BD0010000DD542440D9E0DD5C24308D442418508D4C2404E84B2ECBFF8D8BA866E3FFE890A3CDFF8BCCE86933CBFF8B8BF4A1E3FF81C14C030000E8084DC9FF8B8BF4A1E3FF81C1BC030000E89763D3FF6A008D8BA866E3FFE8DA9BCDFF8D8BA866E3FFE8EF8ACDFF8D442428508BCE8B06FF500883C448C3" +
        "558BEC53565781EC840000008BF1E8000000005B81EB64030000837D18FF0F85FE0000008B86D400000085C00F8EF0000000C1E0040386D000000083E810508D4DC0E818FDFFFF8D4508508D4DA8E80CFDFFFFDD45C8DC65B0D9E1DD8398040000DFF1DDD80F82B7000000DD83B8010000DD45A8DC65C0D9F5DFE0F6C40475F7DDD9DD9578FFFFFFD9E1DC8BA0010000DD45C8DC8BA0010000D9FBDEC9D9E1DC8BA0040000D9FADEC9DD83A8040000DBF1DBC1DDD9DC83D0010000DB9D74FFFFFF83BD74FFFFFF027C58BF0100000089BD70FFFFFFDB8570FFFFFFDAB574FFFFFFDC8D78FFFFFFDC45C0DD5D90DD45C8DD5D98C645A0018D4580508D4D90E8ACFBFFFF6AFFFF758CFF7588FF7584FF75808BCEFF936419DDFF473BBD74FFFFFF7CADFF7518FF7514FF7510FF750CFF75088BCEFF936419DDFF8D65F45F5E5B5DC214008D6424008DEDB5A0F7C6B03E911054B57AFBF440000000000000A040");

    // EuroScope's `call [CChxLine::AddCoord]` as it builds the map's lines (in 0x422820, 0x4C3EC0,
    // 0x4C4250, 0x4C4700, 0x4C4C60, 0x4EF160), each with the .reloc entry (IMAGE_REL_BASED_HIGHLOW)
    // for its operand: file offsets, and the entry as the original has it.
    private static readonly (int Call, int Relocation, ushort Entry)[] AddCoordCalls =
    [
        (0x21D48, 0x35C208, 0x394A), (0x21E96, 0x35C20E, 0x3A98), (0x21EF2, 0x35C210, 0x3AF4), (0x2206A, 0x35C216, 0x3C6C),
        (0x220C7, 0x35C218, 0x3CC9), (0xC33E5, 0x365FFA, 0x3FE7), (0xC3442, 0x366004, 0x3044), (0xC375D, 0x36602E, 0x335F),
        (0xC3B9E, 0x366072, 0x37A0), (0xC3BDA, 0x366074, 0x37DC), (0xC418E, 0x3660C0, 0x3D90), (0xC41B6, 0x3660C2, 0x3DB8),
        (0xC4519, 0x366108, 0x311B), (0xC456D, 0x36610A, 0x316F), (0xC494F, 0x36614C, 0x3551), (0xC49A3, 0x36614E, 0x35A5),
        (0xC4ADF, 0x36615E, 0x36E1), (0xC4B43, 0x366162, 0x3745), (0xC4E5F, 0x36619A, 0x3A61), (0xC4EB3, 0x36619C, 0x3AB5),
        (0xEE674, 0x368B44, 0x3276),
    ];

    public static readonly Patch Patch = new(Patches.Stereographic,
    [
        new("GetAsChxCoord -> stereographic", 0x3FB00, Hex("558BEC8079"), JumpToCave(0x3FB00, SectionOffset, ToPlane)),
        new("LoadFromScreenCoord -> stereographic", 0x3FD40, Hex("558BEC8B45"), JumpToCave(0x3FD40, SectionOffset, FromPlane)),
        new("Drag released: centre follows the view", 0x436B1, Hex("0F1046706A00"), [.. JumpToCave(0x436B1, SectionOffset, FollowRelease), 0x90]),
        .. AddCoordCalls.SelectMany(c => new Site[]
        {
            new($"AddCoord call at 0x{c.Call + TextFileToVa:X} -> curveAddCoord", c.Call, Hex("FF1564F15500"), [.. CallToCave(c.Call, SectionOffset, CurveAddCoord), 0x90]),
            // The call's operand was the IAT slot's address, which the loader relocates; a rel32 must not be.
            new($"AddCoord call at 0x{c.Call + TextFileToVa:X}: its base relocation off", c.Relocation,
                BitConverter.GetBytes(c.Entry), BitConverter.GetBytes((ushort)(c.Entry & 0x0FFF))),
        }),
    ], SectionOffset, SectionCode);
}
