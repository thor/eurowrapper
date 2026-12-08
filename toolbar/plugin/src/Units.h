#pragma once

#include <compare>

namespace ew {

template <typename Tag>
struct Quantity {
    double value{};

    constexpr Quantity() = default;
    constexpr explicit Quantity(double v) : value{v} {}

    constexpr auto operator<=>(const Quantity&) const = default;
    constexpr Quantity operator+(Quantity other) const { return Quantity{value + other.value}; }
    constexpr Quantity operator-(Quantity other) const { return Quantity{value - other.value}; }
    constexpr Quantity operator*(double factor) const { return Quantity{value * factor}; }
    constexpr Quantity operator/(double divisor) const { return Quantity{value / divisor}; }
};

using Metres = Quantity<struct MetresTag>;
using Pixels = Quantity<struct PixelsTag>;
using Degrees = Quantity<struct DegreesTag>;
using PixelsPerMetre = Quantity<struct PixelsPerMetreTag>;

constexpr Metres operator/(Pixels pixels, PixelsPerMetre scale) { return Metres{pixels.value / scale.value}; }

struct LatLon {
    Degrees latitude;
    Degrees longitude;

    constexpr bool operator==(const LatLon&) const = default;
};

}  // namespace ew
