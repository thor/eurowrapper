#pragma once

#include "Channel.h"
#include "Command.h"
#include "Curve.h"
#include "EuroScopeSdk.h"
#include "ExeProjection.h"
#include "Protocol.h"
#include "StatusLine.h"
#include "TopSkyCurves.h"

#include <array>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

namespace ew {

class Screen;

class Plugin final : public EuroScopePlugIn::CPlugIn {
public:
    Plugin();
    ~Plugin() override;
    Plugin(const Plugin&) = delete;
    Plugin& operator=(const Plugin&) = delete;

    EuroScopePlugIn::CRadarScreen* OnRadarScreenCreated(const char* displayName, bool needRadarContent,
                                                        bool geoReferenced, bool canBeSaved,
                                                        bool canBeCreated) override;

    void attach(Screen& screen);
    void detach(Screen& screen);

    static void report(EuroScopePlugIn::CPlugIn& plugin, std::string_view message);

    [[nodiscard]] const ExeProjection& projection() const { return projection_; }

    // Collapses the chat lines EuroScope opens at startup, once per window: a later ASR, or chat
    // the user opens, is left alone.
    void collapseStartupChat();

    // EuroScope's status line, for the whole window. Asked before the window is up (an ASR loading
    // at startup), it is applied on a later refresh.
    protocol::Reply setStatusLine(StatusLine mode);
    void applyPendingStatusLine();

    // Which lines follow the Earth (Curve.h), for the whole process. Only under the Stereographic
    // patch: EuroScope's own projection draws parallels straight already.
    protocol::Reply setCurve(const SetCurve& set);
    [[nodiscard]] std::string curvesStatus() const;
    // TopSky loads after this plug-in, so its lines are hooked on a refresh once it is there.
    void hookTopSkyWhenLoaded();

private:
    protocol::Reply onChannelMessage(std::string_view text);
    [[nodiscard]] bool stereographic() const;

    std::vector<Screen*> screens_;  // not owned: each screen deletes itself when its ASR closes
    Channel channel_;
    bool startupChatCollapsed_ = false;
    std::optional<StatusLine> pendingStatusLine_;
    ExeProjection projection_ = ExeProjection::ofThisProcess();  // the exe's code never changes while it runs
    bool magneticModel_ = false;  // the patched exe's distance tool calls this plug-in's magnetic model
    bool sdkMagnetic_ = false;    // the SDK's DirectionTo and GetReportedHeading use it too, where they are
    std::array<bool, std::size(curveTools)> curves_{true, true, true, true};
    bool distanceHooked_ = false;
    TopSkyHook topSky_ = TopSkyHook::NotLoaded;
};

}  // namespace ew
