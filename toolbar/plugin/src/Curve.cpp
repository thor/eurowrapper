#include "Curve.h"

#include <array>
#include <numbers>

namespace ew {

namespace {

constexpr double radiansPerDegree = std::numbers::pi / 180;

using Vector = std::array<double, 3>;

Vector unitVector(LatLon point) {
    const double latitude = point.latitude.value * radiansPerDegree;
    const double longitude = point.longitude.value * radiansPerDegree;
    return {std::cos(latitude) * std::cos(longitude), std::cos(latitude) * std::sin(longitude), std::sin(latitude)};
}

LatLon fromVector(const Vector& v) {
    return {Degrees{std::atan2(v[2], std::hypot(v[0], v[1])) / radiansPerDegree}, Degrees{std::atan2(v[1], v[0]) / radiansPerDegree}};
}

// Longitudes in (-180, 180], as the exe's projection gives them.
double wrapLongitude(double degrees) {
    const double wrapped = std::remainder(degrees, 360.0);
    return wrapped == -180 ? 180 : wrapped;
}

}  // namespace

std::string_view describe(CurveTool tool) {
    switch (tool) {
        case CurveTool::Maps: return "maps";
        case CurveTool::Separation: return "separation";
        case CurveTool::Qdm: return "qdm";
        case CurveTool::Distance: return "distance";
    }
    return "?";
}

std::optional<CurveTool> curveToolNamed(std::string_view name) {
    for (const CurveTool tool : curveTools) {
        if (describe(tool) == name) return tool;
    }
    return std::nullopt;
}

bool sameLatitude(LatLon a, LatLon b) { return std::abs(a.latitude.value - b.latitude.value) <= 1e-6; }

LatLon greatCircleAt(LatLon a, LatLon b, double f) {
    const Vector u = unitVector(a);
    const Vector v = unitVector(b);
    const double cosAngle = u[0] * v[0] + u[1] * v[1] + u[2] * v[2];
    const Vector cross{u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]};
    const double angle = std::atan2(std::hypot(cross[0], cross[1], cross[2]), cosAngle);
    // The same point, or opposite ones, which have no one great circle: the chord.
    if (std::sin(angle) < 1e-12) {
        return {a.latitude + (b.latitude - a.latitude) * f,
                Degrees{wrapLongitude(a.longitude.value + std::remainder(b.longitude.value - a.longitude.value, 360.0) * f)}};
    }
    const double wa = std::sin((1 - f) * angle) / std::sin(angle);
    const double wb = std::sin(f * angle) / std::sin(angle);
    return fromVector({wa * u[0] + wb * v[0], wa * u[1] + wb * v[1], wa * u[2] + wb * v[2]});
}

LatLon parallelAt(LatLon a, LatLon b, double f) {
    return {a.latitude, Degrees{wrapLongitude(a.longitude.value + std::remainder(b.longitude.value - a.longitude.value, 360.0) * f)}};
}

}  // namespace ew
