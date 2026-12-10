#include "Plugin.h"

#include "Command.h"
#include "CommandLine.h"
#include "DistanceCurve.h"
#include "ExeMagnetic.h"
#include "Screen.h"
#include "SdkMagnetic.h"

#include "Win32.h"

#include <algorithm>
#include <cstdint>
#include <format>
#include <string>

namespace ew {

namespace {
constexpr auto name = "EuroWrapper";

std::uint32_t moduleBase(const wchar_t* module) { return static_cast<std::uint32_t>(reinterpret_cast<std::uintptr_t>(GetModuleHandleW(module))); }
std::uint32_t thisExe() { return moduleBase(nullptr); }
std::uint32_t sdk() { return moduleBase(L"EuroScopePlugInDll.dll"); }
}

Plugin::Plugin()
    : CPlugIn(EuroScopePlugIn::COMPATIBILITY_CODE, name, EW_VERSION,"EuroWrapper", "EuroWrapper"),
      channel_{[this](std::string_view text) { return onChannelMessage(text); }},
      magneticModel_{installMagneticModel(thisExe(), magneticCorrectionNow)},
      // Only with the exe's own model, so that EuroScope's headings and the plug-ins' agree.
      sdkMagnetic_{magneticModel_ && hookSdkMagnetic(sdk(), magneticCorrectionNow)},
      distanceHooked_{stereographic() && hookDistanceTool(thisExe())} {}

// The exe and TopSky would call into this DLL after it unloads.
Plugin::~Plugin() {
    unhookTopSky();
    if (distanceHooked_) unhookDistanceTool(thisExe());
    if (sdkMagnetic_) unhookSdkMagnetic(sdk());
    if (magneticModel_) removeMagneticModel(thisExe());
}

EuroScopePlugIn::CRadarScreen* Plugin::OnRadarScreenCreated(const char*, bool, bool geoReferenced, bool, bool) {
    // EuroScope takes the pointer; the screen deletes itself when its ASR closes.
    return geoReferenced ? new Screen{*this} : nullptr;
}

void Plugin::attach(Screen& screen) { screens_.push_back(&screen); }

void Plugin::detach(Screen& screen) {
    std::erase(screens_, &screen);
    // TopSky's screen for the same ASR closes with it.
    forgetTopSkyProjections();
}

protocol::Reply Plugin::onChannelMessage(std::string_view text) {
    using protocol::Reply;
    const auto parsed = parseCommand(text);
    if (!parsed) return Reply::NotHandled;
    if (!*parsed) return Reply::Invalid;
    // An EW window has one radar screen; the latest is the one its ASR opened.
    return screens_.empty() ? Reply::NotReady : screens_.back()->execute(**parsed);
}

void Plugin::collapseStartupChat() {
    if (!startupChatCollapsed_) startupChatCollapsed_ = pressEscape();
}

protocol::Reply Plugin::setStatusLine(StatusLine mode) {
    const auto reply = ew::setStatusLine(mode);
    pendingStatusLine_ = reply == protocol::Reply::NotReady ? std::optional{mode} : std::nullopt;
    if (reply == protocol::Reply::Unsupported && mode != StatusLine::Shown) {
        report(*this, "This EuroScope.exe can't hide its status line: apply EWPatcher's \"Hideable status line\" patch.");
    }
    return reply;
}

void Plugin::applyPendingStatusLine() {
    if (pendingStatusLine_) setStatusLine(*pendingStatusLine_);
}

bool Plugin::stereographic() const { return projection_.kind() == ExeProjection::Kind::Stereographic; }

protocol::Reply Plugin::setCurve(const SetCurve& set) {
    if (!stereographic()) return protocol::Reply::Unsupported;
    for (const CurveTool tool : curveTools) {
        if (set.tool && *set.tool != tool) continue;
        curves_[static_cast<std::size_t>(tool)] = set.on;
        if (tool != CurveTool::Distance) {
            enableTopSkyCurve(tool, set.on);
        } else if (set.on && !distanceHooked_) {
            distanceHooked_ = hookDistanceTool(thisExe());
        } else if (!set.on && distanceHooked_) {
            unhookDistanceTool(thisExe());
            distanceHooked_ = false;
        }
    }
    // TopSky draws its maps into the background bitmap, which a refresh only blits: redraw it, in
    // every screen, or the maps keep the old lines until the view changes.
    for (Screen* screen : screens_) screen->RefreshMapContent();
    return protocol::Reply::Ok;
}

std::string Plugin::curvesStatus() const {
    if (!stereographic()) return "curves: only under EWPatcher's Stereographic patch";
    std::string text = "curves:";
    for (const CurveTool tool : curveTools) {
        const bool on = curves_[static_cast<std::size_t>(tool)];
        text += std::format(" {} {}", describe(tool), on ? "on" : "off");
        if (on && tool == CurveTool::Distance && !distanceHooked_) text += " (unsupported EuroScope.exe)";
    }
    return text + std::format(" | TopSky {}", describe(topSky_));
}

void Plugin::hookTopSkyWhenLoaded() {
    if (!stereographic() || topSky_ != TopSkyHook::NotLoaded) return;
    topSky_ = hookTopSky();
    if (topSky_ == TopSkyHook::Unsupported) {
        report(*this, "This TopSky.dll isn't the build EuroWrapper knows: its maps, QDM and separation lines stay straight.");
    }
}

void Plugin::report(EuroScopePlugIn::CPlugIn& plugin, std::string_view message) {
    const std::string text{message};
    plugin.DisplayUserMessage(name, name, text.c_str(), true, false, false, false, false);
}

}  // namespace ew
