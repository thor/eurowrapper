#pragma once

#include "Units.h"

#include <numbers>
#include <string>
#include <string_view>

namespace ew {

enum class ProjectionMode {
    Flat,           // EuroScope's own: equirectangular, true only along the .dcenter latitude
    Stereographic,  // conformal: headings and angles are true everywhere, circles stay circles
};

[[nodiscard]] std::string_view describe(ProjectionMode mode);

// EuroScope's map plane: nautical miles east (x) and north (y) of the .dcenter point.
struct PlaneNm {
    double x;
    double y;
};

// EuroScope's flat projection maps one degree of latitude to 60 NM; this radius keeps the same scale
// at the centre, so switching projection doesn't change the zoom.
inline constexpr double earthRadiusNm = 60.0 * 180.0 / std::numbers::pi;

// Stereographic projection centred on EuroScope's .dcenter point.
class Stereographic {
public:
    explicit Stereographic(LatLon centre);

    [[nodiscard]] PlaneNm forward(LatLon point) const;
    [[nodiscard]] LatLon inverse(PlaneNm point) const;
    [[nodiscard]] LatLon centre() const { return centre_; }

private:
    LatLon centre_;
    double sinCentreLatitude_;
    double cosCentreLatitude_;
};

// A position in sector-file notation, as EuroScope's ".dcenter <lat>,<lon>" takes it:
// N059.11.38.040,E011.06.01.440.
[[nodiscard]] std::string sectorCoordinate(LatLon point);

}  // namespace ew
