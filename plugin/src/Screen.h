#pragma once

#include "EuroScopeSdk.h"
#include "Geo.h"

#include <optional>
#include <string>
#include <string_view>

namespace ew {

// Keeps a radar screen on a View: re-applies it whenever the radar area changes size, so
// moving or resizing the window never changes the scale or the centre.
class Screen final : public EuroScopePlugIn::CRadarScreen {
public:
    bool OnCompileCommand(const char* commandLine) override;
    void OnRefresh(HDC dc, int phase) override;
    void OnAsrContentToBeClosed() override;

private:
    [[nodiscard]] PixelRect radarArea();
    [[nodiscard]] Reserves measuredReserves();
    [[nodiscard]] std::string status();
    void apply();
    void report(std::string_view message);

    std::optional<View> view_;
    std::optional<PixelRect> appliedTo_;
};

}  // namespace ew
