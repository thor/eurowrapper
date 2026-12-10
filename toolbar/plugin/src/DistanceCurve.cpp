#include "DistanceCurve.h"

#include "CodePatch.h"
#include "Curve.h"
#include "ProcessMemory.h"
#include "Win32.h"

#include <algorithm>
#include <array>
#include <bit>
#include <cmath>
#include <span>
#include <vector>

namespace {

// 0x434606: push [esi+44h]; mov ecx, [ebp-68h]; push [esi+40h]; call CDC::LineTo (thunk 0x53C2F8).
// ESI is the line, [ebp-60h] the radar screen, whose CChxTrans is at +0x1C0. The call is relative
// and both ends are in .text, so nothing here is relocated.
constexpr std::uint32_t siteRva = 0x34606;
constexpr std::array<std::uint8_t, 14> siteOriginal{0xFF, 0x76, 0x44, 0x8B, 0x4D, 0x98, 0xFF, 0x76, 0x40, 0xE8, 0xE4, 0x7C, 0x10, 0x00};
constexpr std::uint32_t callRva = 0x3460F;
constexpr ew::CodeSite site{.rva = siteRva, .original = siteOriginal, .relocations = {}};

constexpr std::uint32_t getAsChxCoordRva = 0x40700;
constexpr std::uint32_t screenTrans = 0x1C0;
// The line (0x462690): A at +0x08, B at +0x20; when +0xB4 is set it is drawn from +0x88 instead.
constexpr std::uint32_t lineA = 0x08;
constexpr std::uint32_t lineB = 0x20;
constexpr std::uint32_t lineDrawnFromOther = 0xB4;
constexpr std::uint32_t lineOtherStart = 0x88;

struct ExeCoord {  // CEuroScopeCoord
    double longitude;
    double latitude;
    bool valid;
};
struct ChxCoord {  // CChxCoord: the map plane, then pixels in place
    double x;
    double y;
};

// __thiscall members called as __fastcall: `this` in ECX, EDX unused, the callee pops the rest.
using GetAsChxCoord = ChxCoord*(__fastcall*)(const ExeCoord*, void*, ChxCoord*);
using ConvertCoord = void(__fastcall*)(const void* trans, void*, ChxCoord*);

struct Hooked {
    std::uint32_t base = 0;
    GetAsChxCoord toPlane = nullptr;
    ConvertCoord toPixel = nullptr;
    std::vector<ew::PixelPoint> curve;
    std::vector<POINT> path;
};
Hooked hooked;

std::uint32_t addressOf(const void* p) { return static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(p)); }

}  // namespace

// CDC::LineTo's arguments, and the registers the stub reads from the distance tool's frame.
extern "C" BOOL __cdecl ewDrawDistanceLine(const std::uint8_t* dc, const std::uint8_t* line, const std::uint8_t* screen, int x, int y) {
    const HDC hdc = *reinterpret_cast<const HDC*>(dc + 4);  // CDC::m_hDC
    const auto* start = reinterpret_cast<const ExeCoord*>(line + (line[lineDrawnFromOther] ? lineOtherStart : lineA));
    const auto* end = reinterpret_cast<const ExeCoord*>(line + lineB);
    POINT from{};
    if (!start->valid || !end->valid || !GetCurrentPositionEx(hdc, &from)) return LineTo(hdc, x, y);

    const ew::LatLon a{ew::Degrees{start->latitude}, ew::Degrees{start->longitude}};
    const ew::LatLon b{ew::Degrees{end->latitude}, ew::Degrees{end->longitude}};
    const auto project = [screen](ew::LatLon point) {
        const ExeCoord coord{point.longitude.value, point.latitude.value, true};
        ChxCoord pixel{};
        hooked.toPlane(&coord, nullptr, &pixel);
        hooked.toPixel(screen + screenTrans, nullptr, &pixel);
        // As the tool converts its ends: truncated.
        return ew::PixelPoint{ew::Pixels{std::trunc(pixel.x)}, ew::Pixels{std::trunc(pixel.y)}};
    };
    hooked.curve.clear();
    const ew::PixelPoint drawnFrom{ew::Pixels{static_cast<double>(from.x)}, ew::Pixels{static_cast<double>(from.y)}};
    const ew::PixelPoint drawnTo{ew::Pixels{static_cast<double>(x)}, ew::Pixels{static_cast<double>(y)}};
    if (!ew::appendCurve(drawnFrom, drawnTo, [&](double f) { return ew::greatCircleAt(a, b, f); }, project, hooked.curve) ||
        hooked.curve.size() < 2) {
        return LineTo(hdc, x, y);
    }
    hooked.path.clear();
    for (const ew::PixelPoint& point : hooked.curve) hooked.path.push_back({static_cast<LONG>(point.x.value), static_cast<LONG>(point.y.value)});
    hooked.path.back() = {x, y};
    return PolylineTo(hdc, hooked.path.data(), static_cast<DWORD>(hooked.path.size()));
}

namespace {

// Called in place of CDC::LineTo(x, y) (__thiscall, ECX = the CDC), inside the distance tool's frame.
__declspec(naked) void distanceLineTo() {
    __asm {
        push dword ptr [esp+8]    ; y
        push dword ptr [esp+8]    ; x
        push dword ptr [ebp-60h]  ; the radar screen
        push esi                  ; the line
        push ecx                  ; the CDC
        call ewDrawDistanceLine
        add  esp, 20
        ret  8
    }
}

std::array<std::uint8_t, 5> callInstruction(std::uint32_t from, std::uint32_t to) {
    auto bytes = ew::jumpInstruction(from, to);
    bytes[0] = 0xE8;
    return bytes;
}

}  // namespace

namespace ew {

bool hookDistanceTool(std::uint32_t imageBase) {
    if (hooked.base) return hooked.base == imageBase;
    const std::span live{reinterpret_cast<const std::uint8_t*>(imageBase + site.rva), site.original.size()};
    if (!matchesOriginal(live, site, 0)) return false;
    const HMODULE cache = GetModuleHandleW(L"CacheXDll.dll");
    const auto convert = cache ? GetProcAddress(cache, "?ConvertCoord@CChxTrans@@QBEXAAVCChxCoord@@@Z") : nullptr;
    if (!convert) return false;

    hooked.base = imageBase;
    hooked.toPlane = reinterpret_cast<GetAsChxCoord>(imageBase + getAsChxCoordRva);
    hooked.toPixel = reinterpret_cast<ConvertCoord>(convert);
    if (writeProtected(imageBase + callRva, callInstruction(imageBase + callRva, addressOf(reinterpret_cast<const void*>(&distanceLineTo))))) {
        return true;
    }
    hooked = {};
    return false;
}

void unhookDistanceTool(std::uint32_t imageBase) {
    if (!hooked.base || hooked.base != imageBase) return;
    (void)writeProtected(imageBase + callRva, std::span{siteOriginal}.subspan(callRva - siteRva));
    hooked = {};
}

}  // namespace ew
