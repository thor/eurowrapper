#include "../src/Channel.h"
#include "../src/CodePatch.h"
#include "../src/Command.h"
#include "../src/Geo.h"
#include "../src/Projection.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <format>
#include <string>
#include <utility>
#include <functional>
#include <iostream>
#include <numbers>
#include <source_location>
#include <string_view>
#include <vector>

namespace {

int failures = 0;

void expect(bool condition, std::string_view what, std::source_location where = std::source_location::current()) {
    if (condition) return;
    ++failures;
    std::cerr << where.file_name() << ':' << where.line() << ": " << what << '\n';
}

bool approximately(double a, double b, double tolerance = 1e-9) { return std::abs(a - b) <= tolerance; }

std::optional<ew::Command> commandOf(const std::optional<ew::ParseResult>& result) {
    if (result && result->has_value()) return **result;
    return std::nullopt;
}

bool isError(const std::optional<ew::ParseResult>& result) { return result && !result->has_value(); }

using namespace ew;

void ignoresOtherCommands() {
    expect(!parseCommand(".dcenter ENGM"), "other dot commands are not ours");
    expect(!parseCommand(".ewx view 1 2 3"), "prefix must be a whole word");
    expect(!parseCommand(""), "empty line");
}

void parsesView() {
    const auto result = parseCommand("  .ew   view 60.1939 11.1004 0.221  ");
    const auto command = commandOf(result);
    expect(command && std::holds_alternative<ShowView>(*command), "view parses");
    if (!command) return;
    const View expected{.centre = {Degrees{60.1939}, Degrees{11.1004}}, .scale = PixelsPerMetre{0.221}, .reserves = std::nullopt};
    expect(std::get<ShowView>(*command).view == expected, "view values");
}

void parsesViewWithReserves() {
    const auto command = commandOf(parseCommand(".ew view 60 11 0.2 24 95"));
    expect(command && std::get<ShowView>(*command).view.reserves == Reserves{Pixels{24}, Pixels{95}}, "reserves");
}

void parsesReleaseAndStatus() {
    const auto release = commandOf(parseCommand(".ew release"));
    expect(release && std::holds_alternative<ReleaseView>(*release), "release");
    const auto status = commandOf(parseCommand(".ew status"));
    expect(status && std::holds_alternative<ReportStatus>(*status), "status");
}

void parsesCentreAndReady() {
    const auto centre = commandOf(parseCommand(".ew dcenter engm"));
    expect(centre && std::get<CentreProjection>(*centre) == CentreProjection{"ENGM"}, "dcenter upper-cases the airport");
    const auto ready = commandOf(parseCommand(".ew ready"));
    expect(ready && std::holds_alternative<QueryReady>(*ready), "ready");
}

void channelRoundTrip() {
    std::string received;
    const Channel channel{[&received](std::string_view text) {
        received = text;
        return protocol::Reply::Ok;
    }};
    const std::wstring title = std::format(L"{}{}", protocol::windowTitlePrefix, GetCurrentProcessId());
    const HWND window = FindWindowExW(HWND_MESSAGE, nullptr, std::wstring{protocol::windowClass}.c_str(), title.c_str());
    expect(window != nullptr, "channel window is findable by class and process id");
    if (!window) return;

    std::string text = ".ew ready";
    COPYDATASTRUCT data{.dwData = protocol::copyDataTag, .cbData = static_cast<DWORD>(text.size()), .lpData = text.data()};
    const auto reply = SendMessageW(window, WM_COPYDATA, 0, reinterpret_cast<LPARAM>(&data));
    expect(reply == std::to_underlying(protocol::Reply::Ok) && received == text, "channel delivers text and returns the reply");

    data.dwData = 0;
    expect(SendMessageW(window, WM_COPYDATA, 0, reinterpret_cast<LPARAM>(&data)) == 0, "untagged messages are ignored");
}

void rejectsMalformedCommands() {
    for (const std::string_view line : {".ew", ".ew view", ".ew view 60 11", ".ew view a 11 0.2", ".ew view 60 11 0.2 24",
                                        ".ew view 60 11 0", ".ew view 91 11 0.2", ".ew view 60 181 0.2",
                                        ".ew view 60 11 0.2 -1 0", ".ew status now", ".ew zoom", ".ew dcenter",
                                        ".ew dcenter EN", ".ew dcenter ENGMX", ".ew dcenter EN-M", ".ew ready now", ".ew projection",
                                        ".ew projection mercator", ".ew projection stereo flat"}) {
        expect(isError(parseCommand(line)), line);
    }
}

void centresViewWithoutReserves() {
    const View view{.centre = {Degrees{60}, Degrees{11}}, .scale = PixelsPerMetre{0.25}, .reserves = std::nullopt};
    const PixelRect radar{Pixels{0}, Pixels{0}, Pixels{1000}, Pixels{500}};
    const GeoArea area = displayArea(view, {}, radar);
    const double halfLat = 1000.0 / 110574.0;
    expect(approximately(area.southWest.latitude.value, 60 - halfLat) && approximately(area.northEast.latitude.value, 60 + halfLat), "latitude span");
    const double halfLon = 2000.0 / (111320.0 * std::cos(60 * 3.14159265358979323846 / 180));
    expect(approximately(area.southWest.longitude.value, 11 - halfLon) && approximately(area.northEast.longitude.value, 11 + halfLon), "longitude span");
}

void keepsCentreBetweenReserves() {
    const View view{.centre = {Degrees{60}, Degrees{11}}, .scale = PixelsPerMetre{0.5}, .reserves = std::nullopt};
    const PixelRect radar{Pixels{100}, Pixels{50}, Pixels{500}, Pixels{550}};
    const GeoArea area = displayArea(view, {Pixels{100}, Pixels{0}}, radar);
    const double above = (100 + 200) / 0.5 / 110574.0;
    const double below = 200 / 0.5 / 110574.0;
    expect(approximately(area.northEast.latitude.value, 60 + above) && approximately(area.southWest.latitude.value, 60 - below), "asymmetric reserves");
}

void parsesProjection() {
    const auto stereo = commandOf(parseCommand(".ew projection stereo"));
    expect(stereo && std::get<SetProjection>(*stereo).mode == ProjectionMode::Stereographic, "projection stereo");
    const auto flat = commandOf(parseCommand(".ew projection flat"));
    expect(flat && std::get<SetProjection>(*flat).mode == ProjectionMode::Flat, "projection flat");
}

constexpr double radiansPerDegree = std::numbers::pi / 180.0;
const LatLon gardermoen{Degrees{60.1939}, Degrees{11.1004}};
const LatLon tromso{Degrees{69.6833}, Degrees{18.9189}};

// The spherical direct problem, as EuroScope's CEuroScopeCoord::Move solves it.
LatLon moved(LatLon from, double bearingDegrees, double distanceNm) {
    const double latitude = from.latitude.value * radiansPerDegree;
    const double bearing = bearingDegrees * radiansPerDegree;
    const double angle = distanceNm / earthRadiusNm;
    const double newLatitude = std::asin(std::sin(latitude) * std::cos(angle) + std::cos(latitude) * std::sin(angle) * std::cos(bearing));
    const double deltaLongitude = std::atan2(std::sin(bearing) * std::sin(angle) * std::cos(latitude),
                                             std::cos(angle) - std::sin(latitude) * std::sin(newLatitude));
    return {Degrees{newLatitude / radiansPerDegree}, Degrees{from.longitude.value + deltaLongitude / radiansPerDegree}};
}

double greatCircleNm(LatLon a, LatLon b) {
    const double la = a.latitude.value * radiansPerDegree, lb = b.latitude.value * radiansPerDegree;
    const double dLat = lb - la, dLon = (b.longitude.value - a.longitude.value) * radiansPerDegree;
    const double h = std::pow(std::sin(dLat / 2), 2) + std::cos(la) * std::cos(lb) * std::pow(std::sin(dLon / 2), 2);
    return 2 * earthRadiusNm * std::asin(std::sqrt(h));
}

void stereographicMatchesFlatScaleAtCentre() {
    const Stereographic projection{gardermoen};
    const PlaneNm centre = projection.forward(gardermoen);
    expect(approximately(centre.x, 0) && approximately(centre.y, 0), "centre maps to the origin");
    const PlaneNm north = projection.forward({gardermoen.latitude + Degrees{1.0 / 600}, gardermoen.longitude});
    expect(approximately(north.y, 0.1, 1e-6), "0.1 NM north is 0.1 NM up, as in EuroScope's flat projection");
    const double eastDegrees = 0.1 / (60 * std::cos(gardermoen.latitude.value * radiansPerDegree));
    const PlaneNm east = projection.forward({gardermoen.latitude, gardermoen.longitude + Degrees{eastDegrees}});
    expect(approximately(east.x, 0.1, 1e-6), "0.1 NM east is 0.1 NM right");
}

void stereographicRoundTrips() {
    for (const LatLon centre : {gardermoen, LatLon{Degrees{-33.9}, Degrees{151.2}}, LatLon{Degrees{0}, Degrees{179.5}}}) {
        const Stereographic projection{centre};
        for (double dLat = -30; dLat <= 30; dLat += 7.5) {
            for (double dLon = -40; dLon <= 40; dLon += 10) {
                const double latitude = std::clamp(centre.latitude.value + dLat, -89.0, 89.0);
                double longitude = centre.longitude.value + dLon;
                if (longitude > 180) longitude -= 360;
                const LatLon back = projection.inverse(projection.forward({Degrees{latitude}, Degrees{longitude}}));
                expect(approximately(back.latitude.value, latitude, 1e-9) && approximately(back.longitude.value, longitude, 1e-9),
                       std::format("round trip {} {} around {} {}", latitude, longitude, centre.latitude.value, centre.longitude.value));
            }
        }
    }
}

void stereographicKeepsHeadingsFarFromCentre() {
    const Stereographic projection{gardermoen};
    const PlaneNm origin = projection.forward(tromso);
    const auto screenBearing = [&](double bearing) {
        const PlaneNm to = projection.forward(moved(tromso, bearing, 0.01));
        return std::atan2(to.x - origin.x, to.y - origin.y) / radiansPerDegree;
    };
    const double north = screenBearing(0);
    for (double bearing = 0; bearing < 360; bearing += 15) {
        const double drawn = std::remainder(screenBearing(bearing) - north, 360.0);
        expect(std::abs(std::remainder(drawn - bearing, 360.0)) < 0.01, std::format("bearing {} drawn as {}", bearing, drawn));
    }
}

void stereographicRadiusFollowsDistance() {
    const PlaneNm distant = Stereographic{gardermoen}.forward(tromso);
    const double angle = greatCircleNm(gardermoen, tromso) / earthRadiusNm;
    expect(approximately(std::hypot(distant.x, distant.y), 2 * earthRadiusNm * std::tan(angle / 2), 1e-6), "radius is 2R tan(c/2)");
}

void stereographicStaysFiniteAtAntipode() {
    const PlaneNm antipode = Stereographic{gardermoen}.forward({Degrees{-60.1939}, Degrees{-168.8996}});
    expect(std::isfinite(antipode.x) && std::isfinite(antipode.y) && std::hypot(antipode.x, antipode.y) < 1e6, "antipode is finite");
}

void equirectangularIsEuroScopes() {
    const Equirectangular projection{gardermoen};
    const LatLon point{Degrees{60.5}, Degrees{12.0}};
    const PlaneNm plane = projection.forward(point);
    expect(approximately(plane.x, (12.0 - 11.1004) * 60 * std::cos(60.1939 * radiansPerDegree)) &&
               approximately(plane.y, (60.5 - 60.1939) * 60),
           "GetAsChxCoord's formula");
    const LatLon back = projection.inverse(plane);
    expect(approximately(back.latitude.value, 60.5) && approximately(back.longitude.value, 12.0), "LoadFromScreenCoord's formula");
}

void framesSurviveProjectionChange() {
    const MapProjection flat{ProjectionMode::Flat, gardermoen};
    const MapProjection stereo{ProjectionMode::Stereographic, gardermoen};
    const LatLon southWest{Degrees{66}, Degrees{10}};
    const LatLon northEast{Degrees{71}, Degrees{26}};
    const PlaneFrame frame = frameOf(flat, southWest, northEast);

    const auto [flatSouthWest, flatNorthEast] = cornersOf(flat, frame);
    expect(approximately(flatSouthWest.latitude.value, 66) && approximately(flatNorthEast.longitude.value, 26), "same projection, same corners");

    const auto [stereoSouthWest, stereoNorthEast] = cornersOf(stereo, frame);
    const PlaneNm low = stereo.forward(stereoSouthWest);
    const PlaneNm high = stereo.forward(stereoNorthEast);
    const PlaneNm centre = stereo.forward(frame.centre);
    expect(approximately((low.x + high.x) / 2, centre.x, 1e-6) && approximately((low.y + high.y) / 2, centre.y, 1e-6),
           "centre stays the centre");
    expect(approximately((high.x - low.x) / 2, frame.halfWidthNm, 1e-6) && approximately((high.y - low.y) / 2, frame.halfHeightNm, 1e-6),
           "size stays the size");
}

void centresViewInStereographicPlane() {
    const View view{.centre = tromso, .scale = PixelsPerMetre{0.004}, .reserves = std::nullopt};
    const PixelRect radar{Pixels{0}, Pixels{0}, Pixels{1200}, Pixels{1000}};
    const MapProjection stereo{ProjectionMode::Stereographic, gardermoen};
    const GeoArea area = displayArea(view, {}, radar, stereo);
    const PlaneNm low = stereo.forward(area.southWest);
    const PlaneNm high = stereo.forward(area.northEast);
    const PlaneNm centre = stereo.forward(tromso);
    expect(approximately((low.x + high.x) / 2, centre.x, 1e-6) && approximately((low.y + high.y) / 2, centre.y, 1e-6),
           "Tromsø in the middle of the plane rectangle");
    const double metresPerNm = 110574.0 / 60;
    expect(approximately(high.x - low.x, 1200 / 0.004 / metresPerNm, 1e-6) && approximately(high.y - low.y, 1000 / 0.004 / metresPerNm, 1e-6),
           "the flat framing's scale");
}

void formatsSectorCoordinates() {
    expect(sectorCoordinate(gardermoen) == "N060.11.38.040,E011.06.01.440", sectorCoordinate(gardermoen));
    const LatLon santiago{Degrees{-33.5}, Degrees{-70.25}};
    expect(sectorCoordinate(santiago) == "S033.30.00.000,W070.15.00.000", sectorCoordinate(santiago));
    const LatLon carry{Degrees{59.9999999}, Degrees{0}};
    expect(sectorCoordinate(carry) == "N060.00.00.000,E000.00.00.000", sectorCoordinate(carry));
}

void matchesRelocatedCode() {
    constexpr std::array<std::uint8_t, 6> original{0xA1, 0x10, 0x00, 0x40, 0x00, 0xC3};
    constexpr std::array<std::size_t, 1> relocations{1};
    const CodeSite site{.rva = 0, .original = original, .relocations = relocations};
    constexpr std::array<std::uint8_t, 6> moved{0xA1, 0x10, 0x00, 0x41, 0x00, 0xC3};
    expect(matchesOriginal(original, site, 0), "unmoved image");
    expect(matchesOriginal(moved, site, 0x10000), "image loaded 0x10000 higher");
    expect(!matchesOriginal(moved, site, 0), "relocated operand must follow the delta");
    constexpr std::array<std::uint8_t, 6> hooked{0xE9, 0x10, 0x00, 0x40, 0x00, 0xC3};
    expect(!matchesOriginal(hooked, site, 0), "someone else's hook");
    expect(!matchesOriginal(std::span{original}.first(5), site, 0), "wrong length");
}

void encodesJumps() {
    expect(jumpInstruction(0x1000, 0x2000) == std::array<std::uint8_t, 5>{0xE9, 0xFB, 0x0F, 0x00, 0x00}, "forward jump");
    expect(jumpInstruction(0x2000, 0x1000) == std::array<std::uint8_t, 5>{0xE9, 0xFB, 0xEF, 0xFF, 0xFF}, "backward jump");
}

}  // namespace

int main() {
    const std::vector<std::function<void()>> tests{ignoresOtherCommands, parsesView,  parsesViewWithReserves,
                                                    parsesReleaseAndStatus, parsesCentreAndReady, channelRoundTrip, rejectsMalformedCommands,
                                                    centresViewWithoutReserves, keepsCentreBetweenReserves, parsesProjection,
                                                    stereographicMatchesFlatScaleAtCentre, stereographicRoundTrips,
                                                    stereographicKeepsHeadingsFarFromCentre, stereographicRadiusFollowsDistance,
                                                    stereographicStaysFiniteAtAntipode, formatsSectorCoordinates, matchesRelocatedCode,
                                                    encodesJumps, equirectangularIsEuroScopes, framesSurviveProjectionChange,
                                                    centresViewInStereographicPlane};
    for (const auto& test : tests) test();
    std::cout << (failures ? "FAILED" : "all tests passed") << " (" << tests.size() << " tests, " << failures << " failures)\n";
    return failures ? 1 : 0;
}
