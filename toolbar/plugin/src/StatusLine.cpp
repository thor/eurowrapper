#include "StatusLine.h"

#include "CommandLine.h"
#include "Win32.h"

#include <utility>

#pragma comment(lib, "user32")

namespace ew {

namespace {

// The patch's contract: the dialog stores wParam as the mode and answers "EW"; an unpatched one
// leaves the message to DefWindowProc, which answers 0.
constexpr UINT setModeMessage = 0xBE57;
constexpr LRESULT patchedReply = 0x5745;

}  // namespace

protocol::Reply setStatusLine(StatusLine mode) {
    const HWND dialog = euroScopeDialog();
    if (!dialog) return protocol::Reply::NotReady;
    if (SendMessageW(dialog, setModeMessage, std::to_underlying(mode), 0) != patchedReply) {
        return protocol::Reply::Unsupported;
    }

    // EuroScope lays out only on WM_SIZE, where the patch reads the mode. Posted, so the command
    // that asked finishes first.
    RECT client{};
    GetClientRect(dialog, &client);
    PostMessageW(dialog, WM_SIZE, SIZE_RESTORED, MAKELPARAM(client.right, client.bottom));
    // Between the chat-only and hidden modes the radar keeps its size, so nothing else repaints it.
    RedrawWindow(dialog, nullptr, nullptr, RDW_INVALIDATE | RDW_ALLCHILDREN);
    return protocol::Reply::Ok;
}

}  // namespace ew
