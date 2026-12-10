#include "../src/Channel.h"
#include "../src/CodePatch.h"
#include "../src/Command.h"
#include "../src/Curve.h"
#include "../src/ExeMagnetic.h"
#include "../src/ExeProjection.h"
#include "../src/Geo.h"
#include "../src/Magnetic.h"
#include "../src/Projection.h"
#include "../src/SdkMagnetic.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <format>
#include <string>
#include <utility>
#include <functional>
#include <iostream>
#include <limits>
#include <numbers>
#include <source_location>
#include <string_view>
#include <tuple>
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
                                        ".ew projection mercator", ".ew projection stereo flat", ".ew projection stereo", ".ew statusline",
                                        ".ew statusline off", ".ew statusline Hidden", ".ew statusline hidden shown"}) {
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

void parsesStatusLine() {
    for (const auto& [line, mode] : {std::pair{".ew statusline shown", StatusLine::Shown},
                                     std::pair{".ew statusline chatonly", StatusLine::ChatOnly},
                                     std::pair{".ew statusline hidden", StatusLine::Hidden}}) {
        const auto command = commandOf(parseCommand(line));
        expect(command && std::get<SetStatusLine>(*command).mode == mode, line);
    }
    // The values the patched EuroScope.exe takes.
    expect(std::to_underlying(StatusLine::Shown) == 1 && std::to_underlying(StatusLine::ChatOnly) == 2 &&
               std::to_underlying(StatusLine::Hidden) == 3,
           "status line modes match the patch");
}

void parsesCurve() {
    const auto report = commandOf(parseCommand(".ew curve"));
    expect(report && std::holds_alternative<ReportCurves>(*report), "curve alone reports");
    const auto maps = commandOf(parseCommand(".ew curve maps off"));
    expect(maps && std::get<SetCurve>(*maps) == SetCurve{CurveTool::Maps, false}, "curve maps off");
    const auto all = commandOf(parseCommand(".ew curve all on"));
    expect(all && std::get<SetCurve>(*all) == SetCurve{std::nullopt, true}, "curve all on");
    for (const CurveTool tool : curveTools) {
        const auto named = commandOf(parseCommand(std::format(".ew curve {} on", describe(tool))));
        expect(named && std::get<SetCurve>(*named) == SetCurve{tool, true}, describe(tool));
    }
    expect(isError(parseCommand(".ew curve maps")), "curve needs on or off");
    expect(isError(parseCommand(".ew curve rings on")), "unknown tool");
    expect(isError(parseCommand(".ew curve maps yes")), "on or off only");
}

constexpr double radiansPerDegree = std::numbers::pi / 180.0;
const LatLon gardermoen{Degrees{60.1939}, Degrees{11.1004}};
const LatLon tromso{Degrees{69.6833}, Degrees{18.9189}};

LatLon moved(LatLon from, double bearingDegrees, double distanceNm);
double greatCircleNm(LatLon a, LatLon b);

bool samePosition(LatLon a, LatLon b, double tolerance = 1e-9) {
    return std::abs(a.latitude.value - b.latitude.value) <= tolerance &&
           std::abs(std::remainder(a.longitude.value - b.longitude.value, 360.0)) <= tolerance;
}

void interpolatesGreatCircles() {
    const LatLon a{Degrees{0}, Degrees{0}};
    const LatLon b{Degrees{0}, Degrees{90}};
    expect(samePosition(greatCircleAt(a, b, 0), a) && samePosition(greatCircleAt(a, b, 1), b), "great circle ends");
    expect(samePosition(greatCircleAt(a, b, 0.5), {Degrees{0}, Degrees{45}}), "along the equator");
    // Across the antimeridian, the short way.
    const LatLon west{Degrees{10}, Degrees{170}};
    const LatLon east{Degrees{10}, Degrees{-170}};
    const LatLon middle = greatCircleAt(west, east, 0.5);
    expect(std::abs(std::remainder(middle.longitude.value - 180, 360.0)) <= 1e-9 && middle.latitude.value > 10, "antimeridian, bulging poleward");
    // Every point is on the great circle: the distances add up.
    for (const double f : {0.1, 0.37, 0.8}) {
        const LatLon point = greatCircleAt(gardermoen, tromso, f);
        expect(approximately(greatCircleNm(gardermoen, point) + greatCircleNm(point, tromso), greatCircleNm(gardermoen, tromso), 1e-6),
               "on the great circle");
        expect(approximately(greatCircleNm(gardermoen, point), f * greatCircleNm(gardermoen, tromso), 1e-6), "at its fraction");
    }
}

void interpolatesParallels() {
    const LatLon a{Degrees{82}, Degrees{0}};
    const LatLon b{Degrees{82}, Degrees{30}};
    expect(sameLatitude(a, b) && !sameLatitude(a, {Degrees{82.001}, Degrees{30}}), "same latitude");
    expect(samePosition(parallelAt(a, b, 0.5), {Degrees{82}, Degrees{15}}), "along the parallel");
    expect(samePosition(parallelAt({Degrees{70}, Degrees{170}}, {Degrees{70}, Degrees{-170}}, 0.5), {Degrees{70}, Degrees{180}}),
           "the short way round");
}

// BOAS's 82 N line from 000 to 030 E (TopSkyMapsLocal.txt), drawn around Gardermoen at 0.05 NM a pixel.
void bendsLinesInPixels() {
    const Stereographic projection{gardermoen};
    constexpr double pixelsPerNm = 20;
    const auto toPixels = [&](LatLon point) {
        const PlaneNm plane = projection.forward(point);
        return PixelPoint{Pixels{plane.x * pixelsPerNm}, Pixels{-plane.y * pixelsPerNm}};
    };
    const auto toPlane = [&](Pixels x, Pixels y) { return PlaneNm{x.value / pixelsPerNm, -y.value / pixelsPerNm}; };
    const LatLon a{Degrees{82}, Degrees{0}};
    const LatLon b{Degrees{82}, Degrees{30}};
    std::vector<PixelPoint> curve;
    expect(appendCurve(toPixels(a), toPixels(b), [&](double f) { return parallelAt(a, b, f); }, toPixels, curve), "the parallel is drawable");
    expect(curve.size() > 2 && curve.size() <= 1024, std::format("the parallel is split ({} pieces)", curve.size()));
    expect(approximately(curve.back().x.value, toPixels(b).x.value) && approximately(curve.back().y.value, toPixels(b).y.value),
           "ends on the given end");
    PixelPoint previous = toPixels(a);
    for (const PixelPoint& point : curve) {
        const LatLon at = projection.inverse(toPlane(point.x, point.y));
        expect(approximately(at.latitude.value, 82, 1e-6), "every point on 82 N");
        // Each piece's middle is within the tolerance of the parallel.
        const LatLon middle = projection.inverse(toPlane((previous.x + point.x) / 2, (previous.y + point.y) / 2));
        const double offPx = std::abs(middle.latitude.value - 82) * 60 * pixelsPerNm;
        expect(offPx <= curveTolerance.value * 1.01, std::format("piece within the tolerance ({:.3f} px)", offPx));
        previous = point;
    }

    // A great circle through the projection's centre is straight: one piece.
    const LatLon north = moved(gardermoen, 0, 300);
    curve.clear();
    expect(appendCurve(toPixels(gardermoen), toPixels(north), [&](double f) { return greatCircleAt(gardermoen, north, f); }, toPixels, curve),
           "a line through the centre is drawable");
    expect(curve.size() == 1, "a straight line stays one piece");
}

// A point the screen can't take (near the antipode, or not finite) gives up the curve, so the caller
// draws its straight line rather than spikes.
void refusesUndrawablePoints() {
    const LatLon a{Degrees{0}, Degrees{0}};
    const LatLon b{Degrees{0}, Degrees{90}};
    const PixelPoint from{Pixels{0}, Pixels{0}};
    const PixelPoint to{Pixels{100}, Pixels{0}};
    std::vector<PixelPoint> curve;
    const auto offScreen = [](LatLon) { return PixelPoint{Pixels{2e6}, Pixels{0}}; };
    expect(!appendCurve(from, to, [&](double f) { return greatCircleAt(a, b, f); }, offScreen, curve), "beyond the pixel range");
    const auto nan = [](LatLon) { return PixelPoint{Pixels{std::numeric_limits<double>::quiet_NaN()}, Pixels{0}}; };
    expect(!appendCurve(from, to, [&](double f) { return greatCircleAt(a, b, f); }, nan, curve), "not finite");
    expect(!appendCurve(from, PixelPoint{Pixels{1e7}, Pixels{0}}, [&](double f) { return greatCircleAt(a, b, f); },
                        [](LatLon) { return PixelPoint{Pixels{1}, Pixels{0}}; }, curve),
           "an end beyond the range");
}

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

// NOAA's test values for WMM2025 (WMM2025_TEST_VALUES.txt): date, height (km), latitude, longitude,
// then X, Y, Z (nT) and the declination (degrees), as published, rounded.
void magneticModelMatchesNoaa() {
    struct Case {
        double year, heightKm, latitude, longitude, north, east, down, declination;
    };
    constexpr Case cases[]{
        {2025.0, 0.0, 80.0, 0.0, 6521.6, 145.9, 54791.5, 1.28},
        {2025.0, 0.0, 0.0, 120.0, 39677.8, -109.6, -10580.2, -0.16},
        {2025.0, 0.0, -80.0, 240.0, 6117.5, 15751.9, -52022.5, 68.78},
        {2025.0, 100.0, 80.0, 0.0, 6216.0, 92.4, 52598.8, 0.85},
        {2025.0, 100.0, 0.0, 120.0, 37688.6, -96.2, -10152.1, -0.15},
        {2025.0, 100.0, -80.0, 240.0, 5907.6, 14780.3, -49540.7, 68.21},
        {2027.5, 0.0, 80.0, 0.0, 6500.8, 294.5, 54869.4, 2.59},
        {2027.5, 0.0, 0.0, 120.0, 39701.6, -167.4, -10381.8, -0.24},
        {2027.5, 0.0, -80.0, 240.0, 6200.7, 15730.3, -51783.7, 68.49},
        {2027.5, 100.0, 80.0, 0.0, 6196.7, 233.8, 52670.5, 2.16},
        {2027.5, 100.0, 0.0, 120.0, 37711.5, -148.7, -9969.8, -0.23},
        {2027.5, 100.0, -80.0, 240.0, 5984.0, 14760.1, -49317.7, 67.93},
    };
    for (const Case& c : cases) {
        const MagneticField field = magneticField({Degrees{c.latitude}, Degrees{c.longitude}}, c.year, c.heightKm);
        const auto where = std::format("{} {} km {} {}", c.year, c.heightKm, c.latitude, c.longitude);
        expect(std::abs(field.northNt - c.north) <= 0.1 && std::abs(field.eastNt - c.east) <= 0.1 && std::abs(field.downNt - c.down) <= 0.1,
               std::format("field at {}: ({:.1f}, {:.1f}, {:.1f}), want ({}, {}, {})", where, field.northNt, field.eastNt, field.downNt,
                           c.north, c.east, c.down));
        expect(std::abs(field.declination.value - c.declination) <= 0.01,
               std::format("declination at {}: {:.3f}, want {}", where, field.declination.value, c.declination));
    }
}

void decimalYearCountsTheYear() {
    expect(decimalYear(2025, 1, 1) == 2025.0, "1 January is the year itself");
    expect(std::abs(decimalYear(2027, 7, 2, 12, 0) - 2027.5) < 1e-12, "noon on 2 July 2027 is half way");
    expect(std::abs(decimalYear(2028, 12, 31, 24, 0) - 2029.0) < 1e-12, "a leap year has 366 days");
}
// EuroScope's CEuroScopeCoord and CChxCoord, and its two projection functions (__thiscall, ret 4).
struct EuroScopeCoord {
    double longitude;
    double latitude;
    bool valid;
};
struct ChxCoord {
    double x;
    double y;
};
using ToPlane = ChxCoord*(__thiscall*)(const EuroScopeCoord*, ChxCoord*);
using FromPlane = void(__thiscall*)(EuroScopeCoord*, const ChxCoord*);

bool close(double actual, double expected, double tolerance = 1e-9) {
    return std::abs(actual - expected) <= tolerance * std::max(1.0, std::abs(expected));
}

bool sameLongitude(double actual, double expected) { return std::abs(std::remainder(actual - expected, 360.0)) <= 1e-9; }

// CacheXDll's CChxLine as CChxLine::AddCoord uses it: its points and their number. The stand-in
// AddCoord below keeps them in `store`.
struct FakeLine {
    std::byte unused[0xD0];
    ChxCoord* points;
    int count;
    std::vector<ChxCoord>* store;
};
static_assert(offsetof(FakeLine, points) == 0xD0 && offsetof(FakeLine, count) == 0xD4);

// __thiscall(CChxCoord, int), ret 20: as __fastcall, the line in ECX and EDX unused.
void __fastcall fakeAddCoord(FakeLine* line, int, ChxCoord point, int index) {
    auto& store = *line->store;
    store.insert(index < 0 ? store.end() : store.begin() + index, point);
    line->points = store.data();
    line->count = static_cast<int>(store.size());
}
using AddCoord = void(__fastcall*)(FakeLine*, int, ChxCoord, int);

// The Stereographic patch's curveAddCoord, reached through one of EuroScope's own AddCoord calls
// (0x422948, in CAirspaceSectors::RebuildChxElements), with the import pointing at fakeAddCoord.
void exeCurvesParallels(std::uint32_t base, ToPlane toPlane, FromPlane fromPlane) {
    auto* const importSlot = reinterpret_cast<AddCoord*>(base + 0x15F164);
    DWORD protection = 0;
    expect(VirtualProtect(importSlot, sizeof(AddCoord), PAGE_READWRITE, &protection), "can stand in for AddCoord");
    *importSlot = fakeAddCoord;
    const std::uint32_t call = base + 0x22948;
    expect(*reinterpret_cast<const std::uint8_t*>(call) == 0xE8, "EuroScope's AddCoord call is hooked");
    const auto curve = reinterpret_cast<AddCoord>(call + 5 + *reinterpret_cast<const std::int32_t*>(call + 1));

    *reinterpret_cast<double*>(base + 0x1BF8B0) = 15;
    *reinterpret_cast<double*>(base + 0x1BF8B8) = 65;
    const auto plane = [&](double latitude, double longitude) {
        const EuroScopeCoord coord{longitude, latitude, true};
        ChxCoord out{};
        toPlane(&coord, &out);
        return out;
    };
    const auto position = [&](const ChxCoord& point) {
        EuroScopeCoord back{};
        fromPlane(&back, &point);
        return back;
    };

    std::vector<ChxCoord> store;
    FakeLine line{.points = nullptr, .count = 0, .store = &store};
    const auto add = [&](ChxCoord point, int index = -1) { curve(&line, 0, point, index); };
    const auto newLine = [&] {
        store.clear();
        line.points = nullptr;
        line.count = 0;
    };

    // The border north of Svalbard: one line along 82 N, from 000 to 030 E.
    add(plane(82, 0));
    expect(store.size() == 1, "a line's first point goes in alone");
    const ChxCoord end = plane(82, 30);
    add(end);
    expect(store.size() > 30 && store.size() < 200, std::format("82 N over 30 degrees: {} points", store.size()));
    expect(store.back().x == end.x && store.back().y == end.y, "the point EuroScope added comes last, unchanged");
    double longitude = -1;
    double worst = 0;
    for (std::size_t i = 0; i < store.size(); ++i) {
        const EuroScopeCoord at = position(store[i]);
        expect(close(at.latitude, 82), std::format("point {} is on 82 N: {}", i, at.latitude));
        expect(at.longitude > longitude, std::format("point {} is further east: {}", i, at.longitude));
        longitude = at.longitude;
        if (i > 0) {
            const ChxCoord middle{(store[i - 1].x + store[i].x) / 2, (store[i - 1].y + store[i].y) / 2};
            worst = std::max(worst, std::abs(position(middle).latitude - 82) * 60);
        }
    }
    expect(worst <= 0.0051, std::format("no piece strays more than 0.005 NM from 82 N: {} NM", worst));

    // The short way round: 170 E to 170 W is 20 degrees across the antimeridian.
    newLine();
    add(plane(82, 170));
    add(plane(82, -170));
    const EuroScopeCoord across = position(store[store.size() / 2]);
    expect(store.size() > 10 && std::abs(std::remainder(across.longitude - 180, 360)) < 2,
           std::format("across the antimeridian: {} points, the middle at {}", store.size(), across.longitude));

    // Lines not along a parallel, too short to sag, and inserts go in as EuroScope sent them.
    newLine();
    add(plane(60, 10));
    add(plane(61, 12));
    expect(store.size() == 2, "a line between two latitudes gets no points in between");
    add(plane(61, 12.01));
    expect(store.size() == 3, "a short piece along a parallel gets none");
    add(plane(61, 40), 0);
    expect(store.size() == 4, "an insert gets none");

    // Many lines in a row: an x87 register left behind would have overflowed into NaNs.
    for (int i = 0; i < 200; ++i) {
        newLine();
        add(plane(75, 0));
        add(plane(75, 10));
    }
    expect(std::isfinite(position(store.back()).latitude), "the x87 stack stays clean");
    VirtualProtect(importSlot, sizeof(AddCoord), protection, &protection);
}

// The copy is mapped without its imports, so EuroScope code that calls the C runtime (AngleTo's
// sin, cos and atan2) would jump into nothing. Its runtime imports, and only those, are bound to this
// process's runtime; nothing else in the copy runs.
void bindRuntimeImports(std::uint32_t base) {
    const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
    const auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS32*>(base + dos->e_lfanew);
    const auto& directory = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    for (auto* import = reinterpret_cast<const IMAGE_IMPORT_DESCRIPTOR*>(base + directory.VirtualAddress); import->Name; ++import) {
        const std::string_view dll{reinterpret_cast<const char*>(base + import->Name)};
        if (!dll.starts_with("api-ms-win-crt-")) continue;
        const HMODULE runtime = LoadLibraryA(dll.data());
        auto* names = reinterpret_cast<const IMAGE_THUNK_DATA32*>(base + import->OriginalFirstThunk);
        auto* slots = reinterpret_cast<IMAGE_THUNK_DATA32*>(base + import->FirstThunk);
        for (; names->u1.AddressOfData; ++names, ++slots) {
            if (IMAGE_SNAP_BY_ORDINAL32(names->u1.Ordinal)) continue;
            const auto* byName = reinterpret_cast<const IMAGE_IMPORT_BY_NAME*>(base + names->u1.AddressOfData);
            DWORD protection = 0;
            VirtualProtect(slots, sizeof(*slots), PAGE_READWRITE, &protection);
            slots->u1.Function = static_cast<DWORD>(reinterpret_cast<std::uintptr_t>(GetProcAddress(runtime, byName->Name)));
            VirtualProtect(slots, sizeof(*slots), protection, &protection);
        }
    }
}
// The distance tool's line as EuroScope keeps it (0x462690 sets it): its two ends, the true heading
// out, EuroScope's heading back (out + 180) and the distance.
struct FakeDistanceLine {
    std::byte unused[8];
    EuroScopeCoord a;
    EuroScopeCoord b;
    std::byte unusedToo[0x10];
    double headingOut;
    double headingBack;
    double distance;
};
static_assert(offsetof(FakeDistanceLine, a) == 0x08 && offsetof(FakeDistanceLine, b) == 0x20 && offsetof(FakeDistanceLine, headingBack) == 0x50);

double __cdecl fakeMagneticModel(const void* position) { return static_cast<const EuroScopeCoord*>(position)->latitude * 0.1; }

// The Stereographic patch's magneticCorrection and backHeading, which the distance tool's label
// calls, with and without a model installed the way the plug-in installs its own.
void exeMagneticHeadings(std::uint32_t base) {
    using Helper = double(__cdecl*)(const void* sector, const void* item);
    using AngleTo = double(__thiscall*)(const EuroScopeCoord*, const EuroScopeCoord*);
    const auto correction = reinterpret_cast<Helper>(base + 0x38D000 + 0x800 + 0x5A1);
    const auto backHeading = reinterpret_cast<Helper>(base + 0x38D000 + 0x800 + 0x5CD);
    const auto angleTo = reinterpret_cast<AngleTo>(base + 0x40480);
    bindRuntimeImports(base);

    std::array<double, 0x100 / sizeof(double)> sector{};
    sector[0xC0 / sizeof(double)] = -4;  // the [INFO] variation
    FakeDistanceLine line{};
    line.a = {10, 60, true};
    line.b = {25, 70, true};
    line.headingBack = 123;
    removeMagneticModel(base);
    expect(correction(&sector, &line.a) == -4, "without a model, the sector file's variation");
    expect(backHeading(&sector, &line) == 119, "without a model, EuroScope's heading back plus the sector's variation");
    expect(installMagneticModel(base, fakeMagneticModel), "the patched exe takes a model");
    expect(close(correction(&sector, &line.a), 6), "the model's correction at the start");
    const EuroScopeCoord nowhere{10, 60, false};
    expect(correction(&sector, &nowhere) == -4, "an invalid position falls back to the sector's variation");
    const double back = angleTo(&line.b, &line.a) + 7;
    expect(close(backHeading(&sector, &line), back), std::format("the heading back: true from B to A plus B's correction, {}", back));
    expect(installMagneticModel(base, magneticCorrectionNow), "the plug-in's own model");
    SYSTEMTIME now{};
    GetSystemTime(&now);
    const double year = decimalYear(now.wYear, now.wMonth, now.wDay, now.wHour, now.wMinute);
    const double want = -magneticField({Degrees{60}, Degrees{10}}, year).declination.value;
    expect(std::abs(correction(&sector, &line.a) - want) < 1e-9, std::format("WMM through the patch at 60 N 010 E: {}", want));

    removeMagneticModel(base);
    expect(correction(&sector, &line.a) == -4, "removed, the sector's variation again");
}

// What caves/Magnetic.asm's `correction` left in XMM0 to XMM7 and EAX, and whether it kept EBX, ECX,
// EDX, ESI and EDI. Called as a stub calls it: the parameter pushed, the position in EAX, and XMM n
// holding 8 + n.
struct AfterCorrection {
    std::array<double, 8> xmm;
    std::uint32_t eax;
    bool keptOthers;
};
AfterCorrection callCorrection(std::uint32_t entry, std::uint32_t parameter, const void* position) {
    std::array<double, 8> in{8, 9, 10, 11, 12, 13, 14, 15};
    AfterCorrection out{};
    double* const inXmm = in.data();
    double* const outXmm = out.xmm.data();
    std::uint32_t eaxAfter = 0;
    std::uint32_t kept = 0;
    __asm {
        mov   eax, inXmm
        movsd xmm0, qword ptr [eax]
        movsd xmm1, qword ptr [eax+8]
        movsd xmm2, qword ptr [eax+16]
        movsd xmm3, qword ptr [eax+24]
        movsd xmm4, qword ptr [eax+32]
        movsd xmm5, qword ptr [eax+40]
        movsd xmm6, qword ptr [eax+48]
        movsd xmm7, qword ptr [eax+56]
        push  ebx
        push  esi
        push  edi
        mov   ebx, 0B0B0B0B0h
        mov   ecx, 0C0C0C0C0h
        mov   edx, 0D0D0D0D0h
        mov   esi, 51515151h
        mov   edi, 0D1D1D1D1h
        push  parameter
        mov   eax, position
        call  entry
        mov   eaxAfter, eax
        xor   eax, eax
        cmp   ebx, 0B0B0B0B0h
        jne   changed
        cmp   ecx, 0C0C0C0C0h
        jne   changed
        cmp   edx, 0D0D0D0D0h
        jne   changed
        cmp   esi, 51515151h
        jne   changed
        cmp   edi, 0D1D1D1D1h
        jne   changed
        inc   eax
    changed:
        mov   kept, eax
        pop   edi
        pop   esi
        pop   ebx
        mov   eax, outXmm
        movsd qword ptr [eax], xmm0
        movsd qword ptr [eax+8], xmm1
        movsd qword ptr [eax+16], xmm2
        movsd qword ptr [eax+24], xmm3
        movsd qword ptr [eax+32], xmm4
        movsd qword ptr [eax+40], xmm5
        movsd qword ptr [eax+48], xmm6
        movsd qword ptr [eax+56], xmm7
    }
    out.eax = eaxAfter;
    out.keptOthers = kept != 0;
    return out;
}

// A position report as EuroScope keeps it in flight plans (+0E0h), reports (+08h) and simulated
// aircraft (+360h): its position at +10h, its true heading at +48h.
struct FakeReport {
    std::byte unused[0x10];
    EuroScopeCoord at;
    std::byte unusedToo[0x20];
    double heading;
};
static_assert(offsetof(FakeReport, at) == 0x10 && offsetof(FakeReport, heading) == 0x48);

// caves/DistanceLabel.asm's labelAngle, called as the label's patched site calls it: ESI the line,
// whose drawn ends' pixels are ints at +38h; XMM0 the heading, XMM1 the rotation times 180, XMM6 pi,
// and the others values the label still needs. Returns XMM0 to XMM7 after it.
std::array<double, 8> callLabelAngle(std::uint32_t entry, const void* line, double heading, double rotationTimes180) {
    std::array<double, 8> in{heading, rotationTimes180, 10, 11, 12, 13, std::numbers::pi, 15};
    std::array<double, 8> out{};
    double* const inXmm = in.data();
    double* const outXmm = out.data();
    __asm {
        mov   eax, inXmm
        movsd xmm0, qword ptr [eax]
        movsd xmm1, qword ptr [eax+8]
        movsd xmm2, qword ptr [eax+16]
        movsd xmm3, qword ptr [eax+24]
        movsd xmm4, qword ptr [eax+32]
        movsd xmm5, qword ptr [eax+40]
        movsd xmm6, qword ptr [eax+48]
        movsd xmm7, qword ptr [eax+56]
        push  esi
        mov   esi, line
        call  entry
        pop   esi
        mov   eax, outXmm
        movsd qword ptr [eax], xmm0
        movsd qword ptr [eax+8], xmm1
        movsd qword ptr [eax+16], xmm2
        movsd qword ptr [eax+24], xmm3
        movsd qword ptr [eax+32], xmm4
        movsd qword ptr [eax+40], xmm5
        movsd qword ptr [eax+48], xmm6
        movsd qword ptr [eax+56], xmm7
    }
    return out;
}

void exeDistanceLabel(std::uint32_t base) {
    const std::uint32_t site = base + 0x34643;
    const std::uint32_t cave = base + 0x38D000 + 0x540;
    expect(*reinterpret_cast<const std::uint8_t*>(site) == 0xE8 && site + 5 + *reinterpret_cast<const std::int32_t*>(site + 1) == cave,
           "the label's angle calls labelAngle");
    struct FakeLine {
        std::byte unused[0x38];
        std::int32_t pixels[4];  // start x, y, B x, y
    };
    static_assert(offsetof(FakeLine, pixels) == 0x38);
    const auto angleOf = [&](std::int32_t dx, std::int32_t dy) {
        FakeLine line{};
        line.pixels[0] = 500;
        line.pixels[1] = 400;
        line.pixels[2] = 500 + dx;
        line.pixels[3] = 400 + dy;
        return callLabelAngle(cave, &line, 33, 7 * 180.0);
    };
    for (const auto& [dx, dy, want] : {std::tuple{100, 0, 90.0}, std::tuple{0, -100, 0.0}, std::tuple{0, 100, 180.0},
                                       std::tuple{-100, 0, -90.0}, std::tuple{100, -100, 45.0}}) {
        const auto out = angleOf(dx, dy);
        expect(close(out[0], want), std::format("({}, {}) on screen is {} degrees, got {}", dx, dy, want, out[0]));
        expect(out[2] == 10 && out[3] == 11 && out[4] == 12 && out[5] == 13 && out[6] == std::numbers::pi && out[7] == 15,
               "XMM2 to XMM7 kept");
    }
    // Both ends on one pixel: what the replaced instructions computed, the heading less the rotation.
    const auto same = angleOf(0, 0);
    expect(close(same[0], 33 - 7 * 180.0 / std::numbers::pi), std::format("a zero-length line keeps EuroScope's angle, got {}", same[0]));
}

// caves/SectorRebuild.asm, entered as each rebuild's first instruction: ECX = this. Returns whether it
// kept EBX, ESI, EDI, EBP and ECX. The test copy's jump-back addresses return at once (see below).
bool callRebuildEntry(std::uint32_t entry, void* self) {
    std::uint32_t kept = 0;
    std::uint32_t ebpBefore = 0;
    __asm {
        push  ebx
        push  esi
        push  edi
        mov   ebpBefore, ebp
        mov   ebx, 0B0B0B0B0h
        mov   esi, 51515151h
        mov   edi, 0D1D1D1D1h
        mov   ecx, self
        call  entry
        xor   eax, eax
        cmp   ebx, 0B0B0B0B0h
        jne   changed
        cmp   esi, 51515151h
        jne   changed
        cmp   edi, 0D1D1D1D1h
        jne   changed
        cmp   ecx, self
        jne   changed
        cmp   ebp, ebpBefore
        jne   changed
        inc   eax
    changed:
        pop   edi
        pop   esi
        pop   ebx
        mov   kept, eax
    }
    return kept != 0;
}

// The two rebuilds refill each sector polygon by index; the cave empties those polygons first, so
// points curveAddCoord added for an earlier centre can't stay behind. It sets each refilled polygon's
// point count (CChxLine + 0D4h) to 0, and leaves the polygons in degrees (+68h, +100h) alone.
void exeEmptiesSectorPolygons(std::uint32_t base) {
    const std::uint32_t sectors = base + 0x22820;
    const std::uint32_t radar = base + 0xC3EC0;
    const std::uint32_t cave = base + 0x38D000 + 0x590;
    const auto jumpsTo = [](std::uint32_t at) { return at + 5 + *reinterpret_cast<const std::int32_t*>(at + 1); };
    expect(*reinterpret_cast<const std::uint8_t*>(sectors) == 0xE9 && jumpsTo(sectors) == cave, "the airspace rebuild enters the cave");
    expect(*reinterpret_cast<const std::uint8_t*>(radar) == 0xE9 && jumpsTo(radar) == cave + 0x29, "the sector file's rebuild enters the cave");

    // Return straight after the prologue the cave ran: mov esp, ebp; pop ebp; ret. Only in this copy.
    constexpr std::array<std::uint8_t, 4> leave{0x8B, 0xE5, 0x5D, 0xC3};
    for (const std::uint32_t back : {base + 0x22826, base + 0xC3EC6}) {
        DWORD protection = 0;
        VirtualProtect(reinterpret_cast<void*>(back), leave.size(), PAGE_EXECUTE_READWRITE, &protection);
        std::memcpy(reinterpret_cast<void*>(back), leave.data(), leave.size());
        VirtualProtect(reinterpret_cast<void*>(back), leave.size(), protection, &protection);
    }

    using Element = std::array<std::uint8_t, 0x300>;
    const auto count = [](Element& e, std::size_t offset) -> std::int32_t& { return *reinterpret_cast<std::int32_t*>(e.data() + offset); };
    const auto filled = [&](std::initializer_list<std::size_t> offsets) {
        Element e{};
        for (const std::size_t offset : offsets) count(e, offset) = 7;
        return e;
    };
    // Every element has a point count at each offset the cave might touch, so a wrong one shows.
    const std::initializer_list<std::size_t> all{0x18 + 0xD4, 0x148 + 0xD4, 0x68 + 0xD4, 0x20 + 0xD4, 0x100 + 0xD4};
    std::array<Element, 5> elements{filled(all), filled(all), filled(all), filled(all), filled(all)};
    std::array<Element*, 2> first{&elements[0], &elements[1]};
    std::array<Element*, 1> second{&elements[2]};
    std::array<Element*, 2> third{&elements[3], &elements[4]};
    std::array<std::uint8_t, 0x60> airspace{};
    const auto put = [&](std::array<std::uint8_t, 0x60>& self, std::size_t offset, void* array, std::int32_t size) {
        std::memcpy(self.data() + offset, &array, 4);
        std::memcpy(self.data() + offset + 4, &size, 4);
    };
    put(airspace, 0x24, first.data(), 2);
    put(airspace, 0x38, second.data(), 1);
    put(airspace, 0x4C, third.data(), 2);
    expect(callRebuildEntry(sectors, airspace.data()), "the airspace rebuild's cave keeps EBX, ESI, EDI, EBP and ECX");
    const auto only = [&](Element& e, std::size_t emptied, std::string_view what) {
        for (const std::size_t offset : all) {
            expect(count(e, offset) == (offset == emptied ? 0 : 7), std::format("{}: the count at +{:X}", what, offset));
        }
    };
    only(elements[0], 0x18 + 0xD4, "first array, element 0");
    only(elements[1], 0x18 + 0xD4, "first array, element 1");
    only(elements[2], 0x148 + 0xD4, "second array: the projected polygon, not the one in degrees at +68h");
    only(elements[3], 0x20 + 0xD4, "third array, element 0: not the one in degrees at +100h");
    only(elements[4], 0x20 + 0xD4, "third array, element 1");

    std::array<Element, 2> regions{filled(all), filled(all)};
    std::array<Element*, 2> regionPointers{&regions[0], &regions[1]};
    std::array<std::uint8_t, 0x60> section{};
    put(section, 0x24, regionPointers.data(), 2);
    expect(callRebuildEntry(radar, section.data()), "the sector file's rebuild keeps EBX, ESI, EDI, EBP and ECX");
    only(regions[0], 0x20 + 0xD4, "sector file region 0: not the one in degrees at +100h");
    only(regions[1], 0x20 + 0xD4, "sector file region 1");

    // An empty array: nothing to do, and no read of its elements.
    put(section, 0x24, nullptr, 0);
    expect(callRebuildEntry(radar, section.data()), "an empty array");
}

// The Stereographic patch's hooks in caves/Magnetic.asm: two of EuroScope's own functions that read
// the variation, called as their callers call them, and the shared `correction` as each stub calls it.
void exeMagneticSites(std::uint32_t base) {
    std::array<double, 0x100 / sizeof(double)> sector{};
    sector[0xC0 / sizeof(double)] = -4;
    auto* const activeSector = reinterpret_cast<const void**>(base + 0x1C79F4);
    *activeSector = sector.data();
    *reinterpret_cast<double*>(base + 0x1BF8B0) = 15;  // the window's centre, as .dcenter sets it
    *reinterpret_cast<double*>(base + 0x1BF8B8) = 65;
    expect(installMagneticModel(base, fakeMagneticModel), "the patched exe takes a model");

    using Getter = double(__thiscall*)(const void*);
    const auto reportHeading = reinterpret_cast<Getter>(base + 0xA4730);
    FakeReport report{};
    report.at = {10, 60, true};
    report.heading = 100;
    expect(close(reportHeading(&report), 106), "a report's magnetic heading: the model at the report");
    report.at.valid = false;
    expect(reportHeading(&report) == 96, "an invalid report falls back to the sector's variation");
    const auto pluginVariation = reinterpret_cast<Getter>(base + 0x98220);
    expect(close(pluginVariation(nullptr), 6.5), "the plug-ins' variation: the model at the window's centre");

    const std::uint32_t entry = base + 0x38D000 + 0x400;
    const EuroScopeCoord at{10, 60, true};
    const auto check = [&](std::uint32_t parameter, const void* position, int changed, double want, std::string_view what) {
        const AfterCorrection after = callCorrection(entry, parameter, position);
        for (int n = 0; n < 8; ++n) {
            const double expected = n == changed ? want : 8 + n;
            expect(close(after.xmm[n], expected), std::format("{}: XMM{} is {}, want {}", what, n, after.xmm[n], expected));
        }
        expect(after.eax == reinterpret_cast<std::uintptr_t>(sector.data()), std::format("{}: EAX is the sector again", what));
        expect(after.keptOthers, std::format("{}: the other registers are kept", what));
    };
    check(5 * 16 + 1, &at, 5, 13 + 6, "added to XMM5");
    check(1 * 16 + 2, &at, 1, 9 - 6, "subtracted from XMM1");
    check(7 * 16 + 0, nullptr, 7, -4, "no position: the sector's variation into XMM7");
    check(0 * 16 + 0, reinterpret_cast<const void*>(1), 0, 6.5, "the window's centre into XMM0");

    removeMagneticModel(base);
    expect(pluginVariation(nullptr) == 356, "without a model, the sector's variation, 0 to 360");
    check(3 * 16 + 1, &at, 3, 11 - 4, "without a model, the sector's variation added to XMM3");
    *activeSector = nullptr;
}
// Calls findCentre as recentre does; whether it kept EBX, ESI and EDI.
bool callFindCentre(std::uint32_t entry, std::uint32_t cave, EuroScopeCoord* result, const void* view, const void* handler) {
    std::uint32_t kept = 0;
    __asm {
        push  ebx
        push  esi
        push  edi
        mov   ecx, result
        mov   esi, view
        mov   edi, handler
        mov   ebx, cave
        call  entry
        xor   eax, eax
        cmp   ebx, cave
        jne   changed
        cmp   esi, view
        jne   changed
        cmp   edi, handler
        jne   changed
        inc   eax
    changed:
        mov   kept, eax
        pop   edi
        pop   esi
        pop   ebx
    }
    return kept != 0;
}
// The Stereographic patch's findCentre, which recentre calls for a drag: the centre that puts the
// grabbed point (the drag's anchor, in the old centre's plane) where it sits from the view's centre.
// Reached through recentre's call; called with recentre's registers: ECX the result, ESI the view
// (its area at +70h), EDI the drag handler (its anchor at +10h), EBX the cave's start.
void exeFindsGrabCentre(std::uint32_t base, ToPlane toPlane, FromPlane fromPlane) {
    const std::uint32_t cave = base + 0x38D800;
    const std::uint32_t call = cave + 0x2E9;
    expect(*reinterpret_cast<const std::uint8_t*>(call) == 0xE8, "recentre calls findCentre");
    const std::uint32_t entry = call + 5 + *reinterpret_cast<const std::int32_t*>(call + 1);
    auto* const referenceLongitude = reinterpret_cast<double*>(base + 0x1BF8B0);
    auto* const referenceLatitude = reinterpret_cast<double*>(base + 0x1BF8B8);

    // The view's centre and the anchor in the old centre's plane, NM: dragged far out around
    // Gardermoen and a little near the pole, both solvable, the second with its other root beyond
    // the pole; and far out near the pole, where no north-up centre can put the point there (seen
    // from 5.3 degrees away, a point 4.5 degrees from the pole lies within 58 degrees of north).
    struct Case {
        double latitude, longitude, viewX, viewY, anchorX, anchorY;
        bool solvable;
    };
    for (const Case c : {Case{60.1939, 11.1004, -400, 150, -100, 50, true}, Case{85, 40, -60, 40, -20, 30, true},
                         Case{85, 40, -400, 150, -100, 50, false}}) {
        *referenceLongitude = c.longitude;
        *referenceLatitude = c.latitude;
        std::array<double, 0x100 / sizeof(double)> view{};
        auto* const area = &view[0x70 / sizeof(double)];
        area[0] = c.viewX - 500, area[1] = c.viewY - 300, area[2] = c.viewX + 500, area[3] = c.viewY + 300;
        std::array<double, 4> handler{};
        handler[2] = c.anchorX, handler[3] = c.anchorY;
        const ChxCoord anchor{c.anchorX, c.anchorY};
        const ChxCoord viewCentre{c.viewX, c.viewY};
        const double targetX = c.anchorX - c.viewX, targetY = c.anchorY - c.viewY;
        EuroScopeCoord grabbed{};
        fromPlane(&grabbed, &anchor);
        EuroScopeCoord viewCentreAt{};
        fromPlane(&viewCentreAt, &viewCentre);

        EuroScopeCoord centre{};
        const bool kept = callFindCentre(entry, cave, &centre, view.data(), handler.data());
        const auto where = std::format("around {} {}, view at ({}, {})", c.latitude, c.longitude, c.viewX, c.viewY);
        expect(kept != 0, "keeps EBX, ESI and EDI " + where);
        expect(*referenceLongitude == c.longitude && *referenceLatitude == c.latitude, "leaves the centre as it was " + where);
        expect(handler[2] == targetX && handler[3] == targetY,
               std::format("anchors on the point under the cursor {}: ({}, {})", where, handler[2], handler[3]));
        expect(centre.valid && std::abs(centre.latitude) <= 90, std::format("a valid centre {}: {} {}", where, centre.latitude, centre.longitude));
        if (!c.solvable) {
            expect(centre.latitude == viewCentreAt.latitude && centre.longitude == viewCentreAt.longitude,
                   std::format("unsolvable: the view's centre {}: {} {}", where, centre.latitude, centre.longitude));
            continue;
        }
        *referenceLongitude = centre.longitude;
        *referenceLatitude = centre.latitude;
        ChxCoord lands{};
        toPlane(&grabbed, &lands);
        expect(std::abs(lands.x - targetX) < 1e-6 && std::abs(lands.y - targetY) < 1e-6,
               std::format("the grabbed point lands at ({}, {}) {}: ({}, {})", targetX, targetY, where, lands.x, lands.y));
    }
}

// A stand-in for EuroScope's CPlugInHandler, as EuroScopePlugInDll.dll calls it: vtable slot 0 the
// variation, +0x44 a flight plan and +0x4C a radar target by handle.
double windowVariation = 3.25;
double __fastcall fakeWindowVariation(void*, void*) { return windowVariation; }
// A flight plan: its track position at +0xF0 (longitude, latitude), its true heading at +0x128.
std::array<double, 0x130 / sizeof(double)> fakeFlightPlan{};
void* __fastcall fakeFlightPlanOf(void*, void*, void*) { return fakeFlightPlan.data(); }
void* __fastcall fakeRadarTargetOf(void*, void*, void*) { return nullptr; }

// A radar report: its position at +0x18 (longitude, latitude), its true heading at +0x50.
using FakeRadarReport = std::array<double, 0x60 / sizeof(double)>;
FakeRadarReport fakeReport(double latitude, double longitude, double heading) {
    FakeRadarReport report{};
    report[0x18 / 8] = longitude, report[0x20 / 8] = latitude, report[0x50 / 8] = heading;
    return report;
}
// CRadarTargetPositionData: EuroScope's target handle, then its report (none: the flight plan's).
struct FakePositionData {
    const void* target;
    const void* report;
};

// EuroScopePlugInDll.dll's CPosition::DirectionTo and CRadarTargetPositionData::GetReportedHeading,
// first as shipped against the plug-in's copy of their arithmetic, then hooked as the plug-in hooks
// them: the variation where they are, not the window centre's.
void sdkMagneticHooks(const std::wstring& path) {
    const HMODULE module = LoadLibraryExW(path.c_str(), nullptr, DONT_RESOLVE_DLL_REFERENCES);
    expect(module != nullptr, std::format("loads the SDK DLL (error {})", GetLastError()));
    if (!module) return;
    const auto base = static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(module));
    bindRuntimeImports(base);
    using Direction = double(__fastcall*)(const SdkPosition*, void*, SdkPosition);
    using Heading = int(__fastcall*)(const void*, void*);
    const auto direction = reinterpret_cast<Direction>(GetProcAddress(module, "?DirectionTo@CPosition@EuroScopePlugIn@@QBENV12@@Z"));
    const auto heading = reinterpret_cast<Heading>(GetProcAddress(module, "?GetReportedHeading@CRadarTargetPositionData@EuroScopePlugIn@@QBEHXZ"));
    expect(direction && heading, "exports DirectionTo and GetReportedHeading");
    if (!direction || !heading) return;

    std::array<std::uintptr_t, 0x50 / sizeof(std::uintptr_t)> vtable{};
    vtable[0] = reinterpret_cast<std::uintptr_t>(&fakeWindowVariation);
    vtable[0x44 / 4] = reinterpret_cast<std::uintptr_t>(&fakeFlightPlanOf);
    vtable[0x4C / 4] = reinterpret_cast<std::uintptr_t>(&fakeRadarTargetOf);
    const std::uintptr_t* plugInHandler = vtable.data();
    auto* const handlerSlot = reinterpret_cast<const void**>(base + 0x106D4);
    *handlerSlot = &plugInHandler;

    const std::array<std::pair<SdkPosition, SdkPosition>, 7> pairs{{{{60.19, 11.10}, {69.73, 29.89}},
                                                                    {{69.73, 29.89}, {60.19, 11.10}},
                                                                    {{60.19, 11.10}, {60.19, 11.10}},
                                                                    {{-33.9, 151.2}, {-37.0, -179.5}},
                                                                    {{82, 0}, {82, 30}},
                                                                    {{0, 0}, {0, -0.001}},
                                                                    {{64.13, -21.94}, {78.25, 15.47}}}};
    const std::array<double, 5> variations{3.25, -7.6, 0, 12.4999, -0.3};
    const std::array<double, 7> trueHeadings{0, 0.4, 0.5, 179.49, 359.4, 359.6, 90};

    for (const double variation : variations) {
        windowVariation = variation;
        for (const auto& [from, to] : pairs) {
            const double shipped = direction(&from, nullptr, to);
            const double ours = sdkDirection(from, to, variation);
            expect(std::abs(shipped - ours) < 1e-9 && ours > 0 && ours <= 360,
                   std::format("DirectionTo {},{} -> {},{} with {}: shipped {}, ours {}", from.latitude, from.longitude, to.latitude,
                               to.longitude, variation, shipped, ours));
        }
        for (const double trueHeading : trueHeadings) {
            const auto report = fakeReport(70, 25, trueHeading);
            const FakePositionData data{&vtable, report.data()};
            const int rounded = static_cast<int>(trueHeading + 0.5);
            const int shipped = heading(&data, nullptr);
            // The SDK truncates; a negative sum (headings just east of north) comes out a degree high.
            const double sum = variation + rounded + 0.5;
            const int want = sum < 0 && sum != std::floor(sum) ? (shipped + 359) % 360 : shipped;
            expect(sdkHeading(rounded, variation) == want,
                   std::format("GetReportedHeading {} with {}: shipped {}, ours {}", trueHeading, variation, shipped,
                               sdkHeading(rounded, variation)));
        }
    }
    expect(sdkHeading(0, -11.31) == 349 && sdkHeading(0, 11.31) == 11 && sdkHeading(359, 0.6) == 0 && sdkHeading(1, -1.5) == 0,
           "rounds to the nearest degree, either side of north");

    windowVariation = 3.25;
    expect(hookSdkMagnetic(base, fakeMagneticModel), "hooks the shipped SDK DLL");
    expect(!hookSdkMagnetic(base, fakeMagneticModel), "not twice");
    for (const auto& [from, to] : pairs) {
        const double hooked = direction(&from, nullptr, to);
        const double want = sdkDirection(from, to, from.latitude * 0.1);
        expect(close(hooked, want), std::format("hooked DirectionTo from {},{}: {}, want {} (the start's variation)", from.latitude,
                                                from.longitude, hooked, want));
    }
    const auto atKirkenes = fakeReport(69.73, 29.89, 87.6);
    const FakePositionData report{&vtable, atKirkenes.data()};
    expect(heading(&report, nullptr) == sdkHeading(88, 6.973), std::format("hooked GetReportedHeading at the report: {}", heading(&report, nullptr)));
    fakeFlightPlan[0xF0 / 8] = 10, fakeFlightPlan[0xF8 / 8] = -45, fakeFlightPlan[0x128 / 8] = 2.2;
    const FakePositionData flightPlan{&vtable, nullptr};
    expect(heading(&flightPlan, nullptr) == sdkHeading(2, -4.5),
           std::format("hooked GetReportedHeading at the flight plan's position: {}", heading(&flightPlan, nullptr)));
    const FakePositionData nothing{nullptr, nullptr};
    expect(heading(&nothing, nullptr) == sdkHeading(0, 3.25), "no target: the window's variation, as shipped");
    *handlerSlot = nullptr;
    expect(heading(&report, nullptr) == 0, "no handler: 0, as shipped");
    const SdkPosition from{60, 10};
    expect(close(direction(&from, nullptr, {70, 25}), sdkDirection(from, {70, 25}, 0)), "no handler: the true bearing, as shipped");
    *handlerSlot = &plugInHandler;

    unhookSdkMagnetic(base);
    windowVariation = -7.6;
    expect(close(direction(&from, nullptr, {70, 25}), sdkDirection(from, {70, 25}, -7.6)), "unhooked: DirectionTo as shipped");
    expect(heading(&report, nullptr) == sdkHeading(88, -7.6), "unhooked: GetReportedHeading as shipped");
    expect(hookSdkMagnetic(base, fakeMagneticModel), "hooks again once restored");
    unhookSdkMagnetic(base);

    auto* const firstByte = reinterpret_cast<std::uint8_t*>(base + 0x1D70);
    DWORD protection = 0;
    VirtualProtect(firstByte, 1, PAGE_EXECUTE_READWRITE, &protection);
    *firstByte = 0xCC;
    expect(!hookSdkMagnetic(base, fakeMagneticModel), "refuses an SDK DLL whose code differs");
    *firstByte = 0x55;
    VirtualProtect(firstByte, 1, protection, &protection);
    *handlerSlot = nullptr;
    FreeLibrary(module);
}

// Runs the projection functions of a EuroScope.exe copy the patcher wrote (patcher/tests run this),
// through the entry points EuroScope's own callers use, against the plug-in's projection.
void exeProjectionMatches(const std::wstring& path, ExeProjection::Kind expected) {
    // Mapped as an image and relocated, but nothing in it runs except what the test calls.
    const HMODULE module = LoadLibraryExW(path.c_str(), nullptr, DONT_RESOLVE_DLL_REFERENCES);
    expect(module != nullptr, std::format("loads the exe (error {})", GetLastError()));
    if (!module) return;
    const auto base = static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(module));
    expect(base != preferredImageBase, "loaded elsewhere than its preferred base, so relocation is exercised");

    const ExeProjection exe = ExeProjection::of(base);
    expect(exe.kind() == expected, std::format("recognised as {}", describe(exe.kind())));

    auto* const referenceLongitude = reinterpret_cast<double*>(base + 0x1BF8B0);
    auto* const referenceLatitude = reinterpret_cast<double*>(base + 0x1BF8B8);
    auto* const kx = reinterpret_cast<double*>(base + 0x1BA090);
    const auto toPlane = reinterpret_cast<ToPlane>(base + 0x40700);
    const auto fromPlane = reinterpret_cast<FromPlane>(base + 0x40940);

    int compared = 0;
    for (const LatLon centre : {gardermoen, tromso, LatLon{Degrees{-33.9}, Degrees{151.2}}, LatLon{Degrees{0}, Degrees{179.5}},
                                LatLon{Degrees{88}, Degrees{-40}}}) {
        // What UseAsReference (.dcenter) writes.
        *referenceLongitude = centre.longitude.value;
        *referenceLatitude = centre.latitude.value;
        *kx = 60 * std::cos(centre.latitude.value * radiansPerDegree);
        expect(exe.reference() && exe.reference()->latitude == centre.latitude, "reads the centre EuroScope set");
        const MapProjection projection{exe.mode(), centre};

        for (double latitude = -89; latitude <= 89; latitude += 8.9) {
            for (double longitude = -180; longitude < 180; longitude += 7.5) {
                const LatLon point{Degrees{latitude}, Degrees{longitude}};
                const EuroScopeCoord coord{longitude, latitude, true};
                ChxCoord plane{1, 1};
                const ChxCoord* const returned = toPlane(&coord, &plane);
                const PlaneNm want = projection.forward(point);
                const auto where = std::format("{} {} around {} {}", latitude, longitude, centre.latitude.value, centre.longitude.value);
                expect(returned == &plane, "returns its argument: " + where);
                expect(close(plane.x, want.x) && close(plane.y, want.y),
                       std::format("forward {}: ({}, {}), want ({}, {})", where, plane.x, plane.y, want.x, want.y));

                EuroScopeCoord back{0, 0, false};
                fromPlane(&back, &plane);
                const LatLon wantBack = projection.inverse({plane.x, plane.y});
                expect(back.valid && close(back.latitude, wantBack.latitude.value) && sameLongitude(back.longitude, wantBack.longitude.value),
                       std::format("inverse {}: {} {}, want {} {}", where, back.latitude, back.longitude, wantBack.latitude.value,
                                   wantBack.longitude.value));
                ++compared;
            }
        }

        const EuroScopeCoord invalid{10, 60, false};
        ChxCoord zeroed{1, 1};
        toPlane(&invalid, &zeroed);
        expect(zeroed.x == 0 && zeroed.y == 0, "an invalid position projects to (0, 0)");

        EuroScopeCoord atCentre{0, 0, false};
        const ChxCoord origin{0, 0};
        fromPlane(&atCentre, &origin);
        expect(atCentre.valid && close(atCentre.latitude, centre.latitude.value) && sameLongitude(atCentre.longitude, centre.longitude.value),
               "the origin is the centre");
    }
    // Thousands of calls: an x87 register left behind would have overflowed the stack into NaNs.
    expect(compared > 1000, std::format("{} points compared", compared));
    if (expected == ExeProjection::Kind::Stereographic) {
        exeCurvesParallels(base, toPlane, fromPlane);
        exeFindsGrabCentre(base, toPlane, fromPlane);
        exeMagneticHeadings(base);
        exeMagneticSites(base);
        exeDistanceLabel(base);
        exeEmptiesSectorPolygons(base);
    } else {
        expect(!installMagneticModel(base, fakeMagneticModel), "an exe without the patch keeps its sector variation");
    }
    FreeLibrary(module);
}

}  // namespace

int main(int argc, char** argv) {
    // `--exe <path> flat|stereographic`: only the exe check, for patcher/tests.
    if (argc == 4 && std::string_view{argv[1]} == "--exe") {
        const std::string_view kind{argv[3]};
        const std::string path{argv[2]};
        exeProjectionMatches(std::wstring(path.begin(), path.end()),
                             kind == "stereographic" ? ExeProjection::Kind::Stereographic : ExeProjection::Kind::Flat);
        std::cout << (failures ? "FAILED" : "exe projection matches") << " (" << failures << " failures)\n";
        return failures ? 1 : 0;
    }

    const std::vector<std::function<void()>> tests{ignoresOtherCommands, parsesView,  parsesViewWithReserves,
                                                    parsesReleaseAndStatus, parsesCentreAndReady, channelRoundTrip, rejectsMalformedCommands,
                                                    centresViewWithoutReserves, keepsCentreBetweenReserves, parsesStatusLine,
                                                    stereographicMatchesFlatScaleAtCentre, stereographicRoundTrips,
                                                    stereographicKeepsHeadingsFarFromCentre, stereographicRadiusFollowsDistance,
                                                    stereographicStaysFiniteAtAntipode, formatsSectorCoordinates, magneticModelMatchesNoaa, decimalYearCountsTheYear, matchesRelocatedCode,
                                                    encodesJumps, equirectangularIsEuroScopes,
                                                    centresViewInStereographicPlane, parsesCurve, interpolatesGreatCircles,
                                                    interpolatesParallels, bendsLinesInPixels, refusesUndrawablePoints};
    for (const auto& test : tests) test();
    // `--sdk <EuroScopePlugInDll.dll>`: also the SDK's magnetic hooks, against the shipped DLL.
    if (argc == 3 && std::string_view{argv[1]} == "--sdk") {
        const std::string path{argv[2]};
        sdkMagneticHooks(std::wstring(path.begin(), path.end()));
    }
    std::cout << (failures ? "FAILED" : "all tests passed") << " (" << tests.size() << " tests, " << failures << " failures)\n";
    return failures ? 1 : 0;
}
