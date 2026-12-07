#include "ExeMagnetic.h"

#include "CodePatch.h"
#include "Magnetic.h"
#include "Win32.h"

#include <algorithm>
#include <span>

namespace ew {

namespace {

// EuroScope 3.2.3.2 with the Stereographic patch (StereographicPatch.cs): the distance tool's label
// jumps from 0x43469E to magneticOutHook at .esrsz + 0x800 + 0x4B0, and the patch reads the model
// from 0x5CFFF8, past .data's VirtualSize in its last page.
constexpr std::uint32_t outHookRva = 0x3469E;
constexpr std::uint32_t outCaveRva = 0x38D000 + 0x800 + 0x4B0;
constexpr std::uint32_t modelSlotRva = 0x1CFFF8;

bool hasHook(std::uint32_t imageBase) {
    const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(imageBase);
    const auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS32*>(imageBase + dos->e_lfanew);
    if (outCaveRva >= nt->OptionalHeader.SizeOfImage) return false;
    const auto expected = jumpInstruction(imageBase + outHookRva, imageBase + outCaveRva);
    return std::ranges::equal(std::span{reinterpret_cast<const std::uint8_t*>(imageBase + outHookRva), expected.size()}, expected);
}

MagneticCorrection* slot(std::uint32_t imageBase) { return reinterpret_cast<MagneticCorrection*>(imageBase + modelSlotRva); }

}  // namespace

bool installMagneticModel(std::uint32_t imageBase, MagneticCorrection correction) {
    if (!hasHook(imageBase)) return false;
    *slot(imageBase) = correction;
    return true;
}

void removeMagneticModel(std::uint32_t imageBase) {
    if (hasHook(imageBase)) *slot(imageBase) = nullptr;
}

double __cdecl magneticCorrectionNow(const void* position) {
    // CEuroScopeCoord: longitude, then latitude, in degrees.
    const auto* degrees = static_cast<const double*>(position);
    SYSTEMTIME now{};
    GetSystemTime(&now);
    const double year = decimalYear(now.wYear, now.wMonth, now.wDay, now.wHour, now.wMinute);
    return -magneticField({Degrees{degrees[1]}, Degrees{degrees[0]}}, year).declination.value;
}

}  // namespace ew
