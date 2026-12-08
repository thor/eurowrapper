#pragma once

#include "Protocol.h"

#include <cstdint>

namespace ew {

// EuroScope's status line: the command row, the chat lines and the handler tabs below the radar.
// The values are the modes the patched EuroScope.exe takes (EWPatcher's HideableStatusLine patch,
// patcher/src/EWPatcher.Core/HideableStatusLinePatch.cs; docs/euroscope/status-line.md).
enum class StatusLine : std::uintptr_t {
    Shown = 1,
    ChatOnly = 2,  // no command row; chat lines and tabs stay
    Hidden = 3,
};

// Switches this process's status line and lays EuroScope's window out again; radar screens re-frame
// their views when their area changes. A hidden command line still takes typed and sent commands.
// NotReady while EuroScope's window isn't up; Unsupported when EuroScope.exe lacks the patch.
protocol::Reply setStatusLine(StatusLine mode);

}  // namespace ew
