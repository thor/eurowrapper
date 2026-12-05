#include "Screen.h"

#include "Command.h"
#include "Plugin.h"

#include <algorithm>
#include <format>

namespace ew {

namespace {

template <typename... Handlers>
struct Overloaded : Handlers... {
    using Handlers::operator()...;
};

PixelRect toPixelRect(const RECT& rect) {
    return {Pixels{static_cast<double>(rect.left)}, Pixels{static_cast<double>(rect.top)},
            Pixels{static_cast<double>(rect.right)}, Pixels{static_cast<double>(rect.bottom)}};
}

EuroScopePlugIn::CPosition toPosition(LatLon point) {
    EuroScopePlugIn::CPosition position;
    position.m_Latitude = point.latitude.value;
    position.m_Longitude = point.longitude.value;
    return position;
}

std::string describe(const PixelRect& rect) {
    return std::format("({},{})-({},{})", rect.left.value, rect.top.value, rect.right.value, rect.bottom.value);
}

}  // namespace

bool Screen::OnCompileCommand(const char* commandLine) {
    const auto parsed = parseCommand(commandLine);
    if (!parsed) return false;

    std::visit(Overloaded{
                   [this](const ParseError& error) { report(error.message); },
                   [this](const Command& command) {
                       std::visit(Overloaded{
                                      [this](const ShowView& show) {
                                          view_ = show.view;
                                          apply();
                                      },
                                      [this](const ReleaseView&) {
                                          view_.reset();
                                          appliedTo_.reset();
                                      },
                                      [this](const ReportStatus&) { report(status()); },
                                  },
                                  command);
                   },
               },
               *parsed);
    return true;
}

void Screen::OnRefresh(HDC, int phase) {
    if (phase != EuroScopePlugIn::REFRESH_PHASE_AFTER_LISTS || !view_) return;
    if (radarArea() != appliedTo_) apply();
}

void Screen::OnAsrContentToBeClosed() {
    // EuroScope owns no reference to this object after the ASR closes; the SDK leaves
    // freeing it to the plugin, which created it in OnRadarScreenCreated.
    delete this;
}

PixelRect Screen::radarArea() { return toPixelRect(GetRadarArea()); }

// EuroScope draws its toolbar and message panel over the radar area rather than beside it.
Reserves Screen::measuredReserves() {
    const PixelRect radar = radarArea();
    const PixelRect toolbar = toPixelRect(GetToolbarArea());
    const PixelRect chat = toPixelRect(GetChatArea());
    const Pixels top = std::clamp(toolbar.bottom - radar.top, Pixels{0}, radar.height());
    const Pixels bottom = chat.height() > Pixels{0} ? std::clamp(radar.bottom - chat.top, Pixels{0}, radar.height())
                                                     : Pixels{0};
    return {top, bottom};
}

void Screen::apply() {
    if (!view_) return;
    const PixelRect radar = radarArea();
    if (radar.width() <= Pixels{0} || radar.height() <= Pixels{0}) return;

    const GeoArea area = displayArea(*view_, view_->reserves.value_or(measuredReserves()), radar);
    SetDisplayArea(toPosition(area.southWest), toPosition(area.northEast));
    appliedTo_ = radar;
    RequestRefresh();
}

std::string Screen::status() {
    const Reserves measured = measuredReserves();
    std::string text = std::format("radar {} toolbar {} chat {} measured reserves {}/{}",
                                   describe(radarArea()), describe(toPixelRect(GetToolbarArea())),
                                   describe(toPixelRect(GetChatArea())), measured.top.value, measured.bottom.value);
    if (view_) {
        text += std::format(" | view {:.6f} {:.6f} at {:.4f} px/m", view_->centre.latitude.value,
                            view_->centre.longitude.value, view_->scale.value);
        if (view_->reserves) text += std::format(" reserves {}/{}", view_->reserves->top.value, view_->reserves->bottom.value);
    } else {
        text += " | no view";
    }
    return text;
}

void Screen::report(std::string_view message) {
    if (auto* plugin = GetPlugIn()) Plugin::report(*plugin, message);
}

}  // namespace ew
