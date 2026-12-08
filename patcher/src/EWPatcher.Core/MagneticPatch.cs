using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  Magnetic headings by position, beyond the distance tool (docs/EuroScope.md, "Magnetic headings on
  the distance tool"): 11 of the places that read the sector file's one variation, [sector+0C0h],
  take StereographicPatch's magneticCorrection at the aircraft, the line or the window's centre
  instead. Each 8-byte instruction on [eax+0C0h] becomes `call <stub>` + 3 nops into
  caves/Magnetic.asm, kept in its own range of .esrsz (+0x400). Part of the Stereographic patch:
  it applies with it, and its code calls Stereographic's. None of the replaced bytes is relocated.
*/
internal static class MagneticPatch
{
    public const int SectionOffset = 0x400;

    // caves/Magnetic.asm as `mise run caves` prints it.
    private static readonly byte[] SectionCode = Hex(
        "608BEC81EC1802000083E4F00FAE0424E8000000005B81EB1500000083F801771D8D942400020000884210DD83B024E3FFDD1ADD83B824E3FFDD5A088BC2508B83F4A5E3FF89451C50E85309000083C4080FB645248BC881E1F00000008D8C0CA000000083E003740B487404DC29EB09DC01EB05D9EEDD5908DD190FAE0C248BE561C20400" +
        "6A118D8528FFFFFFE86EFFFFFFC36A408D4608E863FFFFFFC36A118B450805F0000000E853FFFFFFC36A00EB066A10EB026A00B801000000E83EFFFFFFC36A008B413CEB056A108B463C85C0740383C018E825FFFFFFC36A108D4110E81AFFFFFFC36A008D4118E80FFFFFFFC36A128D8270030000E801FFFFFFC3");

    private static Site Hook(string name, int offset, string original, int stub) =>
        new(name, offset, Hex(original), [.. CallToCave(offset, SectionOffset, stub), 0x90, 0x90, 0x90]);

    public static readonly Patch Patch = new(Patches.Stereographic,
    [
        Hook("Heading dragged from an aircraft: variation at the aircraft", 0x2E509, "F20F5888C0000000", 0x85),
        Hook("Line's heading to fly: variation at its start", 0x60F78, "F20F10A0C0000000", 0x93),
        Hook("Heading popup: variation at the aircraft", 0x6F70A, "F20F5888C0000000", 0x9E),
        Hook("Magnetic north up: variation at the window's centre", 0x71F39, "F20F1080C0000000", 0xAE),
        Hook("Simulator's commanded heading in tags: variation at the aircraft", 0x7ECA7, "F20F1080C0000000", 0xC3),
        Hook("Plug-ins' DirectionTo: variation at the window's centre", 0x9762E, "F20F1088C0000000", 0xB2),
        Hook("Report's magnetic heading: variation at the report", 0xA3B3E, "F20F1088C0000000", 0xDC),
        Hook("Simulator's heading tag item: variation at the aircraft", 0xA3E25, "F20F1080C0000000", 0xE7),
        Hook("Variation button: variation at the window's centre", 0xD048E, "F20F1080C0000000", 0xB6),
        Hook("Simulator's typed heading: variation at the aircraft", 0xDEE8E, "F20F5C88C0000000", 0xF2),
        Hook("Simulator's \"is on heading\": variation at the aircraft", 0xEC309, "F20F1088C0000000", 0xCA),
    ], SectionOffset, SectionCode);
}
