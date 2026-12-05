#pragma once

#include <string_view>

namespace ew {

// Types a command into this EuroScope process's own command line and presses Enter. The keys are
// posted, so EuroScope handles them after the current message, like a real key press.
// False when the command line can't be found.
bool typeCommand(std::string_view command);

}  // namespace ew
