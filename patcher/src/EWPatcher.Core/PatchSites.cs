namespace EWPatcher.Core;

/*
  Reverse-engineering notes (EuroScope.exe 3.2.3.2, image base 0x400000):

  * The main window is MFC dialog resource 130, style WS_POPUP|DS_SETFONT. It has no sizing
    frame, so the only sizes come from the presets that MoveScreenToNewPosition (0x43C5B0)
    applies with MoveWindow.
  * CEuroScopeDlg::OnSize (0x449010) already lays out the child windows from GetClientRect.
  * The custom title bar and toolbars only learn the new width through 0x43FC30(width).

  The patch:
    1. Dialog 130 style: add WS_THICKFRAME (plus min/max box flags).
    2. OnSize (0x449173): calls a stub at 0x44DE70 (in int3 padding) that also calls
       0x43FC30(clientWidth), so the title bar and toolbars follow the window width.
    3. MoveScreenToNewPosition (0x43CAA7): uses the client width instead of the outer width.
    4. WindowProc hook at 0x55ED30 (in end-of-.text padding; .text VirtualSize extended):
       WM_NCCALCSIZE removes the top resize border (the visible strip); WM_NCHITTEST provides
       a top resize band where the dialog itself is hit.
    5. New code section ".esrsz" (512 bytes appended; NumberOfSections and SizeOfImage updated):
       - The CEuroScopeDlg vtable WindowProc slot (0x57AF10) points to a pre-hook. WM_NCACTIVATE
         gets lParam = -1, so Windows doesn't repaint the old frame (the strip) on focus changes.
         On WM_INITDIALOG it sets DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_DONOTROUND. Every
         message then goes to hook 4.
       - CEuroScopeMouseCommand::OnLButtonDown (0x441DD3), on the toolbar-hit branch: when the hit
         item is the main toolbar's (0x5C4048) stretching spacer, item id 0x1C (the empty
         title-bar area), it starts a native window move (ReleaseCapture +
         WM_NCLBUTTONDOWN/HTCAPTION), then posts WM_LBUTTONUP back to the radar window.
    All code uses relative calls or position-independent IAT access, so it is ASLR-safe.

  Framed leaves the vtable alone, so the WindowProc hooks stay unused and Windows draws its own
  frame with rounded corners.
*/
internal sealed record Site(string Name, int Offset, byte[] Original, byte[] Borderless, byte[]? Framed = null)
{
    // Framed differs from Borderless only where it says so.
    public byte[] BytesFor(PatchMode mode) => mode switch
    {
        PatchMode.Original => Original,
        PatchMode.Borderless => Borderless,
        PatchMode.Framed => Framed ?? Borderless,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}

internal static class PatchSites
{
    public const int OriginalSize = 3643392;
    public const int SectionSize = 0x200;

    // Pre-hook at +0x00, drag hook at +0x90, L"dwmapi.dll" at +0x140, "DwmSetWindowAttribute" at
    // +0x160, zero-filled to 0x200.
    private static readonly byte[] Section = Pad(Hex(
        "817C240486000000750DC744240CFFFFFFFFE9191DDDFF817C2404100100000F850B1DDDFF5589E5565389CEFF7510FF750CFF7508E8F61CDDFF50E8000000005B81EB40D038008D8340D1380050FF9328F2150085C074218D8B60D138005150FF93FCF2150085C0740F6A0189E16A04516A21FF7620FFD059585B5E5DC20C00" +
        "0000000000000000000000000000000084C00F848000000053E8000000005B81EB9ED038008B8FAC0000008D8348401C0039410C755C8B41088B40108B8FB00000008D0C49833CC81C7547FF9354F41500E802F1DAFF8B48048B49206A006A0268A1000000FF7120FF933CF415008B8D54FFFFFFC1E110668B8D50FFFFFF8B46" +
        "30516A006802020000FF7020FF9308F415005BE92350CBFFE9BE4CCBFF0000000000000000000000000000000000000000000000000000000000000000000000640077006D006100700069002E0064006C006C0000000000000000000000000044776D53657457696E646F77417474726962757465"),
        SectionSize);

    public static readonly IReadOnlyList<Site> All =
    [
        new("Dialog 130 style", 0x357CF4, Hex("40000080"), Hex("40000780"), Framed: Hex("4000CF80")),
        new("OnSize -> stub call", 0x48573, Hex("E898D40100"), Hex("E8F84C0000")),
        new("Preset uses client width", 0x3BEA7, Hex("742A"), Hex("7412")),
        new("Stub: toolbar width notify", 0x4D270, Fill(0xCC, 22),
            Hex("E89B8701008B45D885C07E0950E8AE1DFFFF83C404C3")),
        new("Cave: WindowProc hook", 0x15E130, Fill(0x00, 185), Hex(
            "5589E583EC3053565789CEE8000000005B81EB40ED150031FF817D0883000000750E397D0C74098B7D108B4F04894DD0FF7510FF750CFF750889F1E8CAD2FDFF85FF7423508D45D4C7002C00000050FF7620FF931CF4150058837DDC0374538B4DD0894F04EB4B817D0884000000754283F801753D8D4DD451FF7620FF93FCF3150031C0400FBF4D128B55D883C20639D17D1FB00C0FBF4D108B55D483C21039D17D0340EB0C8B55DC83EA1039D17C02B00E5F5E5BC9C20C00")),
        new(".text VirtualSize", 0x218, Hex("21DD1500"), Hex("E9DD1500")),
        new("vtable WindowProc", 0x17A110, Hex("3AC05300"), Hex("00D07800"), Framed: Hex("3AC05300")),
        new("NumberOfSections", 0x11E, Hex("0500"), Hex("0600")),
        new("SizeOfImage", 0x168, Hex("00D03800"), Hex("00E03800")),
        new("Section header .esrsz", 0x2D8, Fill(0x00, 40),
            Hex("2E657372737A00000002000000D03800000200000098370000000000000000000000000020000060")),
        new("Title-bar drag hook", 0x411D3, Hex("84C00F8560030000"), Hex("E9B8B23400909090")),
        new("Section .esrsz contents", OriginalSize, [], Section),
    ];

    /// <summary>Writes every site's bytes for <paramref name="mode"/>, growing the buffer when a site lies past its end.</summary>
    public static byte[] Write(byte[] bytes, PatchMode mode)
    {
        foreach (var site in All)
        {
            var b = site.BytesFor(mode);
            if (b.Length == 0) continue;
            if (bytes.Length < site.Offset + b.Length) Array.Resize(ref bytes, site.Offset + b.Length);
            b.CopyTo(bytes, site.Offset);
        }
        return bytes;
    }

    private static byte[] Hex(string hex) => Convert.FromHexString(hex);
    private static byte[] Fill(byte value, int count) => Enumerable.Repeat(value, count).ToArray();
    private static byte[] Pad(byte[] b, int size)
    {
        var padded = new byte[size];
        b.CopyTo(padded, 0);
        return padded;
    }
}
