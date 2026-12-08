#include "Plugin.h"

#include <memory>

namespace {
std::unique_ptr<ew::Plugin> instance;
}

void __declspec(dllexport) EuroScopePlugInInit(EuroScopePlugIn::CPlugIn** pluginInstance) {
    instance = std::make_unique<ew::Plugin>();
    *pluginInstance = instance.get();
}

void __declspec(dllexport) EuroScopePlugInExit() { instance.reset(); }
