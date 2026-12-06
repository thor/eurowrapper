#include "Projection.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <format>

namespace ew {

namespace {

constexpr double radiansPerDegree = std::numbers::pi / 180.0;

// The projection runs off to infinity at the antipode. Points more than 170° away (only ever seen in
// world-wide data far off screen) are drawn as if 170° away, which keeps their pixels inside GDI's range.
const double minimumDenominator = 1.0 + std::cos(170.0 * radiansPerDegree);

double normalisedLongitude(double degrees) {
    const double wrapped = std::remainder(degrees, 360.0);
    return wrapped == -180.0 ? 180.0 : wrapped;
}

std::string sectorAngle(double degrees, char positive, char negative) {
    const auto milliseconds = static_cast<std::int64_t>(std::llround(std::abs(degrees) * 3'600'000.0));
    return std::format("{}{:03}.{:02}.{:02}.{:03}", degrees < 0 ? negative : positive, milliseconds / 3'600'000,
                       milliseconds / 60'000 % 60, milliseconds / 1'000 % 60, milliseconds % 1'000);
}

}  // namespace

std::string_view describe(ProjectionMode mode) {
    return mode == ProjectionMode::Stereographic ? "stereo" : "flat";
}

Stereographic::Stereographic(LatLon centre)
    : centre_{centre},
      sinCentreLatitude_{std::sin(centre.latitude.value * radiansPerDegree)},
      cosCentreLatitude_{std::cos(centre.latitude.value * radiansPerDegree)} {}

PlaneNm Stereographic::forward(LatLon point) const {
    const double latitude = point.latitude.value * radiansPerDegree;
    const double deltaLongitude = (point.longitude.value - centre_.longitude.value) * radiansPerDegree;
    const double sinLatitude = std::sin(latitude);
    const double cosLatitude = std::cos(latitude);
    const double cosDeltaLongitude = std::cos(deltaLongitude);

    const double cosDistance = sinCentreLatitude_ * sinLatitude + cosCentreLatitude_ * cosLatitude * cosDeltaLongitude;
    const double scale = 2.0 * earthRadiusNm / std::max(1.0 + cosDistance, minimumDenominator);
    return {
        .x = scale * cosLatitude * std::sin(deltaLongitude),
        .y = scale * (cosCentreLatitude_ * sinLatitude - sinCentreLatitude_ * cosLatitude * cosDeltaLongitude),
    };
}

LatLon Stereographic::inverse(PlaneNm point) const {
    const double rho = std::hypot(point.x, point.y);
    if (rho < 1e-12) return centre_;

    const double distance = 2.0 * std::atan(rho / (2.0 * earthRadiusNm));
    const double sinDistance = std::sin(distance);
    const double cosDistance = std::cos(distance);
    const double latitude =
        std::asin(std::clamp(cosDistance * sinCentreLatitude_ + point.y * sinDistance * cosCentreLatitude_ / rho, -1.0, 1.0));
    const double deltaLongitude = std::atan2(point.x * sinDistance,
                                             rho * cosCentreLatitude_ * cosDistance - point.y * sinCentreLatitude_ * sinDistance);
    return {
        Degrees{latitude / radiansPerDegree},
        Degrees{normalisedLongitude(centre_.longitude.value + deltaLongitude / radiansPerDegree)},
    };
}

Equirectangular::Equirectangular(LatLon centre)
    : centre_{centre}, nmPerDegreeLongitude_{60.0 * std::cos(centre.latitude.value * radiansPerDegree)} {}

PlaneNm Equirectangular::forward(LatLon point) const {
    return {(point.longitude.value - centre_.longitude.value) * nmPerDegreeLongitude_,
            (point.latitude.value - centre_.latitude.value) * 60.0};
}

LatLon Equirectangular::inverse(PlaneNm point) const {
    return {Degrees{point.y / 60.0 + centre_.latitude.value}, Degrees{point.x / nmPerDegreeLongitude_ + centre_.longitude.value}};
}

MapProjection::MapProjection(ProjectionMode mode, LatLon centre)
    : projection_{mode == ProjectionMode::Stereographic ? std::variant<Equirectangular, Stereographic>{Stereographic{centre}}
                                                        : std::variant<Equirectangular, Stereographic>{Equirectangular{centre}}} {}

PlaneNm MapProjection::forward(LatLon point) const {
    return std::visit([&](const auto& projection) { return projection.forward(point); }, projection_);
}

LatLon MapProjection::inverse(PlaneNm point) const {
    return std::visit([&](const auto& projection) { return projection.inverse(point); }, projection_);
}

PlaneFrame frameOf(const MapProjection& projection, LatLon southWest, LatLon northEast) {
    const PlaneNm low = projection.forward(southWest);
    const PlaneNm high = projection.forward(northEast);
    return {
        .centre = projection.inverse({(low.x + high.x) / 2, (low.y + high.y) / 2}),
        .halfWidthNm = (high.x - low.x) / 2,
        .halfHeightNm = (high.y - low.y) / 2,
    };
}

std::pair<LatLon, LatLon> cornersOf(const MapProjection& projection, const PlaneFrame& frame) {
    const PlaneNm centre = projection.forward(frame.centre);
    return {projection.inverse({centre.x - frame.halfWidthNm, centre.y - frame.halfHeightNm}),
            projection.inverse({centre.x + frame.halfWidthNm, centre.y + frame.halfHeightNm})};
}

std::string sectorCoordinate(LatLon point) {
    return sectorAngle(point.latitude.value, 'N', 'S') + "," + sectorAngle(point.longitude.value, 'E', 'W');
}

}  // namespace ew
