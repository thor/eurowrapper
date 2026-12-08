#include "ExeProjection.h"

#include "CodePatch.h"
#include "Win32.h"

#include <algorithm>
#include <array>
#include <cstddef>
#include <span>

namespace ew {

namespace {

// EuroScope 3.2.3.2; docs/euroscope/stereographic.md has the whole picture. RVAs (the image prefers base 0x400000):
//   0x40700 CEuroScopeCoord::GetAsChxCoord: x = (lon - refLon) * kx, y = (lat - refLat) * ky.
//   0x40940 CEuroScopeCoord::LoadFromScreenCoord: the inverse.
//   refLon @0x1BF8B0 and refLat @0x1BF8B8, set by UseAsReference (.dcenter, sector and ASR loading).
// The four absolute operands in each function move with the image (ASLR).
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

struct Entry {
    CodeSite original;
    std::uint32_t caveRva;  // where the Stereographic patch jumps (StereographicPatch.cs: .esrsz + 0x800 + entry)
};

constexpr std::array<Entry, 2> entries{{
    {.original = {.rva = 0x40700, .original = toPlaneOriginal, .relocations = toPlaneRelocations}, .caveRva = 0x38D800},
    {.original = {.rva = 0x40940, .original = fromPlaneOriginal, .relocations = fromPlaneRelocations}, .caveRva = 0x38D8B0},
}};

constexpr std::uint32_t referenceLongitudeRva = 0x1BF8B0;
constexpr std::uint32_t referenceLatitudeRva = 0x1BF8B8;

std::uint32_t imageSize(std::uint32_t base) {
    const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
    const auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS32*>(base + dos->e_lfanew);
    return nt->OptionalHeader.SizeOfImage;
}

template <std::size_t Size>
bool equals(std::uint32_t address, const std::array<std::uint8_t, Size>& expected) {
    return std::ranges::equal(std::span{reinterpret_cast<const std::uint8_t*>(address), Size}, expected);
}

bool all(std::uint32_t base, auto&& predicate) {
    return std::ranges::all_of(entries, [&](const Entry& entry) { return predicate(entry, base + entry.original.rva); });
}

}  // namespace

ExeProjection ExeProjection::ofThisProcess() {
    return of(static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(GetModuleHandleW(nullptr))));
}

ExeProjection ExeProjection::of(std::uint32_t imageBase) {
    const std::uint32_t size = imageSize(imageBase);
    const bool inImage = all(imageBase, [&](const Entry& entry, std::uint32_t) {
        return entry.original.rva + entry.original.original.size() <= size;
    });
    if (!inImage) return {Kind::Unrecognised, imageBase};

    const bool original = all(imageBase, [&](const Entry& entry, std::uint32_t address) {
        const std::span live{reinterpret_cast<const std::uint8_t*>(address), entry.original.original.size()};
        return matchesOriginal(live, entry.original, imageBase - preferredImageBase);
    });
    if (original) return {Kind::Flat, imageBase};

    const bool stereographic = all(imageBase, [&](const Entry& entry, std::uint32_t address) {
        return entry.caveRva < size && equals(address, jumpInstruction(address, imageBase + entry.caveRva));
    });
    return {stereographic ? Kind::Stereographic : Kind::Unrecognised, imageBase};
}

std::optional<LatLon> ExeProjection::reference() const {
    if (kind_ == Kind::Unrecognised) return std::nullopt;
    const auto* longitude = reinterpret_cast<const double*>(imageBase_ + referenceLongitudeRva);
    const auto* latitude = reinterpret_cast<const double*>(imageBase_ + referenceLatitudeRva);
    return LatLon{Degrees{*latitude}, Degrees{*longitude}};
}

std::string_view describe(ExeProjection::Kind kind) {
    switch (kind) {
        case ExeProjection::Kind::Flat: return "flat (EuroScope's own)";
        case ExeProjection::Kind::Stereographic: return "stereographic (EWPatcher)";
        case ExeProjection::Kind::Unrecognised: return "unrecognised EuroScope build, framed flat";
    }
    return "?";
}

}  // namespace ew
