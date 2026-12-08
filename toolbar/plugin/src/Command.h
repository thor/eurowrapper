#pragma once

#include "Geo.h"
#include "StatusLine.h"

#include <expected>
#include <optional>
#include <string>
#include <string_view>
#include <variant>

namespace ew {

struct ShowView {
    View view;
    constexpr bool operator==(const ShowView&) const = default;
};

struct ReleaseView {
    constexpr bool operator==(const ReleaseView&) const = default;
};

struct ReportStatus {
    constexpr bool operator==(const ReportStatus&) const = default;
};

// ".dcenter <airport>": moves EuroScope's projection centre, which the SDK doesn't expose.
struct CentreProjection {
    std::string airport;
    bool operator==(const CentreProjection&) const = default;
};

struct QueryReady {
    constexpr bool operator==(const QueryReady&) const = default;
};

// ".ew statusline shown|chatonly|hidden": EuroScope's status line, for the whole process.
struct SetStatusLine {
    StatusLine mode;
    constexpr bool operator==(const SetStatusLine&) const = default;
};

using Command =
    std::variant<ShowView, ReleaseView, ReportStatus, CentreProjection, QueryReady, SetStatusLine>;

struct ParseError {
    std::string message;
};

using ParseResult = std::expected<Command, ParseError>;

inline constexpr std::string_view commandPrefix = ".ew";
inline constexpr std::string_view usage =
    ".ew view <lat> <lon> <px per metre> [<top px> <bottom px>] | .ew dcenter <ICAO> | .ew statusline shown|chatonly|hidden | .ew release | .ew status | .ew ready";

// std::nullopt when the line is not an .ew command, so EuroScope can offer it to others.
[[nodiscard]] std::optional<ParseResult> parseCommand(std::string_view line);

}  // namespace ew
