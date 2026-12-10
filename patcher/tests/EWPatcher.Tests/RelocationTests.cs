using System.Buffers.Binary;
using EWPatcher.Core;

namespace EWPatcher.Tests;

/// <summary>
/// EuroScope.exe is built for ASLR: the loader adds the load delta to every dword its base
/// relocations list, so code a patch writes there would be corrupted wherever the image does not
/// load at 0x400000.
/// </summary>
public class RelocationTests
{
    // Sites that write an absolute address, which the loader is meant to relocate.
    private static readonly HashSet<string> Pointers = ["vtable WindowProc"];

    [Fact]
    public void NoInPlaceSiteIsUnderABaseRelocation()
    {
        // The relocations of the file each patch writes: a patch may turn off the one under its site.
        var original = RealImage.Require();
        foreach (var patch in PatchSites.Patches)
        {
            var relocated = RelocatedFileOffsets(EuroScopeImage.Apply(original, patch.Flag | patch.Requires));
            foreach (var site in patch.Sites.Where(s => s.Offset < PatchSites.OriginalSize && !Pointers.Contains(s.Name)))
            {
                var changed = Enumerable.Range(0, site.Patched.Length).Where(i => site.Original[i] != site.Patched[i]).Select(i => site.Offset + i);
                Assert.False(changed.Any(relocated.Contains), $"{site.Name} writes relocated bytes");
            }
        }
    }

    [Fact]
    public void StereographicTurnsOffOnlyTheRelocationsOfTheCallsItReplaces()
    {
        var original = RealImage.Require();
        var removed = RelocatedFileOffsets(original).Except(RelocatedFileOffsets(EuroScopeImage.Apply(original, Patches.Stereographic))).ToHashSet();
        var calls = StereographicPatch.Patch.Sites.Where(s => s.Name.EndsWith("-> curveAddCoord", StringComparison.Ordinal)).ToList();
        Assert.Equal(18, calls.Count);
        // Each call's operand, the IAT slot's address, is the 4 bytes after its FF 15.
        Assert.Equal(calls.SelectMany(c => Enumerable.Range(c.Offset + 2, 4)).ToHashSet(), removed);
    }

    [Fact]
    public void PointerSitesAreRelocated()
    {
        var relocated = RelocatedFileOffsets(RealImage.Require());
        var pointers = PatchSites.Patches.SelectMany(p => p.Sites).Where(s => Pointers.Contains(s.Name)).ToList();
        Assert.NotEmpty(pointers);
        Assert.All(pointers, site => Assert.True(Enumerable.Range(site.Offset, 4).All(relocated.Contains), $"{site.Name} is not relocated"));
    }

    /// <summary>Every file offset a HIGHLOW base relocation covers.</summary>
    private static HashSet<int> RelocatedFileOffsets(byte[] pe)
    {
        var header = BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(0x3C));
        var sections = BinaryPrimitives.ReadUInt16LittleEndian(pe.AsSpan(header + 6));
        var optional = header + 24;
        var optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(pe.AsSpan(header + 20));
        // PE32: the data directories start at +96; base relocations are entry 5.
        var relocRva = BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(optional + 96 + 5 * 8));
        var relocSize = BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(optional + 96 + 5 * 8 + 4));
        var table = Enumerable.Range(0, sections).Select(i => optional + optionalSize + 40 * i)
            .Select(s => (Va: BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(s + 12)), Size: BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(s + 16)), Raw: BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(s + 20))))
            .ToList();
        int ToFile(int rva) => table.Where(s => rva >= s.Va && rva < s.Va + s.Size).Select(s => rva - s.Va + s.Raw).DefaultIfEmpty(-1).First();

        var offsets = new HashSet<int>();
        var start = ToFile(relocRva);
        for (var block = start; block < start + relocSize;)
        {
            var page = BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(block));
            var size = BinaryPrimitives.ReadInt32LittleEndian(pe.AsSpan(block + 4));
            for (var e = block + 8; e < block + size; e += 2)
            {
                var entry = BinaryPrimitives.ReadUInt16LittleEndian(pe.AsSpan(e));
                if (entry >> 12 != 3) continue;  // IMAGE_REL_BASED_HIGHLOW; 0 pads a block
                var at = ToFile(page + (entry & 0xFFF));
                for (var i = 0; i < 4; i++) offsets.Add(at + i);
            }
            block += size;
        }
        Assert.NotEmpty(offsets);
        return offsets;
    }
}
