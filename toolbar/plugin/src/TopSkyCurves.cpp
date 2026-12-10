#include "TopSkyCurves.h"

#include "EuroScopeSdk.h"
#include "ProcessMemory.h"

#include <intrin.h>

#include <algorithm>
#include <array>
#include <bit>
#include <cstring>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace ew {

namespace {

// TopSky.dll as the ENOR package ships it (7 355 392 bytes), preferred base 0x10000000. Each site is
// the return address of a `call dword ptr [import]` (FF 15 <slot>) in one tool's drawing code; the
// hook checks every one against the loaded DLL before it changes anything.
constexpr std::uint32_t topSkyPreferredBase = 0x10000000;

enum class Import { Convert, LineTo, Polyline, Polygon, FillPolygon, DrawPolygon };

struct ImportName {
    Import import;
    const char* module;
    const char* name;
};

constexpr std::array<ImportName, 6> importNames{{
    {Import::Convert, "EuroScopePlugInDll.dll", "?ConvertCoordFromPositionToPixel@CRadarScreen@EuroScopePlugIn@@QAE?AUtagPOINT@@VCPosition@2@@Z"},
    {Import::LineTo, "GDI32.dll", "LineTo"},
    {Import::Polyline, "GDI32.dll", "Polyline"},
    {Import::Polygon, "GDI32.dll", "Polygon"},
    {Import::FillPolygon, "gdiplus.dll", "GdipFillPolygonI"},
    {Import::DrawPolygon, "gdiplus.dll", "GdipDrawPolygonI"},
}};

struct Site {
    std::uint32_t returnAddress;
    Import import;
    CurveTool tool;
};

constexpr auto maps = CurveTool::Maps;
constexpr auto qdm = CurveTool::Qdm;
constexpr auto separation = CurveTool::Separation;

constexpr std::array<Site, 31> sites{{
    // The map items' draw function: SID/STAR, LINE, COORDLINE, COORDPOLY's outline, REGIONS,
    // SECTORLINE, SECTOR and GEO. COORDPOLY's fill and the GDI+ outline go through a wrapper.
    {0x10156E21, Import::Polyline, maps},
    {0x10158761, Import::LineTo, maps},
    {0x101594C7, Import::Polyline, maps},
    {0x10159769, Import::Polyline, maps},
    {0x101599C0, Import::Polygon, maps},
    {0x10159A28, Import::Polygon, maps},
    {0x10159DCB, Import::Polyline, maps},
    {0x10159F9B, Import::Polyline, maps},
    {0x1015A2B6, Import::Polyline, maps},
    {0x1015A339, Import::Polyline, maps},
    {0x100866AC, Import::FillPolygon, maps},
    {0x100865F9, Import::DrawPolygon, maps},
    // QDM lines, placed (0x1016BC40) and dragged (0x101774E7), already split at each degree of
    // longitude unless shorter than two.
    {0x1016C26E, Import::LineTo, qdm},
    {0x1016C2B1, Import::LineTo, qdm},
    {0x1016C4CB, Import::LineTo, qdm},
    {0x10177DC4, Import::LineTo, qdm},
    {0x10177DEF, Import::LineTo, qdm},
    {0x10178DB4, Import::LineTo, qdm},
    {0x10178DDF, Import::LineTo, qdm},
    // The SEP and FPLSEP tools (0x10172F00 to 0x10175800).
    {0x10173210, Import::LineTo, separation},
    {0x10173254, Import::LineTo, separation},
    {0x10173383, Import::LineTo, separation},
    {0x101733D3, Import::LineTo, separation},
    {0x10174228, Import::LineTo, separation},
    {0x10174664, Import::LineTo, separation},
    {0x1017468F, Import::LineTo, separation},
    {0x10174905, Import::LineTo, separation},
    {0x10174D3E, Import::LineTo, separation},
    {0x10174D69, Import::LineTo, separation},
    {0x10175343, Import::LineTo, separation},
    {0x10175402, Import::LineTo, separation},
}};

using LineToFunction = BOOL(WINAPI*)(HDC, int, int);
using PolyFunction = BOOL(WINAPI*)(HDC, const POINT*, int);
// GDI+'s flat API: GpGraphics*, GpBrush* or GpPen*, GpPoint (laid out as POINT), count[, fill mode].
using FillPolygonFunction = int(WINAPI*)(void*, void*, const POINT*, int, int);
using DrawPolygonFunction = int(WINAPI*)(void*, void*, const POINT*, int);

// Stands in for the SDK's member, so it has its ABI: __thiscall, the POINT returned through a hidden
// pointer. `this` is TopSky's CRadarScreen.
class ConvertHook {
public:
    POINT convert(EuroScopePlugIn::CPosition position);
};

struct Converted {
    POINT pixel;
    LatLon position;
    const EuroScopePlugIn::CRadarScreen* screen;  // the screen it was projected on
};

// One TopSky per process, drawing on EuroScope's UI thread.
struct State {
    std::uint32_t base = 0;
    std::array<std::uint32_t*, importNames.size()> slots{};
    std::array<std::uint32_t, importNames.size()> originals{};
    std::array<std::uint32_t, importNames.size()> replacements{};
    std::array<bool, std::size(curveTools)> enabled{true, true, true, true};
    // The one that projected last, the one drawing; forgotten after every refresh, so it never outlives
    // its ASR.
    EuroScopePlugIn::CRadarScreen* screen = nullptr;
    std::array<Converted, 4096> ring{};
    std::uint32_t written = 0;
    std::vector<PixelPoint> curve;
    std::vector<POINT> path;
};
State state;

std::uint32_t original(Import import) { return state.originals[static_cast<std::size_t>(import)]; }

bool isEnabled(CurveTool tool) { return state.enabled[static_cast<std::size_t>(tool)]; }

std::optional<CurveTool> toolAt(const void* returnAddress, Import import) {
    const auto at = static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(returnAddress)) - state.base + topSkyPreferredBase;
    for (const Site& site : sites) {
        if (site.returnAddress == at && site.import == import) return isEnabled(site.tool) ? std::optional{site.tool} : std::nullopt;
    }
    return std::nullopt;
}

LatLon toLatLon(const EuroScopePlugIn::CPosition& position) { return {Degrees{position.m_Latitude}, Degrees{position.m_Longitude}}; }

void remember(EuroScopePlugIn::CRadarScreen* screen, const EuroScopePlugIn::CPosition& position, POINT pixel) {
    state.screen = screen;
    state.ring[state.written % state.ring.size()] = {pixel, toLatLon(position), screen};
    ++state.written;
}

std::uint32_t remembered() { return std::min<std::uint32_t>(state.written, static_cast<std::uint32_t>(state.ring.size())); }

const Converted& recent(std::uint32_t back) { return state.ring[(state.written - 1 - back) % state.ring.size()]; }

bool samePixel(POINT a, POINT b) { return a.x == b.x && a.y == b.y; }

// The latest position projected to this pixel on the drawing screen in this refresh.
std::optional<LatLon> positionOf(POINT pixel) {
    for (std::uint32_t back = 0; back < remembered(); ++back) {
        const Converted& entry = recent(back);
        if (entry.screen == state.screen && samePixel(entry.pixel, pixel)) return entry.position;
    }
    return std::nullopt;
}

// A map item projects its points in order, then draws them: the last `count` projections.
bool justProjected(const POINT* points, int count) {
    if (count < 2 || static_cast<std::uint32_t>(count) > remembered()) return false;
    for (int i = 0; i < count; ++i) {
        const Converted& entry = recent(static_cast<std::uint32_t>(count - 1 - i));
        if (entry.screen != state.screen || !samePixel(entry.pixel, points[i])) return false;
    }
    return true;
}

PixelPoint toPixel(POINT point) { return {Pixels{static_cast<double>(point.x)}, Pixels{static_cast<double>(point.y)}}; }

// Only for points appendCurve found drawable, which fit a LONG.
POINT toPoint(PixelPoint point) { return {static_cast<LONG>(point.x.value), static_cast<LONG>(point.y.value)}; }

PixelPoint project(LatLon point) {
    EuroScopePlugIn::CPosition position;
    position.m_Latitude = point.latitude.value;
    position.m_Longitude = point.longitude.value;
    // The SDK through this plug-in's own import: not remembered.
    return toPixel(state.screen->ConvertCoordFromPositionToPixel(position));
}

constexpr auto projectOnScreen = [](LatLon point) { return project(point); };

// The points after `from` up to `to` along the tool's curve, into state.curve; false when the line
// stays straight.
bool curveBetween(CurveTool tool, LatLon a, POINT from, LatLon b, POINT to) {
    state.curve.clear();
    bool drawable = false;
    if (tool == CurveTool::Maps) {
        if (!sameLatitude(a, b)) return false;
        drawable = appendCurve(toPixel(from), toPixel(to), [&](double f) { return parallelAt(a, b, f); }, projectOnScreen, state.curve);
    } else {
        drawable = appendCurve(toPixel(from), toPixel(to), [&](double f) { return greatCircleAt(a, b, f); }, projectOnScreen, state.curve);
    }
    return drawable && state.curve.size() > 1;
}

// A map item's points with its lines along parallels bent, into state.path; false when none is.
bool curvedPath(const POINT* points, int count, bool closed) {
    if (!state.screen || !justProjected(points, count)) return false;
    state.path.assign(points, points + 1);
    bool bent = false;
    const int edges = closed ? count : count - 1;
    for (int i = 0; i < edges; ++i) {
        const int j = (i + 1) % count;
        const LatLon a = recent(static_cast<std::uint32_t>(count - 1 - i)).position;
        const LatLon b = recent(static_cast<std::uint32_t>(count - 1 - j)).position;
        if (curveBetween(CurveTool::Maps, a, points[i], b, points[j])) {
            bent = true;
            for (const PixelPoint& point : state.curve) state.path.push_back(toPoint(point));
        } else {
            state.path.push_back(points[j]);
        }
    }
    // A polygon joins its last point to its first itself.
    if (closed) state.path.pop_back();
    return bent;
}

POINT ConvertHook::convert(EuroScopePlugIn::CPosition position) {
    auto* const screen = reinterpret_cast<EuroScopePlugIn::CRadarScreen*>(this);
    const POINT pixel = screen->ConvertCoordFromPositionToPixel(position);
    remember(screen, position, pixel);
    return pixel;
}

BOOL WINAPI lineToHook(HDC dc, int x, int y) {
    const auto lineTo = reinterpret_cast<LineToFunction>(original(Import::LineTo));
    const auto tool = toolAt(_ReturnAddress(), Import::LineTo);
    POINT from{};
    if (!tool || !state.screen || !GetCurrentPositionEx(dc, &from)) return lineTo(dc, x, y);
    const POINT to{x, y};
    const auto a = positionOf(from);
    const auto b = positionOf(to);
    if (!a || !b || !curveBetween(*tool, *a, from, *b, to)) return lineTo(dc, x, y);
    state.path.clear();
    for (const PixelPoint& point : state.curve) state.path.push_back(toPoint(point));
    state.path.back() = to;
    return PolylineTo(dc, state.path.data(), static_cast<DWORD>(state.path.size()));
}

BOOL WINAPI polylineHook(HDC dc, const POINT* points, int count) {
    const auto polyline = reinterpret_cast<PolyFunction>(original(Import::Polyline));
    if (toolAt(_ReturnAddress(), Import::Polyline) && curvedPath(points, count, false)) {
        return polyline(dc, state.path.data(), static_cast<int>(state.path.size()));
    }
    return polyline(dc, points, count);
}

BOOL WINAPI polygonHook(HDC dc, const POINT* points, int count) {
    const auto polygon = reinterpret_cast<PolyFunction>(original(Import::Polygon));
    if (toolAt(_ReturnAddress(), Import::Polygon) && curvedPath(points, count, true)) {
        return polygon(dc, state.path.data(), static_cast<int>(state.path.size()));
    }
    return polygon(dc, points, count);
}

int WINAPI fillPolygonHook(void* graphics, void* brush, const POINT* points, int count, int fillMode) {
    const auto fill = reinterpret_cast<FillPolygonFunction>(original(Import::FillPolygon));
    if (toolAt(_ReturnAddress(), Import::FillPolygon) && curvedPath(points, count, true)) {
        return fill(graphics, brush, state.path.data(), static_cast<int>(state.path.size()), fillMode);
    }
    return fill(graphics, brush, points, count, fillMode);
}

int WINAPI drawPolygonHook(void* graphics, void* pen, const POINT* points, int count) {
    const auto draw = reinterpret_cast<DrawPolygonFunction>(original(Import::DrawPolygon));
    if (toolAt(_ReturnAddress(), Import::DrawPolygon) && curvedPath(points, count, true)) {
        return draw(graphics, pen, state.path.data(), static_cast<int>(state.path.size()));
    }
    return draw(graphics, pen, points, count);
}

std::uint32_t addressOf(const void* function) { return static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(function)); }

std::uint32_t convertHookAddress() {
    constexpr auto member = &ConvertHook::convert;
    static_assert(sizeof member == sizeof(std::uint32_t), "a plain code address");
    return std::bit_cast<std::uint32_t>(member);
}

std::uint32_t replacementFor(Import import) {
    switch (import) {
        case Import::Convert: return convertHookAddress();
        case Import::LineTo: return addressOf(reinterpret_cast<const void*>(&lineToHook));
        case Import::Polyline: return addressOf(reinterpret_cast<const void*>(&polylineHook));
        case Import::Polygon: return addressOf(reinterpret_cast<const void*>(&polygonHook));
        case Import::FillPolygon: return addressOf(reinterpret_cast<const void*>(&fillPolygonHook));
        case Import::DrawPolygon: return addressOf(reinterpret_cast<const void*>(&drawPolygonHook));
    }
    return 0;
}

// TopSky.dll as loaded: every RVA read from it is checked against the image first, so another build
// is refused rather than read out of bounds.
class Image {
public:
    explicit Image(std::uint32_t base) : base_{base} {
        const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
        if (dos->e_magic != IMAGE_DOS_SIGNATURE) return;
        // The NT headers sit in the first page, which is always mapped.
        if (dos->e_lfanew <= 0 || dos->e_lfanew + sizeof(IMAGE_NT_HEADERS32) > 0x1000) return;
        const auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS32*>(base + dos->e_lfanew);
        if (nt->Signature != IMAGE_NT_SIGNATURE || nt->OptionalHeader.Magic != IMAGE_NT_OPTIONAL_HDR32_MAGIC) return;
        nt_ = nt;
    }

    [[nodiscard]] bool valid() const { return nt_ != nullptr; }
    [[nodiscard]] bool holds(std::uint32_t rva, std::uint32_t size) const {
        return nt_ && rva != 0 && size <= nt_->OptionalHeader.SizeOfImage && rva <= nt_->OptionalHeader.SizeOfImage - size;
    }
    template <typename T>
    [[nodiscard]] const T* at(std::uint32_t rva) const { return holds(rva, sizeof(T)) ? reinterpret_cast<const T*>(base_ + rva) : nullptr; }
    [[nodiscard]] const IMAGE_DATA_DIRECTORY& imports() const { return nt_->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT]; }

    // A NUL-terminated name at `rva`, if it ends inside the image.
    [[nodiscard]] std::optional<std::string_view> name(std::uint32_t rva) const {
        if (!holds(rva, 1)) return std::nullopt;
        const auto* text = reinterpret_cast<const char*>(base_ + rva);
        const std::size_t room = nt_->OptionalHeader.SizeOfImage - rva;
        const std::size_t length = strnlen(text, room);
        return length < room ? std::optional{std::string_view{text, length}} : std::nullopt;
    }

private:
    std::uint32_t base_;
    const IMAGE_NT_HEADERS32* nt_ = nullptr;
};

// The import slot TopSky calls `name` of `module` through. Needs the import name table, which the
// slots no longer hold once bound.
std::uint32_t* importSlot(const Image& image, std::uint32_t base, std::string_view module, std::string_view name) {
    if (!image.holds(image.imports().VirtualAddress, image.imports().Size)) return nullptr;
    for (std::uint32_t at = image.imports().VirtualAddress;; at += sizeof(IMAGE_IMPORT_DESCRIPTOR)) {
        const auto* descriptor = image.at<IMAGE_IMPORT_DESCRIPTOR>(at);
        if (!descriptor || !descriptor->Name) return nullptr;
        const auto dll = image.name(descriptor->Name);
        if (!dll || _stricmp(std::string{*dll}.c_str(), std::string{module}.c_str()) != 0) continue;
        if (!descriptor->OriginalFirstThunk) return nullptr;
        for (std::uint32_t i = 0;; ++i) {
            const auto* entry = image.at<IMAGE_THUNK_DATA32>(descriptor->OriginalFirstThunk + i * sizeof(IMAGE_THUNK_DATA32));
            if (!entry || !image.holds(descriptor->FirstThunk + i * 4, 4)) return nullptr;
            if (!entry->u1.AddressOfData) break;
            if (IMAGE_SNAP_BY_ORDINAL32(entry->u1.Ordinal)) continue;
            // IMAGE_IMPORT_BY_NAME: a 2-byte hint, then the name.
            if (image.name(entry->u1.AddressOfData + 2) == name) return reinterpret_cast<std::uint32_t*>(base + descriptor->FirstThunk + i * 4);
        }
    }
}
std::uint32_t exported(std::string_view module, std::string_view name) {
    const HMODULE handle = GetModuleHandleA(std::string{module}.c_str());
    return handle ? addressOf(reinterpret_cast<const void*>(GetProcAddress(handle, std::string{name}.c_str()))) : 0;
}

bool siteMatches(const Image& image, std::uint32_t base, const Site& site, const std::array<std::uint32_t*, importNames.size()>& slots) {
    const std::uint32_t call = site.returnAddress - topSkyPreferredBase - 6;
    if (site.returnAddress < topSkyPreferredBase + 6 || !image.holds(call, 6)) return false;
    const auto* code = reinterpret_cast<const std::uint8_t*>(base + call);
    std::uint32_t operand{};
    std::memcpy(&operand, code + 2, sizeof operand);
    return code[0] == 0xFF && code[1] == 0x15 && operand == addressOf(slots[static_cast<std::size_t>(site.import)]);
}

bool writeSlot(std::uint32_t* slot, std::uint32_t value) {
    return writeProtected(addressOf(slot), std::bit_cast<std::array<std::uint8_t, 4>>(value));
}

}  // namespace

TopSkyHook hookTopSky() {
    if (state.base) return TopSkyHook::Hooked;
    const HMODULE module = GetModuleHandleW(L"TopSky.dll");
    if (!module) return TopSkyHook::NotLoaded;
    const std::uint32_t base = addressOf(module);
    const Image image{base};
    if (!image.valid()) return TopSkyHook::Unsupported;

    std::array<std::uint32_t*, importNames.size()> slots{};
    for (const ImportName& entry : importNames) {
        std::uint32_t* const slot = importSlot(image, base, entry.module, entry.name);
        // Bound to the export itself, so no other tool has hooked it.
        if (!slot || *slot != exported(entry.module, entry.name)) return TopSkyHook::Unsupported;
        slots[static_cast<std::size_t>(entry.import)] = slot;
    }
    for (const Site& site : sites) {
        if (!siteMatches(image, base, site, slots)) return TopSkyHook::Unsupported;
    }

    state.base = base;
    state.slots = slots;
    for (const ImportName& entry : importNames) {
        const auto i = static_cast<std::size_t>(entry.import);
        state.originals[i] = *slots[i];
        state.replacements[i] = replacementFor(entry.import);
    }
    // The originals first: a hook can run as soon as its slot is written.
    for (std::size_t i = 0; i < slots.size(); ++i) {
        if (writeSlot(slots[i], state.replacements[i])) continue;
        while (i-- > 0) writeSlot(slots[i], state.originals[i]);
        const auto enabled = state.enabled;
        state = {};
        state.enabled = enabled;
        return TopSkyHook::Unsupported;
    }
    return TopSkyHook::Hooked;
}

void forgetTopSkyProjections() {
    state.written = 0;
    state.screen = nullptr;
}

void unhookTopSky() {
    if (!state.base) return;
    if (addressOf(GetModuleHandleW(L"TopSky.dll")) == state.base) {
        for (std::size_t i = 0; i < state.slots.size(); ++i) {
            if (*state.slots[i] == state.replacements[i]) writeSlot(state.slots[i], state.originals[i]);
        }
    }
    const auto enabled = state.enabled;
    state = {};
    state.enabled = enabled;
}

void enableTopSkyCurve(CurveTool tool, bool on) { state.enabled[static_cast<std::size_t>(tool)] = on; }

std::string_view describe(TopSkyHook hook) {
    switch (hook) {
        case TopSkyHook::Hooked: return "hooked";
        case TopSkyHook::NotLoaded: return "not loaded";
        case TopSkyHook::Unsupported: return "unsupported build";
    }
    return "?";
}

}  // namespace ew
