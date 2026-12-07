namespace EWPatcher.Core;

/// <summary>The patches EWPatcher can put in EuroScope.exe; any combination, or none.</summary>
[Flags]
public enum Patches
{
    None = 0,
    /// <summary>The main window resizes, with no Windows title bar (<see cref="BorderlessPatch"/>).</summary>
    Borderless = 1,
    /// <summary>The map is drawn with a stereographic projection (<see cref="StereographicPatch"/>).</summary>
    Stereographic = 2,
    /// <summary>
    /// The EW plug-in can hide the status line per window (<see cref="HideableStatusLinePatch"/>);
    /// needs <see cref="Borderless"/>.
    /// </summary>
    HideableStatusLine = 4,
    /// <summary>
    /// EuroScope loads behind a notification in the lower-right corner instead of a full-screen
    /// window (<see cref="LoadingNotificationPatch"/>).
    /// </summary>
    LoadingNotification = 8,
    /// <summary>
    /// The stereographic centre follows the view while the map is dragged, not just on release
    /// (<see cref="FollowDragPatch"/>); needs <see cref="Stereographic"/>.
    /// </summary>
    FollowDrag = 16,
    All = Borderless | Stereographic | HideableStatusLine | LoadingNotification | FollowDrag,
}

/// <summary>Bytes at a file offset in EuroScope.exe 3.2.3.2, as the original has them and as a patch writes them.</summary>
internal sealed record Site(string Name, int Offset, byte[] Original, byte[] Patched);

/// <summary>
/// One patch: the sites it changes in place, and the code it keeps in EW's appended section at
/// <see cref="SectionOffset"/>, which no other patch uses. <see cref="PatchSection"/> adds the
/// section for whichever patches are applied. A patch is independent of the others unless it
/// <see cref="Requires"/> one; it may then also re-patch a site of that one (it comes later in
/// <see cref="PatchSites.Patches"/>, so its bytes win).
/// </summary>
internal sealed record Patch(Patches Flag, IReadOnlyList<Site> Sites, int SectionOffset, byte[] SectionCode, Patches Requires = Patches.None)
{
    public int SectionEnd => SectionOffset + SectionCode.Length;

    public static byte[] Hex(string hex) => Convert.FromHexString(hex);
    public static byte[] Fill(byte value, int count) => Enumerable.Repeat(value, count).ToArray();

    /// <summary>What .text adds to a file offset to make its VA at the preferred base.</summary>
    public const int TextFileToVa = 0x400C00;

    /// <summary>`call rel32` at .text file offset <paramref name="offset"/> to a patch's code at <paramref name="entry"/>.</summary>
    public static byte[] CallToCave(int offset, int sectionOffset, int entry) => BranchToCave(0xE8, offset, sectionOffset, entry);

    /// <summary>`jmp rel32` at .text file offset <paramref name="offset"/> to a patch's code at <paramref name="entry"/>.</summary>
    public static byte[] JumpToCave(int offset, int sectionOffset, int entry) => BranchToCave(0xE9, offset, sectionOffset, entry);

    // rel32 needs no relocation: the section keeps its distance from .text wherever the image loads.
    private static byte[] BranchToCave(byte opcode, int offset, int sectionOffset, int entry) =>
        [opcode, .. BitConverter.GetBytes(PatchSection.Va + sectionOffset + entry - (offset + TextFileToVa + 5))];

    public static byte[] Pad(byte[] b, int size)
    {
        if (b.Length > size) throw new ArgumentException($"{b.Length} bytes don't fit in {size}.", nameof(b));
        var padded = new byte[size];
        b.CopyTo(padded, 0);
        return padded;
    }
}
