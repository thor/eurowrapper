#pragma once

#include "Command.h"
#include "EuroScopeSdk.h"
#include "Geo.h"
#include "Protocol.h"

#include <optional>
#include <string>
#include <string_view>

namespace ew {

class Plugin;

// Keeps a radar screen on a View: applies it after EuroScope has processed pending input (such as a
// posted .dcenter) and again whenever the radar area changes size, so moving or resizing the window
// never changes the scale or the centre.
class Screen final : public EuroScopePlugIn::CRadarScreen {
public:
    explicit Screen(Plugin& plugin);

    protocol::Reply execute(const Command& command);
    [[nodiscard]] bool ready() const { return asrLoaded_; }

    bool OnCompileCommand(const char* commandLine) override;
    void OnAsrContentLoaded(bool loaded) override;
    void OnRefresh(HDC dc, int phase) override;
    void OnAsrContentToBeClosed() override;

private:
    [[nodiscard]] PixelRect radarArea();
    [[nodiscard]] Reserves measuredReserves();
    [[nodiscard]] std::string status();
    void apply();
    void report(std::string_view message);
    void loadFromAsr();
    protocol::Reply setProjection(ProjectionMode mode);

    Plugin& plugin_;
    bool asrLoaded_ = false;
    std::optional<View> view_;
    std::optional<PixelRect> appliedTo_;
    std::optional<GeoArea> keptArea_;  // a view without .ew view, put back after a projection change

};

}  // namespace ew
