#include "ProcessMemory.h"

#include "Win32.h"

#include <cstring>

namespace ew {

bool writeProtected(std::uint32_t address, std::span<const std::uint8_t> bytes) {
    void* const at = reinterpret_cast<void*>(address);
    DWORD protection = 0;
    if (!VirtualProtect(at, bytes.size(), PAGE_EXECUTE_READWRITE, &protection)) return false;
    std::memcpy(at, bytes.data(), bytes.size());
    VirtualProtect(at, bytes.size(), protection, &protection);
    FlushInstructionCache(GetCurrentProcess(), at, bytes.size());
    return true;
}

}  // namespace ew