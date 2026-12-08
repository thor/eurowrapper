#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <span>

namespace ew {

// A function in EuroScope.exe as the supported build has it. EuroScope.exe is built for ASLR, so the
// 4-byte absolute addresses at `relocations` move with the image.
struct CodeSite {
    std::uint32_t rva;
    std::span<const std::uint8_t> original;
    std::span<const std::size_t> relocations;
};

inline constexpr std::uint32_t preferredImageBase = 0x400000;

// Whether `live` is the site's original code once loaded at preferredImageBase + `relocationDelta`,
// so a different build, or another plug-in's hook, is never overwritten.
[[nodiscard]] bool matchesOriginal(std::span<const std::uint8_t> live, const CodeSite& site, std::uint32_t relocationDelta);

inline constexpr std::size_t jumpSize = 5;

// JMP rel32 from `from` to `to`.
[[nodiscard]] std::array<std::uint8_t, jumpSize> jumpInstruction(std::uint32_t from, std::uint32_t to);

}  // namespace ew
