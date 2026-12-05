#include "../src/Channel.h"
#include "../src/Command.h"
#include "../src/Geo.h"

#include <cmath>
#include <format>
#include <string>
#include <utility>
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
                                        ".ew dcenter EN", ".ew dcenter ENGMX", ".ew dcenter EN-M", ".ew ready now"}) {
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

}  // namespace

int main() {
    const std::vector<std::function<void()>> tests{ignoresOtherCommands, parsesView,  parsesViewWithReserves,
                                                    parsesReleaseAndStatus, parsesCentreAndReady, channelRoundTrip, rejectsMalformedCommands,
                                                    centresViewWithoutReserves, keepsCentreBetweenReserves};
    for (const auto& test : tests) test();
    std::cout << (failures ? "FAILED" : "all tests passed") << " (" << tests.size() << " tests, " << failures << " failures)\n";
    return failures ? 1 : 0;
}
