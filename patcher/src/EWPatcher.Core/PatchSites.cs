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
    5. New code section ".esrsz" (1 KiB appended; NumberOfSections and SizeOfImage updated):
       - The CEuroScopeDlg vtable WindowProc slot (0x57AF10) points to a pre-hook. Every message
         goes on to hook 4; on WM_INITDIALOG it then sets DWMWA_WINDOW_CORNER_PREFERENCE =
         DWMWCP_DONOTROUND.
       - WM_NCACTIVATE (pre-hook, then the redraw lock at +0x200): DefWindowProc paints a classic
         frame over the top band hook 4 gave to the client, and that strip stays until EuroScope
         next redraws (about a second). lParam = -1 doesn't stop it: Windows ignores it for themed
         windows. So the lock clears WS_VISIBLE around the call (SetWindowLongA/GetWindowLongA
         from GetProcAddress), as Chromium does: nothing is painted, and DefWindowProc still tells
         DWM the new state. Returning TRUE without DefWindowProc also removes the strip but leaves
         DWM's border and shadow in their inactive look.
       - CEuroScopeMouseCommand::OnLButtonDown (0x441DD3), on the toolbar-hit branch: when the hit
         item is the main toolbar's (0x5C4048) stretching spacer, item id 0x1C (the empty
         title-bar area), it starts a native window move (ReleaseCapture +
         WM_NCLBUTTONDOWN/HTCAPTION), then posts WM_LBUTTONUP back to the radar window.
    All code uses relative calls or position-independent IAT access, so it is ASLR-safe.
*/
internal sealed record Site(string Name, int Offset, byte[] Original, byte[] Borderless)
{
    public byte[] BytesFor(PatchMode mode) => mode switch
    {
        PatchMode.Original => Original,
        PatchMode.Borderless => Borderless,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}

internal static class PatchSites
{
    public const int OriginalSize = 3643392;
    public const int SectionSize = 0x400;

    // Pre-hook at +0x00, drag hook at +0x90, L"dwmapi.dll" at +0x140, "DwmSetWindowAttribute" at
    // +0x160, WM_NCACTIVATE redraw lock at +0x200, "USER32.dll" at +0x2C0, "GetWindowLongA" at
    // +0x2D0, "SetWindowLongA" at +0x2E0, zero-filled to 0x400.
    private static readonly byte[] Section = Pad(Hex(
        "817C240486000000750DC744240CFFFFFFFFE9E9010000817C2404100100000F850B1DDDFF5589E5565389CEFF7510FF750CFF7508E8F61CDDFF50E8000000005B81EB40D038008D8340D1380050FF9328F2150085C074218D8B60D138005150FF93FCF2150085C0740F6A0189E16A04516A21FF7620FFD059585B5E5DC20C00" +
        "0000000000000000000000000000000084C00F848000000053E8000000005B81EB9ED038008B8FAC0000008D8348401C0039410C755C8B41088B40108B8FB00000008D0C49833CC81C7547FF9354F41500E802F1DAFF8B48048B49206A006A0268A1000000FF7120FF933CF415008B8D54FFFFFFC1E110668B8D50FFFFFF8B46" +
        "30516A006802020000FF7020FF9308F415005BE92350CBFFE9BE4CCBFF0000000000000000000000000000000000000000000000000000000000000000000000640077006D006100700069002E0064006C006C0000000000000000000000000044776D53657457696E646F774174747269627574650000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "5589E553565789CEE8000000005B81EB0DD238008D83C0D2380050FF9300F3150031FF5785C07446508D8BE0D238005150FF93FCF2150089C7588D8BD0D238005150FF93FCF2150085C0742285FF741E6AF0FF7620FFD0A900000010741089042425FFFFFFEF506AF0FF7620FFD7FF7510FF750CFF750889F1E8B21ADDFF5985" +
        "C9740A50516AF0FF7620FFD7585F5E5B5DC20C0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000005553455233322E646C6C00000000000047657457696E646F774C6F6E6741000053657457696E646F774C6F6E6741"),
        SectionSize);

    public static readonly IReadOnlyList<Site> All =
    [
        new("Dialog 130 style", 0x357CF4, Hex("40000080"), Hex("40000780")),
        new("OnSize -> stub call", 0x48573, Hex("E898D40100"), Hex("E8F84C0000")),
        new("Preset uses client width", 0x3BEA7, Hex("742A"), Hex("7412")),
        new("Stub: toolbar width notify", 0x4D270, Fill(0xCC, 22),
            Hex("E89B8701008B45D885C07E0950E8AE1DFFFF83C404C3")),
        new("Cave: WindowProc hook", 0x15E130, Fill(0x00, 185), Hex(
            "5589E583EC3053565789CEE8000000005B81EB40ED150031FF817D0883000000750E397D0C74098B7D108B4F04894DD0FF7510FF750CFF750889F1E8CAD2FDFF85FF7423508D45D4C7002C00000050FF7620FF931CF4150058837DDC0374538B4DD0894F04EB4B817D0884000000754283F801753D8D4DD451FF7620FF93FCF3150031C0400FBF4D128B55D883C20639D17D1FB00C0FBF4D108B55D483C21039D17D0340EB0C8B55DC83EA1039D17C02B00E5F5E5BC9C20C00")),
        new(".text VirtualSize", 0x218, Hex("21DD1500"), Hex("E9DD1500")),
        new("vtable WindowProc", 0x17A110, Hex("3AC05300"), Hex("00D07800")),
        new("NumberOfSections", 0x11E, Hex("0500"), Hex("0600")),
        new("SizeOfImage", 0x168, Hex("00D03800"), Hex("00E03800")),
        new("Section header .esrsz", 0x2D8, Fill(0x00, 40),
            Hex("2E657372737A00000004000000D03800000400000098370000000000000000000000000020000060")),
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
