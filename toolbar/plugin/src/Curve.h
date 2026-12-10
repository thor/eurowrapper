#pragma once

#include "Units.h"

#include <cmath>
#include <optional>
#include <string_view>
#include <vector>

namespace ew {

// What EuroScope and TopSky draw as a straight line between two projected ends, and the plug-in
// can bend to follow the Earth under the Stereographic patch (docs/euroscope/stereographic.md,
// "Lines drawn outside the cache").
enum class CurveTool {
    Maps,        // TopSky's maps, and the sector-file data it draws: along parallels only
    Separation,  // TopSky's SEP and FPLSEP tools: great circles
    Qdm,         // TopSky's QDM tool: great circles
    Distance,    // EuroScope's distance tool: great circles
};

inline constexpr CurveTool curveTools[] = {CurveTool::Maps, CurveTool::Separation, CurveTool::Qdm, CurveTool::Distance};

[[nodiscard]] std::string_view describe(CurveTool tool);
[[nodiscard]] std::optional<CurveTool> curveToolNamed(std::string_view name);

struct PixelPoint {
    Pixels x;
    Pixels y;
};

// The same latitude, as the exe's curveAddCoord tells a line along a parallel.
[[nodiscard]] bool sameLatitude(LatLon a, LatLon b);
// The point a fraction `f` of the way from `a` to `b` along their great circle.
[[nodiscard]] LatLon greatCircleAt(LatLon a, LatLon b, double f);
// The same along the parallel of `a`, the short way round.
[[nodiscard]] LatLon parallelAt(LatLon a, LatLon b, double f);

// Pieces close enough to the curve that no piece strays further from it than this, measured at the
// curve's point halfway along each piece: great circles and parallels are circles in the
// stereographic plane, so a chord sags most about there.
inline constexpr Pixels curveTolerance{1.0};
inline constexpr int maximumCurveDepth = 10;  // at most 1024 pieces
// Beyond this a point is no use on screen, and GDI's coordinates (and LONG) can't take it: the
// projection keeps points near the antipode finite but very far out.
inline constexpr Pixels maximumCurvePixel{1'000'000};

[[nodiscard]] inline bool drawable(PixelPoint point) {
    return std::isfinite(point.x.value) && std::isfinite(point.y.value) && std::abs(point.x.value) <= maximumCurvePixel.value &&
           std::abs(point.y.value) <= maximumCurvePixel.value;
}

// Appends the points after `from` that draw the curve `at` (fraction -> position) from `from` to `to`,
// each through `project` (position -> pixel), ending with `to` itself. `from` and `to` are the pixels
// the caller already drew with, so the curve meets them exactly. False when a point can't be drawn:
// the caller then draws its straight line, and ignores what was appended.
template <typename At, typename Project>
[[nodiscard]] bool appendCurve(PixelPoint from, PixelPoint to, const At& at, const Project& project, std::vector<PixelPoint>& out) {
    struct Bisect {
        const At& at;
        const Project& project;
        std::vector<PixelPoint>& out;
        bool operator()(double f0, PixelPoint p0, double f1, PixelPoint p1, int depth) const {
            const double middle = (f0 + f1) / 2;
            const PixelPoint onCurve = project(at(middle));
            if (!drawable(onCurve)) return false;
            // Across the chord only: along it, the projection spaces points unevenly even on a straight line.
            const double dx = (p1.x - p0.x).value;
            const double dy = (p1.y - p0.y).value;
            const double ox = (onCurve.x - p0.x).value;
            const double oy = (onCurve.y - p0.y).value;
            const double length = std::hypot(dx, dy);
            const Pixels sag{length > 0 ? std::abs(dx * oy - dy * ox) / length : std::hypot(ox, oy)};
            if (depth < maximumCurveDepth && sag > curveTolerance) {
                return (*this)(f0, p0, middle, onCurve, depth + 1) && (*this)(middle, onCurve, f1, p1, depth + 1);
            }
            out.push_back(p1);
            return true;
        }
    };
    return drawable(from) && drawable(to) && Bisect{at, project, out}(0, from, 1, to, 0);
}

}  // namespace ew