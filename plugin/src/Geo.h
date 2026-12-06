#pragma once

#include "Projection.h"
#include "Units.h"

#include <optional>

namespace ew {

struct PixelRect {
    Pixels left, top, right, bottom;

    constexpr Pixels width() const { return right - left; }
    constexpr Pixels height() const { return bottom - top; }
    constexpr bool operator==(const PixelRect&) const = default;
};

// Rows of the radar view that EuroScope covers with its toolbar (top) and message panel (bottom).
struct Reserves {
    Pixels top;
    Pixels bottom;

    constexpr bool operator==(const Reserves&) const = default;
};

// What a window should show: `centre` in the middle of the uncovered part of the radar view,
// at a fixed scale, whatever size the window has.
struct View {
    LatLon centre;
    PixelsPerMetre scale;
    std::optional<Reserves> reserves;  // measured from the radar screen when absent

    constexpr bool operator==(const View&) const = default;
};

struct GeoArea {
    LatLon southWest;
    LatLon northEast;
};

[[nodiscard]] GeoArea displayArea(const View& view, Reserves reserves, const PixelRect& radar);

// The same framing for when EuroScope draws with another projection (ProjectionHook): a lat/lon box
// no longer maps to a rectangle around the view's centre there, so the frame is laid out in the plane.
[[nodiscard]] GeoArea displayArea(const View& view, Reserves reserves, const PixelRect& radar, const MapProjection& projection);

}  // namespace ew
