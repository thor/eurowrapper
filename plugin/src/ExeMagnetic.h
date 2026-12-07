#pragma once

#include <cstdint>

namespace ew {

// What EWPatcher's Stereographic patch calls for the distance tool's headings (patcher/caves/
// Stereographic.asm, magneticCorrection): __cdecl, a CEuroScopeCoord, the value to add to a true
// heading there, in ST0.
using MagneticCorrection = double(__cdecl*)(const void* position);

// Gives a patched EuroScope.exe loaded at `imageBase` a magnetic model for its distance tool; false
// if the exe lacks the patch, which then keeps the sector file's one variation.
bool installMagneticModel(std::uint32_t imageBase, MagneticCorrection correction);
// Takes it back, before the code it points at unloads.
void removeMagneticModel(std::uint32_t imageBase);

// The correction by WMM2025 at that position, now: minus the declination.
double __cdecl magneticCorrectionNow(const void* position);

}  // namespace ew
