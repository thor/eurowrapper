#include "Command.h"

#include <algorithm>
#include <charconv>
#include <cmath>
#include <format>
#include <span>
#include <vector>

namespace ew {

namespace {

std::vector<std::string_view> tokenize(std::string_view line) {
    constexpr std::string_view blanks = " \t";
    std::vector<std::string_view> tokens;
    auto start = line.find_first_not_of(blanks);
    while (start != std::string_view::npos) {
        const auto end = std::min(line.find_first_of(blanks, start), line.size());
        tokens.push_back(line.substr(start, end - start));
        start = line.find_first_not_of(blanks, end);
    }
    return tokens;
}

std::optional<double> parseNumber(std::string_view token) {
    double value{};
    const auto* const last = token.data() + token.size();
    const auto [end, error] = std::from_chars(token.data(), last, value);
    if (error != std::errc{} || end != last) return std::nullopt;
    return value;
}

ParseResult parseView(std::span<const std::string_view> args) {
    if (args.size() != 3 && args.size() != 5) return ParseError{std::string{usage}};

    std::vector<double> numbers;
    for (const auto arg : args) {
        const auto number = parseNumber(arg);
        if (!number) return ParseError{std::format("'{}' is not a number", arg)};
        numbers.push_back(*number);
    }

    View view{
        .centre = {Degrees{numbers[0]}, Degrees{numbers[1]}},
        .scale = PixelsPerMetre{numbers[2]},
        .reserves = std::nullopt,
    };
    if (std::abs(view.centre.latitude.value) > 90) return ParseError{"latitude out of range"};
    if (std::abs(view.centre.longitude.value) > 180) return ParseError{"longitude out of range"};
    if (view.scale <= PixelsPerMetre{0}) return ParseError{"scale must be positive"};

    if (numbers.size() == 5) {
        view.reserves = Reserves{Pixels{numbers[3]}, Pixels{numbers[4]}};
        if (view.reserves->top < Pixels{0} || view.reserves->bottom < Pixels{0}) {
            return ParseError{"reserves can't be negative"};
        }
    }
    return Command{ShowView{view}};
}

}  // namespace

std::optional<ParseResult> parseCommand(std::string_view line) {
    const auto tokens = tokenize(line);
    if (tokens.empty() || tokens.front() != commandPrefix) return std::nullopt;

    const auto args = std::span{tokens}.subspan(1);
    if (args.empty()) return ParseError{std::string{usage}};

    const auto verb = args.front();
    const auto rest = args.subspan(1);
    if (verb == "view") return parseView(rest);
    if (verb == "release" && rest.empty()) return Command{ReleaseView{}};
    if (verb == "status" && rest.empty()) return Command{ReportStatus{}};
    return ParseError{std::string{usage}};
}

}  // namespace ew
