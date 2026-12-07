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
    All = Borderless | Stereographic,
}

/// <summary>Bytes at a file offset in EuroScope.exe 3.2.3.2, as the original has them and as a patch writes them.</summary>
internal sealed record Site(string Name, int Offset, byte[] Original, byte[] Patched);

/// <summary>
/// One patch, independent of the others: the sites it changes in place, and the code it keeps in
/// EW's appended section at <see cref="SectionOffset"/>, which no other patch uses.
/// <see cref="PatchSection"/> adds the section for whichever patches are applied.
/// </summary>
internal sealed record Patch(Patches Flag, IReadOnlyList<Site> Sites, int SectionOffset, byte[] SectionCode)
{
    public int SectionEnd => SectionOffset + SectionCode.Length;

    public static byte[] Hex(string hex) => Convert.FromHexString(hex);
    public static byte[] Fill(byte value, int count) => Enumerable.Repeat(value, count).ToArray();

    public static byte[] Pad(byte[] b, int size)
    {
        if (b.Length > size) throw new ArgumentException($"{b.Length} bytes don't fit in {size}.", nameof(b));
        var padded = new byte[size];
        b.CopyTo(padded, 0);
        return padded;
    }
}
