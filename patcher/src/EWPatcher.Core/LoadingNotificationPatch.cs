using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/*
  EuroScope loads without covering the screen (docs/EuroScope.md, "The loading screen"). At startup
  it maximizes its dark main dialog and centres an 800x400 splash with the latest loading line in it.
  With the patch:
    1. The dialog stays hidden until MoveScreenToNewPosition has put it where the profile says: the
       three ShowWindow calls before that hide instead, the one inside it (SW_RESTORE) is skipped
       while the window is hidden, and InitInstance's call to it shows the window afterwards.
    2. The splash becomes a small popup in the lower-right corner of the work area that never takes
       the focus, stacked above the notifications of other EuroScopes that are loading.
    3. Its painting drops the bitmap and the 400 px it took, and draws the line in light grey with
       the middle of a long path elided.
  The caves are caves/LoadingNotification.asm, kept in .esrsz (PatchSection) at +0x600; they call
  EuroScope with rel32 and read the IAT relative to their own code, so the patch is ASLR-safe. None
  of the in-place bytes is covered by a base relocation. It needs no other patch.
*/
internal static class LoadingNotificationPatch
{
    private const int SectionOffset = 0x600;

    // caves/LoadingNotification.asm as `mise run caves` prints it.
    private const int CreateNotification = 0x000, RestoreIfShown = 0x113, ShowAfterPlacing = 0x130, PaintText = 0x15D;
    private static readonly byte[] SectionCode = Hex(
        "558BEC53565783EC2C894DF0E8000000005B8D45D86A00506A006A30FF933F1EDDFF8B45148B480C2B480481E990010000894DEC33FF8D839801000050FF93EF1CDDFF85C0746B8D8BA30100005150FF93EB1CDDFF85C074598BF033C0FF750C6A00506A00FFD685C074478945E850FF93FF1DDDFF85C074348D45C850FF75E8FF93EB1DDDFF85C074238B45E483E80C2B45D48B4DEC83C1068BD1D1EA03C2780C33D2F7F183F82073030FABC78B45E8EBABF7D70FBCC7750233C08B4DEC83C1060FAFC18B55E483EA0C2B55EC2BD08B4DE081E98C0200006A006A008B451885C074038B402050FF75EC688002000052516800008090FF750CFF750868880000088B4DF08B01FF50648D65F45F5E5B5DC21C00" +
        "51E80000000058FF7120FF90F71CDDFF5985C07405E9E3EBDAFFC20400" +
        "E87BEECAFFE89EEADAFF8B40048B482051E80000000058FF7120FF90CA1CDDFF5985C075076A05E8B4EBDAFFC3" +
        "53E8000000005B8D834600000050FF939D1BDDFF85C074308D8B5F0000005150FF93991BDDFF85C0741E8345E00A836DE80A8D4DE0682448000051FF742414FF742414FF7590FFD05BC20800" +
        "5553455233322E646C6C0046696E6457696E646F774578410044726177546578744100");

    public static readonly Patch Patch = new(Patches.LoadingNotification,
    [
        // 1. The main dialog stays hidden while loading.
        new("OnInitDialog: hide, don't maximize", 0x47B17, Hex("6A03"), Hex("6A00")),
        new("InitInstance: stay hidden after Create", 0x445F3, Hex("6A05"), Hex("6A00")),
        new("InitInstance: stay hidden after loading", 0x44DA5, Hex("6A05"), Hex("6A00")),
        new("MoveScreenToNewPosition: restore only if shown", 0x3BA28, Hex("E8E3FC0F00"), CallToCave(0x3BA28, SectionOffset, RestoreIfShown)),
        new("InitInstance: show once placed", 0x44DDE, Hex("E8CD6BFFFF"), CallToCave(0x44DDE, SectionOffset, ShowAfterPlacing)),
        // 2. The splash is created as the notification.
        new("InitInstance: create the notification", 0x446FF, Hex("E8106C0F00"), CallToCave(0x446FF, SectionOffset, CreateNotification)),
        // 3. CSplashScreen::OnPaint: no bitmap, the text strip fills the window, light text drawn by the cave.
        new("OnPaint: bitmap height 0", 0x103DD2, Hex("6890010000"), Hex("6800000000")),
        new("OnPaint: bitmap width 0", 0x103DD7, Hex("6820030000"), Hex("6800000000")),
        new("OnPaint: text strip from the top", 0x103DF9, Hex("8145E490010000"), Hex("8145E400000000")),
        new("OnPaint: text colour", 0x103E0D, Hex("684A4A4A00"), Hex("68C8C8C800")),
        new("OnPaint: TextOut -> DrawText", 0x103E65, Hex("8B458C516A008D4D8CFF5064"), [.. CallToCave(0x103E65, SectionOffset, PaintText), .. Hex("0F1F8000000000")]),
    ], SectionOffset, SectionCode);
}
