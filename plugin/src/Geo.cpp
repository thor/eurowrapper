#include "Geo.h"

#include <cmath>
#include <numbers>

namespace ew {

namespace {

// The same spherical approximation toolbar/src/EWLayout.Core/Geometry.cs uses to measure
// airports, so a scale computed there means the same here.
constexpr double metresPerDegreeLatitude = 110574.0;

double metresPerDegreeLongitude(Degrees latitude) {
    return 111320.0 * std::cos(latitude.value * std::numbers::pi / 180.0);
}

Degrees latitudeSpan(Metres distance) { return Degrees{distance.value / metresPerDegreeLatitude}; }

Degrees longitudeSpan(Metres distance, Degrees atLatitude) {
    return Degrees{distance.value / metresPerDegreeLongitude(atLatitude)};
}

}  // namespace

GeoArea displayArea(const View& view, Reserves reserves, const PixelRect& radar) {
    const Pixels visibleHeight = radar.height() - reserves.top - reserves.bottom;
    const Pixels centreY = radar.top + reserves.top + visibleHeight / 2.0;
    const Metres above = (centreY - radar.top) / view.scale;
    const Metres below = (radar.bottom - centreY) / view.scale;
    const Metres halfWidth = radar.width() / 2.0 / view.scale;

    const auto [latitude, longitude] = view.centre;
    const Degrees halfLongitude = longitudeSpan(halfWidth, latitude);
    return {
        .southWest = {latitude - latitudeSpan(below), longitude - halfLongitude},
        .northEast = {latitude + latitudeSpan(above), longitude + halfLongitude},
    };
}

}  // namespace ew
