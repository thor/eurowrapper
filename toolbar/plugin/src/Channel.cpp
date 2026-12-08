#include "Channel.h"

#include <format>
#include <string>
#include <utility>

#pragma comment(lib, "user32")

extern "C" IMAGE_DOS_HEADER __ImageBase;

namespace ew {

namespace {

HINSTANCE moduleInstance() { return reinterpret_cast<HINSTANCE>(&__ImageBase); }

}  // namespace

Channel::Channel(Handler handler) : handler_{std::move(handler)} {
    const std::wstring className{protocol::windowClass};
    const WNDCLASSEXW windowClass{
        .cbSize = sizeof(WNDCLASSEXW),
        .lpfnWndProc = &Channel::windowProc,
        .hInstance = moduleInstance(),
        .lpszClassName = className.c_str(),
    };
    RegisterClassExW(&windowClass);  // fails harmlessly when a second instance already registered it

    const std::wstring title = std::format(L"{}{}", protocol::windowTitlePrefix, GetCurrentProcessId());
    window_.reset(CreateWindowExW(0, className.c_str(), title.c_str(), 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr,
                                  moduleInstance(), this));
}

Channel::~Channel() {
    window_.reset();
    UnregisterClassW(std::wstring{protocol::windowClass}.c_str(), moduleInstance());
}

LRESULT CALLBACK Channel::windowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    if (message == WM_NCCREATE) {
        const auto* create = reinterpret_cast<const CREATESTRUCTW*>(lParam);
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(create->lpCreateParams));
    } else if (message == WM_COPYDATA) {
        const auto* self = reinterpret_cast<const Channel*>(GetWindowLongPtrW(window, GWLP_USERDATA));
        const auto* data = reinterpret_cast<const COPYDATASTRUCT*>(lParam);
        if (!self || data->dwData != protocol::copyDataTag) return std::to_underlying(protocol::Reply::NotHandled);
        const std::string_view text{static_cast<const char*>(data->lpData), data->cbData};
        return std::to_underlying(self->handler_(text));
    }
    return DefWindowProcW(window, message, wParam, lParam);
}

}  // namespace ew
