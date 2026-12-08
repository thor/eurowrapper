#include "Magnetic.h"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <numbers>

namespace ew {

namespace {

// WMM2025 as NOAA NCEI publishes it (WMM.COF, 11/13/2024): degree n, order m, g and h in nT at
// 2025.0, and their secular variation in nT per year.
struct Coefficient {
    int n, m;
    double g, h, gDot, hDot;
};
constexpr double epoch = 2025.0;
constexpr int maxDegree = 12;
constexpr std::array<Coefficient, 90> coefficients{{
    {1, 0, -29351.8, 0.0, 12.0, 0.0},
    {1, 1, -1410.8, 4545.4, 9.7, -21.5},
    {2, 0, -2556.6, 0.0, -11.6, 0.0},
    {2, 1, 2951.1, -3133.6, -5.2, -27.7},
    {2, 2, 1649.3, -815.1, -8.0, -12.1},
    {3, 0, 1361.0, 0.0, -1.3, 0.0},
    {3, 1, -2404.1, -56.6, -4.2, 4.0},
    {3, 2, 1243.8, 237.5, 0.4, -0.3},
    {3, 3, 453.6, -549.5, -15.6, -4.1},
    {4, 0, 895.0, 0.0, -1.6, 0.0},
    {4, 1, 799.5, 278.6, -2.4, -1.1},
    {4, 2, 55.7, -133.9, -6.0, 4.1},
    {4, 3, -281.1, 212.0, 5.6, 1.6},
    {4, 4, 12.1, -375.6, -7.0, -4.4},
    {5, 0, -233.2, 0.0, 0.6, 0.0},
    {5, 1, 368.9, 45.4, 1.4, -0.5},
    {5, 2, 187.2, 220.2, 0.0, 2.2},
    {5, 3, -138.7, -122.9, 0.6, 0.4},
    {5, 4, -142.0, 43.0, 2.2, 1.7},
    {5, 5, 20.9, 106.1, 0.9, 1.9},
    {6, 0, 64.4, 0.0, -0.2, 0.0},
    {6, 1, 63.8, -18.4, -0.4, 0.3},
    {6, 2, 76.9, 16.8, 0.9, -1.6},
    {6, 3, -115.7, 48.8, 1.2, -0.4},
    {6, 4, -40.9, -59.8, -0.9, 0.9},
    {6, 5, 14.9, 10.9, 0.3, 0.7},
    {6, 6, -60.7, 72.7, 0.9, 0.9},
    {7, 0, 79.5, 0.0, -0.0, 0.0},
    {7, 1, -77.0, -48.9, -0.1, 0.6},
    {7, 2, -8.8, -14.4, -0.1, 0.5},
    {7, 3, 59.3, -1.0, 0.5, -0.8},
    {7, 4, 15.8, 23.4, -0.1, 0.0},
    {7, 5, 2.5, -7.4, -0.8, -1.0},
    {7, 6, -11.1, -25.1, -0.8, 0.6},
    {7, 7, 14.2, -2.3, 0.8, -0.2},
    {8, 0, 23.2, 0.0, -0.1, 0.0},
    {8, 1, 10.8, 7.1, 0.2, -0.2},
    {8, 2, -17.5, -12.6, 0.0, 0.5},
    {8, 3, 2.0, 11.4, 0.5, -0.4},
    {8, 4, -21.7, -9.7, -0.1, 0.4},
    {8, 5, 16.9, 12.7, 0.3, -0.5},
    {8, 6, 15.0, 0.7, 0.2, -0.6},
    {8, 7, -16.8, -5.2, -0.0, 0.3},
    {8, 8, 0.9, 3.9, 0.2, 0.2},
    {9, 0, 4.6, 0.0, -0.0, 0.0},
    {9, 1, 7.8, -24.8, -0.1, -0.3},
    {9, 2, 3.0, 12.2, 0.1, 0.3},
    {9, 3, -0.2, 8.3, 0.3, -0.3},
    {9, 4, -2.5, -3.3, -0.3, 0.3},
    {9, 5, -13.1, -5.2, 0.0, 0.2},
    {9, 6, 2.4, 7.2, 0.3, -0.1},
    {9, 7, 8.6, -0.6, -0.1, -0.2},
    {9, 8, -8.7, 0.8, 0.1, 0.4},
    {9, 9, -12.9, 10.0, -0.1, 0.1},
    {10, 0, -1.3, 0.0, 0.1, 0.0},
    {10, 1, -6.4, 3.3, 0.0, 0.0},
    {10, 2, 0.2, 0.0, 0.1, -0.0},
    {10, 3, 2.0, 2.4, 0.1, -0.2},
    {10, 4, -1.0, 5.3, -0.0, 0.1},
    {10, 5, -0.6, -9.1, -0.3, -0.1},
    {10, 6, -0.9, 0.4, 0.0, 0.1},
    {10, 7, 1.5, -4.2, -0.1, 0.0},
    {10, 8, 0.9, -3.8, -0.1, -0.1},
    {10, 9, -2.7, 0.9, -0.0, 0.2},
    {10, 10, -3.9, -9.1, -0.0, -0.0},
    {11, 0, 2.9, 0.0, 0.0, 0.0},
    {11, 1, -1.5, 0.0, -0.0, -0.0},
    {11, 2, -2.5, 2.9, 0.0, 0.1},
    {11, 3, 2.4, -0.6, 0.0, -0.0},
    {11, 4, -0.6, 0.2, 0.0, 0.1},
    {11, 5, -0.1, 0.5, -0.1, -0.0},
    {11, 6, -0.6, -0.3, 0.0, -0.0},
    {11, 7, -0.1, -1.2, -0.0, 0.1},
    {11, 8, 1.1, -1.7, -0.1, -0.0},
    {11, 9, -1.0, -2.9, -0.1, 0.0},
    {11, 10, -0.2, -1.8, -0.1, 0.0},
    {11, 11, 2.6, -2.3, -0.1, 0.0},
    {12, 0, -2.0, 0.0, 0.0, 0.0},
    {12, 1, -0.2, -1.3, 0.0, -0.0},
    {12, 2, 0.3, 0.7, -0.0, 0.0},
    {12, 3, 1.2, 1.0, -0.0, -0.1},
    {12, 4, -1.3, -1.4, -0.0, 0.1},
    {12, 5, 0.6, -0.0, -0.0, -0.0},
    {12, 6, 0.6, 0.6, 0.1, -0.0},
    {12, 7, 0.5, -0.1, -0.0, -0.0},
    {12, 8, -0.1, 0.8, 0.0, 0.0},
    {12, 9, -0.4, 0.1, 0.0, -0.0},
    {12, 10, -0.2, -1.0, -0.1, -0.0},
    {12, 11, -1.3, 0.1, -0.0, 0.0},
    {12, 12, -0.7, 0.2, -0.1, -0.1},
}};

constexpr double referenceRadiusKm = 6371.2;
constexpr double wgs84SemiMajorKm = 6378.137;
constexpr double wgs84Flattening = 1 / 298.257223563;
constexpr double radiansPerDegree = std::numbers::pi / 180.0;

constexpr int index(int n, int m) { return n * (n + 1) / 2 + m; }
constexpr int terms = index(maxDegree, maxDegree) + 1;

}  // namespace

// The WMM technical report's algorithm, as NOAA's own software does it: geocentric spherical
// coordinates, Schmidt semi-normalised associated Legendre functions, the field's spherical
// components, then rotated back to the ellipsoid's north and down.
MagneticField magneticField(LatLon position, double decimalYear, double heightKm) {
    const double latitude = position.latitude.value * radiansPerDegree;
    const double longitude = position.longitude.value * radiansPerDegree;

    const double eccentricitySquared = wgs84Flattening * (2 - wgs84Flattening);
    const double sinLatitude = std::sin(latitude);
    const double cosLatitude = std::cos(latitude);
    const double primeVertical = wgs84SemiMajorKm / std::sqrt(1 - eccentricitySquared * sinLatitude * sinLatitude);
    const double xp = (primeVertical + heightKm) * cosLatitude;
    const double zp = (primeVertical * (1 - eccentricitySquared) + heightKm) * sinLatitude;
    const double radius = std::hypot(xp, zp);
    const double geocentricLatitude = std::asin(zp / radius);

    // Legendre functions of sin(geocentric latitude), and their derivatives by latitude.
    const double x = std::sin(geocentricLatitude);
    const double z = std::sqrt((1 - x) * (1 + x));
    std::array<double, terms> p{};
    std::array<double, terms> dp{};
    p[0] = 1;
    for (int n = 1; n <= maxDegree; ++n) {
        for (int m = 0; m <= n; ++m) {
            const int i = index(n, m);
            if (n == m) {
                p[i] = z * p[index(n - 1, m - 1)];
                dp[i] = z * dp[index(n - 1, m - 1)] + x * p[index(n - 1, m - 1)];
            } else if (n == 1 && m == 0) {
                p[i] = x * p[0];
                dp[i] = x * dp[0] - z * p[0];
            } else {
                const double k = n == 1 ? 0.0 : static_cast<double>((n - 1) * (n - 1) - m * m) / ((2 * n - 1) * (2 * n - 3));
                const double twoBack = n >= m + 2 ? p[index(n - 2, m)] : 0.0;
                const double twoBackDerivative = n >= m + 2 ? dp[index(n - 2, m)] : 0.0;
                p[i] = x * p[index(n - 1, m)] - k * twoBack;
                dp[i] = x * dp[index(n - 1, m)] - z * p[index(n - 1, m)] - k * twoBackDerivative;
            }
        }
    }
    std::array<double, terms> schmidt{};
    schmidt[0] = 1;
    for (int n = 1; n <= maxDegree; ++n) {
        schmidt[index(n, 0)] = schmidt[index(n - 1, 0)] * (2 * n - 1) / n;
        for (int m = 1; m <= n; ++m) {
            schmidt[index(n, m)] = schmidt[index(n, m - 1)] * std::sqrt(static_cast<double>((n - m + 1) * (m == 1 ? 2 : 1)) / (n + m));
        }
    }
    for (int i = 0; i < terms; ++i) {
        p[i] *= schmidt[i];
        dp[i] *= -schmidt[i];
    }

    const double years = decimalYear - epoch;
    double north = 0, east = 0, down = 0;
    for (const Coefficient& c : coefficients) {
        const double g = c.g + years * c.gDot;
        const double h = c.h + years * c.hDot;
        const double radiusPower = std::pow(referenceRadiusKm / radius, c.n + 2);
        const double cosM = std::cos(c.m * longitude);
        const double sinM = std::sin(c.m * longitude);
        const int i = index(c.n, c.m);
        down -= radiusPower * (g * cosM + h * sinM) * (c.n + 1) * p[i];
        east += radiusPower * (g * sinM - h * cosM) * c.m * p[i];
        north -= radiusPower * (g * cosM + h * sinM) * dp[i];
    }
    // At the poles east is undefined; WMM's own software takes its limit the same way.
    east /= std::max(std::cos(geocentricLatitude), 1e-12);

    const double psi = geocentricLatitude - latitude;
    const double northEllipsoidal = north * std::cos(psi) - down * std::sin(psi);
    const double downEllipsoidal = north * std::sin(psi) + down * std::cos(psi);
    return {
        .northNt = northEllipsoidal,
        .eastNt = east,
        .downNt = downEllipsoidal,
        .declination = Degrees{std::atan2(east, northEllipsoidal) / radiansPerDegree},
    };
}

double decimalYear(int year, int month, int day, int hour, int minute) {
    using namespace std::chrono;
    const sys_days date{std::chrono::year{year} / month / day};
    const sys_days start{std::chrono::year{year} / January / 1};
    const sys_days next{std::chrono::year{year + 1} / January / 1};
    const double days = (date - start).count() + (hour * 60 + minute) / 1440.0;
    return year + days / (next - start).count();
}

}  // namespace ew