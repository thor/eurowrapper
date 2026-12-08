using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  A status line (command row, chat lines, handler tabs) the EW plug-in can hide per window, on top
  of BorderlessPatch; docs/euroscope/status-line.md has the analysis and the live test.
    1. A mode dword at 0x5CFE20, past .data's VirtualSize, which grows to claim it: 0 or 1 shows the
       status line, 2 hides the command row, 3 hides all of it. It starts at 0, so EuroScope looks
       unpatched until a plug-in asks.
    2. A WindowProc entry at .esrsz+0x3A0: the vtable slot BorderlessPatch points at its pre-hook
       (+0x000) points here instead (the loader relocates it). Private message 0xBE57 stores wParam
       as the mode and returns 0x5745 ("EW"); every other message goes on to the pre-hook, which is
       why this patch requires Borderless.
    3. Hooks calling caves at .esrsz+0x2F0..0x3A0: OnSize (0x449089) moves the command row below the
       client area, so the edit keeps the focus and every key, and the radar takes its height; the
       chat lines (0x43DAB0) and the handler tabs (0x435826) are skipped in mode 3.
  The caves reach the mode and the pre-hook relative to their own code, so the patch is ASLR-safe;
  they were assembled with keystone at these VAs (.esrsz = 0x78D000) and must stay at them.
*/
internal static class HideableStatusLinePatch
{
    private const int SectionOffset = 0x2F0;

    // getMode at +0x2F0, OnSize cave at +0x310, chat cave at +0x340, tabs cave at +0x370, the
    // WindowProc entry at +0x3A0; +0x3FC is the mode the caves fall back to while the dword is 0
    // (left 0: shown).
    private static readonly byte[] SectionCode = WithCaves(0x400 - SectionOffset,
        (0x2F0, "52E8000000005A8B822A2BE4FF85C075070FB682060100005AC3"),
        (0x310, "E8DBFFFFFF83F802720C8B45F82B45F04001C70145D48B45F08D8B68010000C3"),
        (0x340, "50E8AAFFFFFF83F8035875148B8DACFEFFFF528B57048991D00300005A31C9C380B8B000000000C3"),
        (0x370, "50E87AFFFFFF83F803587508810424D4020000C380B84001000000C3"),
        (0x3A0, "817C240457BE00000F8552FCFFFFE8000000005A8B44240889826D2AE4FFB845570000C20C00"));

    public static readonly Patch Patch = new(Patches.HideableStatusLine,
    [
        new("vtable WindowProc", 0x17A110, Hex("3AC05300"), Hex("A0D37800")),
        new(".data VirtualSize", 0x268, Hex("205E0100"), Hex("245E0100")),
        new("OnSize -> command row cave", 0x48489, Hex("8B45F08D8B68010000"), Hex("E88242340090909090")),
        new("Chat lines -> cave", 0x3CEB0, Hex("80B8B0000000000F84D8190000"), Hex("E88BF834000F84DA1900009090")),
        new("Handler tabs -> cave", 0x34C26, Hex("80B840010000000F8493000000"), Hex("E8457B35000F84950000009090")),
    ], SectionOffset, SectionCode, Requires: Patches.Borderless);

    /// <param name="caves">Each cave at its offset in .esrsz.</param>
    private static byte[] WithCaves(int size, params (int Offset, string Hex)[] caves)
    {
        var code = new byte[size];
        foreach (var (offset, hex) in caves) Hex(hex).CopyTo(code, offset - SectionOffset);
        return code;
    }
}
