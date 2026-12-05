#include "Plugin.h"

#include "Screen.h"

#include <string>

namespace ew {

namespace {
constexpr const char* name = "EuroWrapper";
}

Plugin::Plugin()
    : CPlugIn(EuroScopePlugIn::COMPATIBILITY_CODE, name, "1.0.0", "EuroWrapper", "EuroWrapper") {}

EuroScopePlugIn::CRadarScreen* Plugin::OnRadarScreenCreated(const char*, bool, bool geoReferenced, bool, bool) {
    // Ownership passes to the screen itself, which deletes itself when its ASR closes.
    return geoReferenced ? new Screen{} : nullptr;
}

void Plugin::report(EuroScopePlugIn::CPlugIn& plugin, std::string_view message) {
    const std::string text{message};
    plugin.DisplayUserMessage(name, name, text.c_str(), true, false, false, false, false);
}

}  // namespace ew
