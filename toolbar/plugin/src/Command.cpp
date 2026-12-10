#include "Command.h"

#include <algorithm>
#include <cctype>
#include <charconv>
#include <cmath>
#include <format>
#include <ranges>
#include <span>
#include <vector>

namespace ew {

namespace {

std::vector<std::string_view> tokenize(std::string_view line) {
    return line | std::views::split(' ') | std::views::filter([](auto&& word) { return !std::ranges::empty(word); }) |
           std::views::transform([](auto&& word) { return std::string_view{word}; }) | std::ranges::to<std::vector>();
}

std::expected<double, ParseError> parseNumber(std::string_view token) {
    double value{};
    const auto* const last = token.data() + token.size();
    const auto [end, error] = std::from_chars(token.data(), last, value);
    if (error != std::errc{} || end != last) return std::unexpected{ParseError{std::format("'{}' is not a number", token)}};
    return value;
}

std::expected<std::vector<double>, ParseError> parseNumbers(std::span<const std::string_view> tokens) {
    std::vector<double> numbers;
    numbers.reserve(tokens.size());
    for (const auto token : tokens) {
        const auto number = parseNumber(token);
        if (!number) return std::unexpected{number.error()};
        numbers.push_back(*number);
    }
    return numbers;
}

std::expected<View, ParseError> toView(const std::vector<double>& numbers) {
    View view{
        .centre = {Degrees{numbers[0]}, Degrees{numbers[1]}},
        .scale = PixelsPerMetre{numbers[2]},
        .reserves = std::nullopt,
    };
    if (std::abs(view.centre.latitude.value) > 90) return std::unexpected{ParseError{"latitude out of range"}};
    if (std::abs(view.centre.longitude.value) > 180) return std::unexpected{ParseError{"longitude out of range"}};
    if (view.scale <= PixelsPerMetre{0}) return std::unexpected{ParseError{"scale must be positive"}};

    if (numbers.size() == 5) {
        view.reserves = Reserves{Pixels{numbers[3]}, Pixels{numbers[4]}};
        if (view.reserves->top < Pixels{0} || view.reserves->bottom < Pixels{0}) {
            return std::unexpected{ParseError{"reserves can't be negative"}};
        }
    }
    return view;
}

ParseResult parseView(std::span<const std::string_view> args) {
    if (args.size() != 3 && args.size() != 5) return std::unexpected{ParseError{std::string{usage}}};
    return parseNumbers(args).and_then(toView).transform([](const View& view) { return Command{ShowView{view}}; });
}

ParseResult parseCentre(std::span<const std::string_view> args) {
    const auto isAlphanumeric = [](char c) { return std::isalnum(static_cast<unsigned char>(c)) != 0; };
    const auto toUpper = [](char c) { return static_cast<char>(std::toupper(static_cast<unsigned char>(c))); };
    if (args.size() != 1 || args[0].size() < 3 || args[0].size() > 4 || !std::ranges::all_of(args[0], isAlphanumeric)) {
        return std::unexpected{ParseError{".ew dcenter <ICAO>"}};
    }
    return Command{CentreProjection{args[0] | std::views::transform(toUpper) | std::ranges::to<std::string>()}};
}

ParseResult parseStatusLine(std::span<const std::string_view> args) {
    if (args.size() == 1 && args[0] == "shown") return Command{SetStatusLine{StatusLine::Shown}};
    if (args.size() == 1 && args[0] == "chatonly") return Command{SetStatusLine{StatusLine::ChatOnly}};
    if (args.size() == 1 && args[0] == "hidden") return Command{SetStatusLine{StatusLine::Hidden}};
    return std::unexpected{ParseError{".ew statusline shown|chatonly|hidden"}};
}

ParseResult parseCurve(std::span<const std::string_view> args) {
    if (args.empty()) return Command{ReportCurves{}};
    const ParseError error{".ew curve [maps|separation|qdm|distance|all on|off]"};
    if (args.size() != 2 || (args[1] != "on" && args[1] != "off")) return std::unexpected{error};
    const bool on = args[1] == "on";
    if (args[0] == "all") return Command{SetCurve{std::nullopt, on}};
    const auto tool = curveToolNamed(args[0]);
    if (!tool) return std::unexpected{error};
    return Command{SetCurve{tool, on}};
}

}  // namespace

std::optional<ParseResult> parseCommand(std::string_view line) {
    const auto tokens = tokenize(line);
    if (tokens.empty() || tokens.front() != commandPrefix) return std::nullopt;

    const auto args = std::span{tokens}.subspan(1);
    if (args.empty()) return std::unexpected{ParseError{std::string{usage}}};

    const auto verb = args.front();
    const auto rest = args.subspan(1);
    if (verb == "view") return parseView(rest);
    if (verb == "release" && rest.empty()) return Command{ReleaseView{}};
    if (verb == "status" && rest.empty()) return Command{ReportStatus{}};
    if (verb == "ready" && rest.empty()) return Command{QueryReady{}};
    if (verb == "dcenter") return parseCentre(rest);
    if (verb == "statusline") return parseStatusLine(rest);
    if (verb == "curve") return parseCurve(rest);
    return std::unexpected{ParseError{std::string{usage}}};
}

}  // namespace ew
