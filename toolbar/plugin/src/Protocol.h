#pragma once

#include <cstdint>
#include <string_view>

// The contract with PluginChannel (toolbar/src/EWLayout.Core/Native.cs), which finds each
// EuroScope process's channel window and sends it the same text as the typed ".ew" commands in a
// WM_COPYDATA message.
namespace ew::protocol {

inline constexpr std::wstring_view windowClass = L"EuroWrapperChannel";
inline constexpr std::wstring_view windowTitlePrefix = L"EW-";  // followed by the process id
inline constexpr std::uintptr_t copyDataTag = 0x45570001;       // COPYDATASTRUCT::dwData

enum class Reply : int {
    NotHandled = 0,  // not an .ew command
    Ok = 1,
    Invalid = 2,     // malformed command
    NotReady = 3,    // no radar screen with a loaded ASR yet, or no command line to type into
    // 4 meant "this EuroScope build can't take the projection hook", before the projection moved
    // into EWPatcher; don't reuse it.
    Unsupported = 5, // this EuroScope.exe lacks the EWPatcher patch the command needs
};

}  // namespace ew::protocol
