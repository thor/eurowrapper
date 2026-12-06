#pragma once

#include "CodePatch.h"
#include "Projection.h"
#include "Units.h"

#include <array>
#include <cstdint>
#include <expected>
#include <optional>
#include <string>

namespace ew {

// Replaces EuroScope's flat projection, process-wide, by redirecting the two functions every drawing
// and mouse path goes through (lat/lon to map plane and back) to a stereographic projection around
// the same .dcenter point. The SDK has no say in the projection; this works only on the EuroScope
// build whose code it recognises, and puts the original code back when switched off or destroyed.
class ProjectionHook {
public:
    ProjectionHook() = default;
    ProjectionHook(const ProjectionHook&) = delete;
    ProjectionHook& operator=(const ProjectionHook&) = delete;
    ~ProjectionHook();

    // True when the mode changed, so EuroScope's cached map needs re-projecting.
    [[nodiscard]] std::expected<bool, std::string> set(ProjectionMode mode);
    [[nodiscard]] ProjectionMode mode() const { return mode_; }

    // EuroScope's .dcenter point; known once the hook has recognised EuroScope.
    [[nodiscard]] std::optional<LatLon> reference() const;

private:
    ProjectionMode mode_ = ProjectionMode::Flat;
    std::array<std::array<std::uint8_t, jumpSize>, 2> saved_{};
};

}  // namespace ew
