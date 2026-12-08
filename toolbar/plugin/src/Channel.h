#pragma once

#include "Protocol.h"
#include "Win32.h"

#include <functional>
#include <memory>
#include <string_view>

namespace ew {

// A hidden message-only window named "EW-<process id>" that hands the text of tagged WM_COPYDATA
// messages to a handler on the thread that created it, and returns the handler's reply.
class Channel {
public:
    using Handler = std::function<protocol::Reply(std::string_view)>;

    explicit Channel(Handler handler);
    ~Channel();
    Channel(const Channel&) = delete;
    Channel& operator=(const Channel&) = delete;

private:
    static LRESULT CALLBACK windowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);

    struct WindowDeleter {
        void operator()(HWND window) const { DestroyWindow(window); }
    };

    Handler handler_;
    std::unique_ptr<std::remove_pointer_t<HWND>, WindowDeleter> window_;
};

}  // namespace ew
