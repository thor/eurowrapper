#include "CodePatch.h"

#include <algorithm>
#include <bit>
#include <cstring>

namespace ew {

bool matchesOriginal(std::span<const std::uint8_t> live, const CodeSite& site, std::uint32_t relocationDelta) {
    if (live.size() != site.original.size()) return false;
    std::array<std::uint8_t, 256> expected{};
    if (site.original.size() > expected.size()) return false;
    std::ranges::copy(site.original, expected.begin());
    for (const std::size_t offset : site.relocations) {
        if (offset + 4 > site.original.size()) return false;
        std::uint32_t address{};
        std::memcpy(&address, &expected[offset], sizeof address);
        address += relocationDelta;
        std::memcpy(&expected[offset], &address, sizeof address);
    }
    return std::ranges::equal(live, std::span{expected}.first(live.size()));
}

std::array<std::uint8_t, jumpSize> jumpInstruction(std::uint32_t from, std::uint32_t to) {
    const auto displacement = std::bit_cast<std::array<std::uint8_t, 4>>(to - (from + static_cast<std::uint32_t>(jumpSize)));
    return {0xE9, displacement[0], displacement[1], displacement[2], displacement[3]};
}

}  // namespace ew
