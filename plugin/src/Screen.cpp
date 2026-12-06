#include "Screen.h"

#include "CommandLine.h"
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

LatLon toLatLon(const EuroScopePlugIn::CPosition& position) {
    return {Degrees{position.m_Latitude}, Degrees{position.m_Longitude}};
}

std::string describe(const PixelRect& rect) {
    return std::format("({},{})-({},{})", rect.left.value, rect.top.value, rect.right.value, rect.bottom.value);
}

}  // namespace

Screen::Screen(Plugin& plugin) : plugin_{plugin} { plugin_.attach(*this); }

protocol::Reply Screen::execute(const Command& command) {
    using protocol::Reply;
    return std::visit(Overloaded{
                          [this](const ShowView& show) {
                              view_ = show.view;
                              appliedTo_.reset();
                              RequestRefresh();
                              return Reply::Ok;
                          },
                          [this](const ReleaseView&) {
                              view_.reset();
                              appliedTo_.reset();
                              return Reply::Ok;
                          },
                          [this](const ReportStatus&) {
                              report(status());
                              return Reply::Ok;
                          },
                          [this](const CentreProjection& centre) {
                              if (!typeCommand(std::format(".dcenter {}", centre.airport))) return Reply::NotReady;
                              appliedTo_.reset();  // .dcenter moves the view; put it back afterwards
                              return Reply::Ok;
                          },
                          [this](const SetProjection& set) { return setProjection(set.mode); },
                          [this](const QueryReady&) { return asrLoaded_ ? Reply::Ok : Reply::NotReady; },
                      },
                      command);
}

protocol::Reply Screen::setProjection(ProjectionMode mode) {
    using protocol::Reply;
    ProjectionHook& hook = plugin_.projection();
    const ProjectionMode previous = hook.mode();
    // Read before switching: EuroScope turns its frame into lat/lon through the projection.
    EuroScopePlugIn::CPosition southWest, northEast;
    GetDisplayArea(&southWest, &northEast);
    const auto changed = hook.set(mode);
    if (!changed) {
        report(changed.error());
        return Reply::Unsupported;
    }
    if (!*changed) return Reply::Ok;

    // EuroScope keeps its map already projected and re-projects it only on .dcenter, which also
    // centres the view on the point: re-centre on the current point, then put the view back.
    const auto reference = hook.reference();
    if (!reference) return Reply::NotReady;
    if (!view_) {
        const PlaneFrame shown = frameOf(MapProjection{previous, *reference}, toLatLon(southWest), toLatLon(northEast));
        const auto [newSouthWest, newNorthEast] = cornersOf(MapProjection{mode, *reference}, shown);
        keptArea_ = GeoArea{newSouthWest, newNorthEast};
    }
    if (!typeCommand(std::format(".dcenter {}", sectorCoordinate(*reference)))) return Reply::NotReady;
    appliedTo_.reset();
    RequestRefresh();
    return Reply::Ok;
}

bool Screen::OnCompileCommand(const char* commandLine) {
    const auto parsed = parseCommand(commandLine);
    if (!parsed) return false;
    if (!*parsed) {
        report(parsed->error().message);
    } else if (std::holds_alternative<QueryReady>(**parsed)) {
        report(asrLoaded_ ? "ready" : "not ready");
    } else if (execute(**parsed) == protocol::Reply::NotReady) {
        report("not ready");
    }
    return true;
}

void Screen::OnAsrContentLoaded(bool) {
    asrLoaded_ = true;
    loadFromAsr();
}

// Generated ASRs carry the window's view, so a new window comes up framed without being told.
void Screen::loadFromAsr() {
    // Projection first: its .dcenter re-centres on the current point, the airport's must come after.
    for (const auto& [variable, prefix] : {std::pair{"Projection", ".ew projection "}, std::pair{"Dcenter", ".ew dcenter "},
                                           std::pair{"View", ".ew view "}}) {
        const char* value = GetDataFromAsr(variable);
        if (!value || !*value) continue;
        if (const auto parsed = parseCommand(std::string{prefix} + value); parsed && *parsed) execute(**parsed);
    }
}

void Screen::OnRefresh(HDC, int phase) {
    if (phase != EuroScopePlugIn::REFRESH_PHASE_AFTER_LISTS) return;
    if (keptArea_) {
        SetDisplayArea(toPosition(keptArea_->southWest), toPosition(keptArea_->northEast));
        keptArea_.reset();
        RequestRefresh();
    }
    // The first refresh after the ASR loads: the window is up and its command line exists.
    if (asrLoaded_) plugin_.collapseStartupChat();
    if (!view_) return;
    if (radarArea() != appliedTo_) apply();
}

void Screen::OnAsrContentToBeClosed() {
    plugin_.detach(*this);
    // The SDK's contract: a plug-in-created screen frees itself as the last action here.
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

    const Reserves reserves = view_->reserves.value_or(measuredReserves());
    const ProjectionHook& hook = plugin_.projection();
    const auto reference = hook.reference();
    const GeoArea area = hook.mode() != ProjectionMode::Flat && reference
                             ? displayArea(*view_, reserves, radar, MapProjection{hook.mode(), *reference})
                             : displayArea(*view_, reserves, radar);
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
    text += std::format(" | projection {}", describe(plugin_.projection().mode()));
    if (const auto reference = plugin_.projection().reference()) text += std::format(" around {}", sectorCoordinate(*reference));

    // Pixel to position and back runs both hooked functions, as a mouse click on a target does.
    const PixelRect radar = radarArea();
    const POINT middle{static_cast<LONG>((radar.left.value + radar.right.value) / 2),
                       static_cast<LONG>((radar.top.value + radar.bottom.value) / 2)};
    const EuroScopePlugIn::CPosition position = ConvertCoordFromPixelToPosition(middle);
    const POINT back = ConvertCoordFromPositionToPixel(position);
    text += std::format(" | probe ({},{}) -> {} -> ({},{})", middle.x, middle.y, sectorCoordinate(toLatLon(position)), back.x, back.y);
    return text;
}

void Screen::report(std::string_view message) { Plugin::report(plugin_, message); }

}  // namespace ew
