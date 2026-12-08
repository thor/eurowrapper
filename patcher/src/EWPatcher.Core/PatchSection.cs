using static EWPatcher.Core.Patch;

namespace EWPatcher.Core;

/// <summary>
/// The code section ".esrsz" appended to EuroScope.exe for the patches' code. Each patch owns a
/// fixed range of it (<see cref="Patch.SectionOffset"/>), so the patches combine without moving
/// one another's code; the section ends with the highest range in use, rounded to the file
/// alignment. A Borderless-only file therefore keeps the 0x400-byte section it always had.
/// </summary>
internal static class PatchSection
{
    /// <summary>The original image's size; the section starts here in the file.</summary>
    public const int FileOffset = 3643392;
    /// <summary>Its virtual address at the preferred image base 0x400000.</summary>
    public const int Va = 0x78D000;

    // SizeOfImage already rounds up to a page, so the section can grow to one page without changing it.
    private const int MaxSize = 0x1000;
    private const int FileAlignment = 0x200;

    public static int Size(IEnumerable<Patch> applied)
    {
        var end = applied.Select(p => p.SectionEnd).DefaultIfEmpty(0).Max();
        var size = (end + FileAlignment - 1) / FileAlignment * FileAlignment;
        return size <= MaxSize ? size : throw new InvalidOperationException($"The patch section needs 0x{size:X} bytes; at most 0x{MaxSize:X} fit.");
    }

    /// <summary>The section's sites with <paramref name="applied"/>; their original bytes leave it out.</summary>
    public static IReadOnlyList<Site> Sites(IReadOnlyCollection<Patch> applied)
    {
        var size = Size(applied);
        var contents = new byte[size];
        foreach (var patch in applied) patch.SectionCode.CopyTo(contents, patch.SectionOffset);
        var sizeBytes = BitConverter.GetBytes(size);
        return
        [
            new("NumberOfSections", 0x11E, Hex("0500"), Hex("0600")),
            new("SizeOfImage", 0x168, Hex("00D03800"), Hex("00E03800")),
            // Name, VirtualSize, VirtualAddress 0x38D000, SizeOfRawData, PointerToRawData 0x379800, code|execute|read.
            new("Section header .esrsz", 0x2D8, Fill(0x00, 40),
                [.. Hex("2E657372737A0000"), .. sizeBytes, .. Hex("00D03800"), .. sizeBytes, .. Hex("00983700"), .. Fill(0x00, 12), .. Hex("20000060")]),
            new("Section .esrsz contents", FileOffset, [], contents),
        ];
    }
}
