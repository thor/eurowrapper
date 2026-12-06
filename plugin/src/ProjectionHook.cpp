#include "ProjectionHook.h"

#include "Win32.h"

#include <bit>
#include <cstddef>
#include <cstring>
#include <span>

namespace ew {

namespace {

// EuroScope 3.2.3.2; docs/EuroScope.md has the whole picture. Reverse-engineering notes (RVAs; the
// image prefers base 0x400000):
//   CEuroScopeCoord { double lon @0; double lat @8; bool valid @0x10 }, CChxCoord { double x, y } in NM.
//   0x40700 CEuroScopeCoord::GetAsChxCoord: x = (lon - refLon) * kx, y = (lat - refLat) * ky.
//   0x40940 CEuroScopeCoord::LoadFromScreenCoord: the inverse.
//   0x40E70 CEuroScopeCoord::UseAsReference (.dcenter, sector and ASR loading): sets refLon @0x1BF8B0,
//           refLat @0x1BF8B8 and kx = 60 cos(refLat) @0x1BA090; ky = 60 @0x1BA098. Only these three
//           functions touch the four globals; every projection in EuroScope calls the first two.
//   .dcenter then rebuilds the map elements, which are cached already projected.
//   Distances, bearings and Move (speed vectors) are spherical already and need no change.
constexpr std::array<std::uint8_t, 72> toPlaneOriginal{
    0x55, 0x8B, 0xEC, 0x80, 0x79, 0x10, 0x00, 0x0F, 0x57, 0xC0, 0x8B, 0x45, 0x08, 0x0F, 0x11, 0x00, 0x74, 0x32,
    0xF2, 0x0F, 0x10, 0x01, 0xF2, 0x0F, 0x5C, 0x05, 0xB0, 0xF8, 0x5B, 0x00, 0xF2, 0x0F, 0x59, 0x05, 0x90, 0xA0,
    0x5B, 0x00, 0xF2, 0x0F, 0x11, 0x00, 0xF2, 0x0F, 0x10, 0x41, 0x08, 0xF2, 0x0F, 0x5C, 0x05, 0xB8, 0xF8, 0x5B,
    0x00, 0xF2, 0x0F, 0x59, 0x05, 0x98, 0xA0, 0x5B, 0x00, 0xF2, 0x0F, 0x11, 0x40, 0x08, 0x5D, 0xC2, 0x04, 0x00};
constexpr std::array<std::size_t, 4> toPlaneRelocations{26, 34, 51, 59};

constexpr std::array<std::uint8_t, 65> fromPlaneOriginal{
    0x55, 0x8B, 0xEC, 0x8B, 0x45, 0x08, 0x0F, 0x10, 0x08, 0x0F, 0x28, 0xC1, 0x66, 0x0F, 0x15, 0xC9, 0xF2,
    0x0F, 0x5E, 0x05, 0x90, 0xA0, 0x5B, 0x00, 0xF2, 0x0F, 0x58, 0x05, 0xB0, 0xF8, 0x5B, 0x00, 0xF2, 0x0F,
    0x11, 0x01, 0xF2, 0x0F, 0x5E, 0x0D, 0x98, 0xA0, 0x5B, 0x00, 0xF2, 0x0F, 0x58, 0x0D, 0xB8, 0xF8, 0x5B,
    0x00, 0xC6, 0x41, 0x10, 0x01, 0xF2, 0x0F, 0x11, 0x49, 0x08, 0x5D, 0xC2, 0x04, 0x00};
constexpr std::array<std::size_t, 4> fromPlaneRelocations{20, 28, 40, 48};

constexpr std::array<CodeSite, 2> sites{{
    {.rva = 0x40700, .original = toPlaneOriginal, .relocations = toPlaneRelocations},
    {.rva = 0x40940, .original = fromPlaneOriginal, .relocations = fromPlaneRelocations},
}};
constexpr std::uint32_t referenceLongitudeRva = 0x1BF8B0;
constexpr std::uint32_t referenceLatitudeRva = 0x1BF8B8;

const double* referenceLongitude = nullptr;
const double* referenceLatitude = nullptr;

const Stereographic& projection() {
    // Per thread, in case EuroScope ever projects off its UI thread.
    thread_local std::optional<Stereographic> cached;
    const LatLon centre{Degrees{*referenceLatitude}, Degrees{*referenceLongitude}};
    if (!cached || cached->centre() != centre) cached.emplace(centre);
    return *cached;
}

struct PlaneCoord {
    double x;
    double y;
};

// Mirrors CEuroScopeCoord, so its member functions take EuroScope's `this` (ECX) and stack arguments
// and clean up the same way the originals do (__thiscall, ret 4).
struct EuroScopeCoord {
    double longitude;
    double latitude;
    bool valid;

    PlaneCoord* __thiscall toPlane(PlaneCoord* out) const {
        *out = {};
        if (!valid) return out;
        const PlaneNm plane = projection().forward({Degrees{latitude}, Degrees{longitude}});
        *out = {plane.x, plane.y};
        return out;
    }

    void __thiscall fromPlane(const PlaneCoord& in) {
        const LatLon point = projection().inverse({in.x, in.y});
        longitude = point.longitude.value;
        latitude = point.latitude.value;
        valid = true;
    }
};
static_assert(offsetof(EuroScopeCoord, latitude) == 8 && offsetof(EuroScopeCoord, valid) == 16);

template <typename Member>
std::uint32_t entryPoint(Member member) {
    static_assert(sizeof(Member) == sizeof(std::uint32_t), "a plain struct's member pointer is its code address");
    return std::bit_cast<std::uint32_t>(member);
}

std::uint32_t imageBase() { return static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(GetModuleHandleW(nullptr))); }

std::uint32_t imageSize(std::uint32_t base) {
    const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
    const auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS32*>(base + dos->e_lfanew);
    return nt->OptionalHeader.SizeOfImage;
}

std::span<const std::uint8_t> liveCode(std::uint32_t base, const CodeSite& site) {
    return {reinterpret_cast<const std::uint8_t*>(base + site.rva), site.original.size()};
}

bool writeCode(std::uint32_t address, std::span<const std::uint8_t> bytes) {
    auto* const target = reinterpret_cast<void*>(address);
    DWORD previous{};
    if (!VirtualProtect(target, bytes.size(), PAGE_EXECUTE_READWRITE, &previous)) return false;
    std::memcpy(target, bytes.data(), bytes.size());
    VirtualProtect(target, bytes.size(), previous, &previous);
    FlushInstructionCache(GetCurrentProcess(), target, bytes.size());
    return true;
}

std::expected<std::uint32_t, std::string> recogniseEuroScope() {
    const std::uint32_t base = imageBase();
    const std::uint32_t size = imageSize(base);
    for (const CodeSite& site : sites) {
        if (site.rva + site.original.size() > size || !matchesOriginal(liveCode(base, site), site, base - preferredImageBase)) {
            return std::unexpected{std::string{
                "projection: this EuroScope isn't 3.2.3.2 as EW knows it, or another plug-in changed its projection"}};
        }
    }
    referenceLongitude = reinterpret_cast<const double*>(base + referenceLongitudeRva);
    referenceLatitude = reinterpret_cast<const double*>(base + referenceLatitudeRva);
    return base;
}

}  // namespace

ProjectionHook::~ProjectionHook() {
    // EuroScope would jump into the unloaded DLL otherwise.
    (void)set(ProjectionMode::Flat);
}

std::expected<bool, std::string> ProjectionHook::set(ProjectionMode mode) {
    if (mode == mode_) return false;
    const std::uint32_t base = imageBase();

    if (mode == ProjectionMode::Flat) {
        for (std::size_t i = 0; i < sites.size(); ++i) writeCode(base + sites[i].rva, saved_[i]);
        mode_ = mode;
        return true;
    }

    return recogniseEuroScope().and_then([&](std::uint32_t) -> std::expected<bool, std::string> {
        const std::array<std::uint32_t, 2> shims{entryPoint(&EuroScopeCoord::toPlane), entryPoint(&EuroScopeCoord::fromPlane)};
        for (std::size_t i = 0; i < sites.size(); ++i) {
            const std::uint32_t address = base + sites[i].rva;
            std::memcpy(saved_[i].data(), reinterpret_cast<const void*>(address), jumpSize);
            if (!writeCode(address, jumpInstruction(address, shims[i]))) {
                for (std::size_t j = 0; j < i; ++j) writeCode(base + sites[j].rva, saved_[j]);
                return std::unexpected{std::string{"projection: couldn't write to EuroScope's code"}};
            }
        }
        mode_ = mode;
        return true;
    });
}

std::optional<LatLon> ProjectionHook::reference() const {
    if (!referenceLatitude || !referenceLongitude) return std::nullopt;
    return LatLon{Degrees{*referenceLatitude}, Degrees{*referenceLongitude}};
}

}  // namespace ew
