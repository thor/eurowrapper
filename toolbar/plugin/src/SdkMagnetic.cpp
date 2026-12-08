#include "SdkMagnetic.h"

#include "CodePatch.h"
#include "Win32.h"

#include <array>
#include <cmath>
#include <cstddef>
#include <cstring>
#include <numbers>
#include <span>

namespace ew {

namespace {

// EuroScopePlugInDll.dll 3.2.3.2, preferred base 0x10000000 (docs/euroscope/magnetic.md, the variation sites).
// The global at 0x106D4 is EuroScope's CPlugInHandler; slot 0 of its vtable gives the variation, the
// window centre's under the Stereographic patch. The absolute address of that global moves with the
// DLL.
constexpr std::uint32_t sdkPreferredBase = 0x10000000;
constexpr std::uint32_t handlerRva = 0x106D4;

constexpr std::array<std::uint8_t, 9> directionOriginal{0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF8, 0x83, 0xEC, 0x20};
constexpr std::array<std::uint8_t, 15> headingOriginal{0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x08, 0x56, 0x8B,
                                                       0xF1, 0x8B, 0x0D, 0xD4, 0x06, 0x01, 0x10};
constexpr std::array<std::uint8_t, 15> trueNorthOriginal{0x56, 0x8B, 0xF1, 0x8B, 0x16, 0x85, 0xD2, 0x74,
                                                         0x45, 0x8B, 0x0D, 0xD4, 0x06, 0x01, 0x10};
constexpr std::array<std::uint8_t, 16> positionOriginal{0x55, 0x8B, 0xEC, 0x56, 0x8B, 0x75, 0x08, 0x0F,
                                                        0x57, 0xC0, 0x57, 0x8B, 0xF9, 0x0F, 0x11, 0x06};
constexpr std::array<std::size_t, 1> handlerOperand{11};

constexpr CodeSite directionTo{.rva = 0x1620, .original = directionOriginal, .relocations = {}};
constexpr CodeSite reportedHeading{.rva = 0x1FA0, .original = headingOriginal, .relocations = handlerOperand};
// Called, not replaced: the true heading, and the report's (or the flight plan's) position.
constexpr CodeSite reportedTrueHeading{.rva = 0x2040, .original = trueNorthOriginal, .relocations = handlerOperand};
constexpr CodeSite reportedPosition{.rva = 0x1D70, .original = positionOriginal, .relocations = {}};

// __thiscall members called as __fastcall: `this` in ECX, EDX unused, the callee pops the rest.
using TrueHeading = int(__fastcall*)(const void* data, void*);
using Position = SdkPosition*(__fastcall*)(const void* data, void*, SdkPosition* result);
using Variation = double(__fastcall*)(void* handler, void*);

// One SDK DLL per process.
struct Hooked {
    std::uint32_t base = 0;
    MagneticCorrection correction = nullptr;
    std::array<std::uint8_t, jumpSize> directionBytes{};
    std::array<std::uint8_t, jumpSize> headingBytes{};
};
Hooked hooked;

void* handler() { return *reinterpret_cast<void* const*>(hooked.base + handlerRva); }

double windowVariation(void* plugInHandler) {
    const auto* vtable = *static_cast<Variation* const*>(plugInHandler);
    return vtable[0](plugInHandler, nullptr);
}

double correctionAt(SdkPosition at) {
    // CEuroScopeCoord, as the exe's caves pass it: longitude, then latitude.
    const std::array<double, 2> coord{at.longitude, at.latitude};
    return hooked.correction(coord.data());
}

double __fastcall directionHook(const SdkPosition* from, void*, SdkPosition to) {
    // Without a handler, the SDK adds nothing.
    return sdkDirection(*from, to, handler() ? correctionAt(*from) : 0);
}

int __fastcall headingHook(const void* data, void*) {
    void* const plugInHandler = handler();
    if (!plugInHandler) return 0;
    const int trueHeading = reinterpret_cast<TrueHeading>(hooked.base + reportedTrueHeading.rva)(data, nullptr);
    // No radar target: the SDK's heading 0, plus the variation EuroScope gives.
    if (*static_cast<const std::uint32_t*>(data) == 0) return sdkHeading(trueHeading, windowVariation(plugInHandler));
    SdkPosition at{};
    reinterpret_cast<Position>(hooked.base + reportedPosition.rva)(data, nullptr, &at);
    return sdkHeading(trueHeading, correctionAt(at));
}

bool isOriginal(std::uint32_t base, const CodeSite& site) {
    return matchesOriginal(std::span{reinterpret_cast<const std::uint8_t*>(base + site.rva), site.original.size()}, site,
                           base - sdkPreferredBase);
}

void writeCode(std::uint32_t address, std::span<const std::uint8_t> bytes) {
    DWORD protection = 0;
    VirtualProtect(reinterpret_cast<void*>(address), bytes.size(), PAGE_EXECUTE_READWRITE, &protection);
    std::memcpy(reinterpret_cast<void*>(address), bytes.data(), bytes.size());
    VirtualProtect(reinterpret_cast<void*>(address), bytes.size(), protection, &protection);
    FlushInstructionCache(GetCurrentProcess(), reinterpret_cast<void*>(address), bytes.size());
}

template <typename Function>
void hook(std::uint32_t base, const CodeSite& site, Function* replacement, std::array<std::uint8_t, jumpSize>& saved) {
    const std::uint32_t at = base + site.rva;
    std::memcpy(saved.data(), reinterpret_cast<const void*>(at), saved.size());
    writeCode(at, jumpInstruction(at, static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(replacement))));
}

}  // namespace

double sdkDirection(SdkPosition from, SdkPosition to, double variation) {
    constexpr double pi = std::numbers::pi;
    const double fromLatitude = from.latitude / 180 * pi;
    const double toLatitude = to.latitude / 180 * pi;
    const double longitudes = (to.longitude - from.longitude) / 180 * pi;
    const double y = std::sin(longitudes);
    const double x = std::tan(toLatitude) * std::cos(fromLatitude) - std::cos(longitudes) * std::sin(fromLatitude);
    double direction = variation + (std::atan2(y, x) * 180 / pi + 360);
    while (direction <= 0) direction += 360;
    while (direction > 360) direction -= 360;
    return direction;
}

int sdkHeading(int trueHeading, double variation) {
    int heading = static_cast<int>(std::floor(variation + trueHeading + 0.5));
    if (heading < 0) heading += 360;
    if (heading >= 360) heading -= 360;
    return heading;
}

bool hookSdkMagnetic(std::uint32_t sdkBase, MagneticCorrection correction) {
    if (hooked.base) return false;
    for (const CodeSite* site : {&directionTo, &reportedHeading, &reportedTrueHeading, &reportedPosition}) {
        if (!isOriginal(sdkBase, *site)) return false;
    }
    hooked.base = sdkBase;
    hooked.correction = correction;
    hook(sdkBase, directionTo, directionHook, hooked.directionBytes);
    hook(sdkBase, reportedHeading, headingHook, hooked.headingBytes);
    return true;
}

void unhookSdkMagnetic(std::uint32_t sdkBase) {
    if (hooked.base != sdkBase || !sdkBase) return;
    writeCode(sdkBase + directionTo.rva, hooked.directionBytes);
    writeCode(sdkBase + reportedHeading.rva, hooked.headingBytes);
    hooked = {};
}

}  // namespace ew
