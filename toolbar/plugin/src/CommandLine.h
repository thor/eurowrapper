#pragma once

#include "Win32.h"

#include <string_view>

namespace ew {

// EuroScope's main dialog in this process, which holds the command line; null until it is up.
HWND euroScopeDialog();

// Types a command into this EuroScope process's own command line and presses Enter. The keys are
// posted, so EuroScope handles them after the current message, like a real key press.
// False when the command line can't be found.
bool typeCommand(std::string_view command);

// Presses Esc in this process's command line, which collapses EuroScope's chat lines (the handler
// tabs stay). Posted like typeCommand. False when the command line can't be found.
bool pressEscape();

}  // namespace ew
