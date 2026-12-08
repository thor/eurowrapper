#pragma once

#include "Units.h"

namespace ew {

// The Earth's magnetic field by the World Magnetic Model WMM2025 (NOAA NCEI and the British
// Geological Survey), valid 2025.0 to 2030.0; outside that it extrapolates, ever less exactly.
struct MagneticField {
    double northNt;  // X
    double eastNt;   // Y
    double downNt;   // Z
    Degrees declination;  // magnetic north east of true north
};

// At `position` (WGS84), `heightKm` above the ellipsoid, on `decimalYear` (2026.5 is mid-2026).
[[nodiscard]] MagneticField magneticField(LatLon position, double decimalYear, double heightKm = 0);

// The year with its elapsed fraction, from a UTC calendar date and time.
[[nodiscard]] double decimalYear(int year, int month, int day, int hour = 0, int minute = 0);

}  // namespace ew
