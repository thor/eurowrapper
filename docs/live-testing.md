# Live-test techniques

Read the safety rules in `AGENTS.md` first: the user's own EuroScope session runs while you test.

- Nothing needs admin: `EuroScopeProcesses.Start` starts EuroScope with `__COMPAT_LAYER=RunAsInvoker`, in the profile folder (`%APPDATA%\EuroScope`, the user's "Run in folder"): in its program folder it logs errors creating `ipaddr.txt` and other files. Windows strips that variable from child processes, so a test cannot detect it.
- A test started from your own script needs the sandbox as working folder, or EuroScope writes `ipaddr.txt`, `version.txt` and more into the current folder.
- A sandbox copy of the profile keeps `m_AutoProxyMode:1`, so its windows connect as proxy clients to the user's running EuroScope (they show live traffic). To avoid that, set it to 0 in the sandbox's copied `General.txt` (main window) and in the sandbox settings file's `AirportSettings` (airport windows). The user's own windows also sit under the sandbox's screen positions: check a screenshot's title before trusting it.
- Screenshots: `Graphics.CopyFromScreen` works; plain `PrintWindow` returns black for the radar. `PrintWindow` with `PW_RENDERFULLCONTENT` (2) captures the window even when others cover it, but often mid-repaint (grey radar or band): retry until the title bar and radar are painted. Other jobs' sandbox windows open at the same EW positions with the same titles, so prefer it over a screen grab.
- Plug-in output (`.ew status`) appears in the "EuroWrapper" chat tab, which is not selected by default: post `WM_LBUTTONDOWN/UP` to the tab label (no cursor move), then screenshot.
- The toolbar writes `EW\state.json` (expanded state, position, options): give a test toolbar `--settings` with a sandbox profile, or back the file up and restore it. Outside mise, set `EW_NO_UPDATE_CHECK` (see `mise.toml`).
- The plug-in answers on a channel (`PluginChannel` in `toolbar/src/EWLayout.Core/Native.cs`): `.ew ready` returns 1 once its ASR is loaded (codes in `toolbar/plugin/src/Protocol.h`).
- UI Automation sees the toolbar's WPF controls: set the ICAO box through `ValuePattern`, press buttons through `InvokePattern` (find them by `HelpText`, their tooltip). Posted mouse messages don't reach WPF, so clicking or dragging the "EW" button needs real input.
