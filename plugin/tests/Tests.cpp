#include "../src/Command.h"
#include "../src/Geo.h"

#include <cmath>
#include <functional>
#include <iostream>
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

bool near(double a, double b, double tolerance = 1e-9) { return std::abs(a - b) <= tolerance; }

const ew::Command* commandOf(const std::optional<ew::ParseResult>& result) {
    return result ? std::get_if<ew::Command>(&*result) : nullptr;
}

bool isError(const std::optional<ew::ParseResult>& result) {
    return result && std::holds_alternative<ew::ParseError>(*result);
}

using namespace ew;

void ignoresOtherCommands() {
    expect(!parseCommand(".dcenter ENGM"), "other dot commands are not ours");
    expect(!parseCommand(".ewx view 1 2 3"), "prefix must be a whole word");
    expect(!parseCommand(""), "empty line");
}

void parsesView() {
    const auto result = parseCommand("  .ew   view 60.1939 11.1004 0.221  ");
    const auto* command = commandOf(result);
    expect(command && std::holds_alternative<ShowView>(*command), "view parses");
    if (!command) return;
    const View expected{.centre = {Degrees{60.1939}, Degrees{11.1004}}, .scale = PixelsPerMetre{0.221}, .reserves = std::nullopt};
    expect(std::get<ShowView>(*command).view == expected, "view values");
}

void parsesViewWithReserves() {
    const auto* command = commandOf(parseCommand(".ew view 60 11 0.2 24 95"));
    expect(command && std::get<ShowView>(*command).view.reserves == Reserves{Pixels{24}, Pixels{95}}, "reserves");
}

void parsesReleaseAndStatus() {
    const auto* release = commandOf(parseCommand(".ew release"));
    expect(release && std::holds_alternative<ReleaseView>(*release), "release");
    const auto* status = commandOf(parseCommand(".ew status"));
    expect(status && std::holds_alternative<ReportStatus>(*status), "status");
}

void rejectsMalformedCommands() {
    for (const std::string_view line : {".ew", ".ew view", ".ew view 60 11", ".ew view a 11 0.2", ".ew view 60 11 0.2 24",
                                        ".ew view 60 11 0", ".ew view 91 11 0.2", ".ew view 60 181 0.2",
                                        ".ew view 60 11 0.2 -1 0", ".ew status now", ".ew zoom"}) {
        expect(isError(parseCommand(line)), line);
    }
}

void centresViewWithoutReserves() {
    const View view{.centre = {Degrees{60}, Degrees{11}}, .scale = PixelsPerMetre{0.25}, .reserves = std::nullopt};
    const PixelRect radar{Pixels{0}, Pixels{0}, Pixels{1000}, Pixels{500}};
    const GeoArea area = displayArea(view, {}, radar);
    const double halfLat = 1000.0 / 110574.0;
    expect(near(area.southWest.latitude.value, 60 - halfLat) && near(area.northEast.latitude.value, 60 + halfLat), "latitude span");
    const double halfLon = 2000.0 / (111320.0 * std::cos(60 * 3.14159265358979323846 / 180));
    expect(near(area.southWest.longitude.value, 11 - halfLon) && near(area.northEast.longitude.value, 11 + halfLon), "longitude span");
}

void keepsCentreBetweenReserves() {
    const View view{.centre = {Degrees{60}, Degrees{11}}, .scale = PixelsPerMetre{0.5}, .reserves = std::nullopt};
    const PixelRect radar{Pixels{100}, Pixels{50}, Pixels{500}, Pixels{550}};
    const GeoArea area = displayArea(view, {Pixels{100}, Pixels{0}}, radar);
    const double above = (100 + 200) / 0.5 / 110574.0;
    const double below = 200 / 0.5 / 110574.0;
    expect(near(area.northEast.latitude.value, 60 + above) && near(area.southWest.latitude.value, 60 - below), "asymmetric reserves");
}

}  // namespace

int main() {
    const std::vector<std::function<void()>> tests{ignoresOtherCommands, parsesView,  parsesViewWithReserves,
                                                    parsesReleaseAndStatus, rejectsMalformedCommands,
                                                    centresViewWithoutReserves, keepsCentreBetweenReserves};
    for (const auto& test : tests) test();
    std::cout << (failures ? "FAILED" : "all tests passed") << " (" << tests.size() << " tests, " << failures << " failures)\n";
    return failures ? 1 : 0;
}
