#pragma once

#include <cstdint>

namespace ew {

// EuroScope's distance tool (0x434130) draws its line, placed or under the cursor, as one
// CDC::LineTo between its projected ends (docs/euroscope/stereographic.md, "Lines drawn outside the
// cache"). This redirects that call, in the EuroScope.exe loaded at `imageBase`, to draw the great
// circle its heading and distance describe. False, changing nothing, unless the site is 3.2.3.2's.
[[nodiscard]] bool hookDistanceTool(std::uint32_t imageBase);
void unhookDistanceTool(std::uint32_t imageBase);

}  // namespace ew
