#pragma once

#include <cstdint>
#include <span>

namespace ew {

// Overwrites code or an import slot of a module loaded in this process. False, writing nothing, when
// the memory can't be made writable.
[[nodiscard]] bool writeProtected(std::uint32_t address, std::span<const std::uint8_t> bytes);

}  // namespace ew