#pragma once

#include "ExeMagnetic.h"

#include <cstdint>

namespace ew {

// The plug-in SDK's CPosition: latitude, then longitude, in degrees.
struct SdkPosition {
    double latitude;
    double longitude;
};

// EuroScopePlugInDll.dll (3.2.3.2) adds EuroScope's variation without a position, so TopSky and every
// other plug-in get the window centre's in `CPosition::DirectionTo` and
// `CRadarTargetPositionData::GetReportedHeading`. Their arithmetic, with the variation given:
// a true great-circle bearing plus the variation, in (0, 360], as the SDK has it.
[[nodiscard]] double sdkDirection(SdkPosition from, SdkPosition to, double variation);
// The SDK's rounded true heading plus the variation, rounded to the nearest degree, in [0, 360).
// The SDK truncates instead, which rounds a negative sum up: true 000 with 11.3 degrees east gave
// 350, not 349.
[[nodiscard]] int sdkHeading(int trueHeading, double variation);

// Replaces both in the SDK DLL loaded at `sdkBase` with the same arithmetic on `correction` at the
// starting point and at the aircraft; false, changing nothing, unless the DLL is the supported build
// as it shipped. The SDK DLL outlives the plug-in, so `unhookSdkMagnetic` must restore it first.
bool hookSdkMagnetic(std::uint32_t sdkBase, MagneticCorrection correction);
void unhookSdkMagnetic(std::uint32_t sdkBase);

}  // namespace ew
