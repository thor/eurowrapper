#pragma once

#include "Channel.h"
#include "EuroScopeSdk.h"
#include "Protocol.h"

#include <string_view>
#include <vector>

namespace ew {

class Screen;

class Plugin final : public EuroScopePlugIn::CPlugIn {
public:
    Plugin();

    EuroScopePlugIn::CRadarScreen* OnRadarScreenCreated(const char* displayName, bool needRadarContent,
                                                        bool geoReferenced, bool canBeSaved,
                                                        bool canBeCreated) override;

    void attach(Screen& screen);
    void detach(Screen& screen);

    static void report(EuroScopePlugIn::CPlugIn& plugin, std::string_view message);

private:
    protocol::Reply onChannelMessage(std::string_view text);

    std::vector<Screen*> screens_;  // not owned: each screen deletes itself when its ASR closes
    Channel channel_;
};

}  // namespace ew
