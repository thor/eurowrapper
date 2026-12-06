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

// How far the radar area reaches from the point that should show the view's centre.
struct Extent {
    Metres above;
    Metres below;
    Metres halfWidth;
};

Extent extentOf(const View& view, Reserves reserves, const PixelRect& radar) {
    const Pixels visibleHeight = radar.height() - reserves.top - reserves.bottom;
    const Pixels centreY = radar.top + reserves.top + visibleHeight / 2.0;
    return {
        .above = (centreY - radar.top) / view.scale,
        .below = (radar.bottom - centreY) / view.scale,
        .halfWidth = radar.width() / 2.0 / view.scale,
    };
}

// The flat framing's metres per NM at the centre (60 NM per degree of latitude), so a view keeps
// its scale when the projection changes.
double nauticalMiles(Metres distance) { return distance.value / (metresPerDegreeLatitude / 60.0); }

}  // namespace

GeoArea displayArea(const View& view, Reserves reserves, const PixelRect& radar) {
    const auto [above, below, halfWidth] = extentOf(view, reserves, radar);
    const auto [latitude, longitude] = view.centre;
    const Degrees halfLongitude = longitudeSpan(halfWidth, latitude);
    return {
        .southWest = {latitude - latitudeSpan(below), longitude - halfLongitude},
        .northEast = {latitude + latitudeSpan(above), longitude + halfLongitude},
    };
}

GeoArea displayArea(const View& view, Reserves reserves, const PixelRect& radar, const MapProjection& projection) {
    const auto [above, below, halfWidth] = extentOf(view, reserves, radar);
    const PlaneNm centre = projection.forward(view.centre);
    return {
        .southWest = projection.inverse({centre.x - nauticalMiles(halfWidth), centre.y - nauticalMiles(below)}),
        .northEast = projection.inverse({centre.x + nauticalMiles(halfWidth), centre.y + nauticalMiles(above)}),
    };
}

}  // namespace ew