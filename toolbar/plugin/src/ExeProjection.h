#pragma once

#include "Projection.h"
#include "Units.h"

#include <cstdint>
#include <optional>

namespace ew {

// The projection a loaded EuroScope.exe draws with, read from its code. EWPatcher's Stereographic
// patch puts the projection into the exe itself (patcher/caves/Stereographic.asm), so every drawing,
// mouse and SDK path uses it from the process's first frame; the plug-in only needs to know which
// plane EuroScope lays its display area out in, to frame views in the same one.
class ExeProjection {
public:
    enum class Kind {
        Flat,           // EuroScope 3.2.3.2's own code
        Stereographic,  // the patcher's Stereographic patch
        Unrecognised,   // another build, or another tool changed the projection functions
    };

    // The EuroScope.exe this plug-in runs in.
    [[nodiscard]] static ExeProjection ofThisProcess();
    // A 3.2.3.2 image loaded at `imageBase`, whatever its patch.
    [[nodiscard]] static ExeProjection of(std::uint32_t imageBase);

    [[nodiscard]] Kind kind() const { return kind_; }
    // The plane to frame views in: EuroScope's own when the code is unrecognised.
    [[nodiscard]] ProjectionMode mode() const {
        return kind_ == Kind::Stereographic ? ProjectionMode::Stereographic : ProjectionMode::Flat;
    }
    // EuroScope's .dcenter point; only read from a recognised image.
    [[nodiscard]] std::optional<LatLon> reference() const;

private:
    ExeProjection(Kind kind, std::uint32_t imageBase) : kind_{kind}, imageBase_{imageBase} {}

    Kind kind_;
    std::uint32_t imageBase_;
};

[[nodiscard]] std::string_view describe(ExeProjection::Kind kind);

}  // namespace ew
