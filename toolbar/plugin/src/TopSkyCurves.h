#pragma once

#include "Curve.h"

#include <cstdint>

namespace ew {

enum class TopSkyHook {
    Hooked,
    NotLoaded,    // no TopSky.dll in this process (yet: plug-ins load after this one)
    Unsupported,  // a TopSky build whose drawing sites differ from the ones listed, or another tool's hook
};

// TopSky projects each point with the SDK and draws straight lines between the pixels
// (docs/euroscope/stereographic.md, "Lines drawn outside the cache"). This replaces its imports of
// ConvertCoordFromPositionToPixel, which remembers each position and its pixel, and of LineTo,
// Polyline, Polygon and GDI+'s polygons, which bend a line when both ends are positions it has just
// projected and the call comes from a tool's listed site: maps along parallels, QDM and separation
// along great circles. Changes nothing unless every listed site is in the loaded TopSky.dll.
[[nodiscard]] TopSkyHook hookTopSky();
// Forgets the positions TopSky projected and the screen it drew on: at the end of every refresh, and
// when a screen closes, so a line is bent only between points of the same refresh and screen.
void forgetTopSkyProjections();
// Restores TopSky's imports, if it is still loaded; TopSky outlives this plug-in.
void unhookTopSky();

// Whether a hooked tool bends its lines: all do until told otherwise. Distance isn't TopSky's.
void enableTopSkyCurve(CurveTool tool, bool on);

[[nodiscard]] std::string_view describe(TopSkyHook hook);

}  // namespace ew
