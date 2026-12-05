#pragma once

#include "EuroScopeSdk.h"

#include <string_view>

namespace ew {

class Plugin final : public EuroScopePlugIn::CPlugIn {
public:
    Plugin();

    EuroScopePlugIn::CRadarScreen* OnRadarScreenCreated(const char* displayName, bool needRadarContent,
                                                        bool geoReferenced, bool canBeSaved,
                                                        bool canBeCreated) override;

    static void report(EuroScopePlugIn::CPlugIn& plugin, std::string_view message);
};

}  // namespace ew
