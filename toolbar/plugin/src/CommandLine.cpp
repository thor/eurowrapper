#include "CommandLine.h"

#include "Win32.h"

#include <array>
#include <string>
#include <string_view>

#pragma comment(lib, "user32")

namespace ew {

namespace {

constexpr int commandEditId = 1003;

struct Search {
    DWORD processId;
    HWND edit;
};

BOOL CALLBACK findCommandEdit(HWND window, LPARAM state) {
    auto& search = *reinterpret_cast<Search*>(state);
    DWORD owner{};
    GetWindowThreadProcessId(window, &owner);
    if (owner != search.processId || !IsWindowVisible(window)) return TRUE;

    std::array<wchar_t, 64> className{};
    GetClassNameW(window, className.data(), static_cast<int>(className.size()));
    if (std::wstring_view{className.data()} != L"#32770") return TRUE;

    search.edit = GetDlgItem(window, commandEditId);
    return search.edit ? FALSE : TRUE;
}

HWND commandEdit() {
    Search search{.processId = GetCurrentProcessId(), .edit = nullptr};
    EnumWindows(&findCommandEdit, reinterpret_cast<LPARAM>(&search));
    return search.edit;
}

}  // namespace

HWND euroScopeDialog() {
    const HWND edit = commandEdit();
    return edit ? GetParent(edit) : nullptr;
}

bool typeCommand(std::string_view command) {
    const HWND edit = commandEdit();
    if (!edit) return false;

    const std::string text{command};
    SendMessageA(edit, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(text.c_str()));
    PostMessageA(edit, WM_KEYDOWN, VK_RETURN, 0x001C0001);
    PostMessageA(edit, WM_KEYUP, VK_RETURN, static_cast<LPARAM>(0xC01C0001));
    return true;
}

bool pressEscape() {
    const HWND edit = commandEdit();
    if (!edit) return false;

    PostMessageA(edit, WM_KEYDOWN, VK_ESCAPE, 0x00010001);
    PostMessageA(edit, WM_KEYUP, VK_ESCAPE, static_cast<LPARAM>(0xC0010001));
    return true;
}

}  // namespace ew
