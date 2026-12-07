# Contributing to EuroWrapper

This file is for building, testing and changing EuroWrapper. To use it, see the [README](README.md).

## Layout

Each tool has its own top-level folder and its own build:

| Folder | What it is |
|---|---|
| `toolbar/` | C# (.NET 10): the layout engine `EWLayout.Core`, the WPF toolbar `EWToolbar.exe` and the command line `EWLayout.exe`. |
| `plugin/` | C++: the EuroScope plug-in `EWPlugin.dll`, built by `plugin\build.ps1`. |
| `patcher/` | C# (.NET 10): `EWPatcher.exe`, which patches `EuroScope.exe`. Its machine-code sources are in `patcher/caves`. |
| `logo/` | SVG sources of the logos; `mise run logo` renders the committed `.png` and `.ico` files. |
| `docs/` | [EuroScope.md](docs/EuroScope.md): how EuroScope behaves, what its machine code showed, and how the patches work. |

[AGENTS.md](AGENTS.md) has the code style, known pitfalls, and how to test safely next to a running EuroScope session. Read it before your first change.

## Requirements

- Windows, and EuroScope 3.2.3.2. The plug-in builds against the SDK in EuroScope's program folder (`C:\Program Files (x86)\EuroScope` by default; set `EUROSCOPE_DIR` to use another folder).
- Visual Studio 2022 Build Tools with the C++ workload, for the plug-in and for `mise run caves`.
- [PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) (`pwsh`), for the plug-in's build script.
- [mise](https://mise.jdx.dev): `mise install` sets up the .NET 10 SDK, Python and resvg that the tasks use.

## Tasks

All tasks run in `cmd`; the plug-in's build script runs in `pwsh`. `mise tasks` lists them.

| Command | What it does |
|---|---|
| `mise run build` | Builds the plug-in into `plugin\bin\EWPlugin.dll`. |
| `mise run build:toolbar` | Builds the plug-in, then `toolbar\bin\EWToolbar.exe` and `EWLayout.exe` with the plug-in next to them. |
| `mise run build:patcher` | Builds `patcher\bin\EWPatcher.exe`. |
| `mise run test` | Runs the plug-in's, the toolbar's and the patcher's unit tests. Opens no windows and writes nothing under `%APPDATA%`. |
| `mise run toolbar` | Builds and starts the toolbar. |
| `mise run patcher` | Builds and opens the patcher. |
| `mise run plan ENGM ENBR` | Prints a layout without opening anything. |
| `mise run layout ENGM ENBR` | Opens or updates the layout from the command line. **Opens EuroScope windows.** |
| `mise run stop` | Closes every EuroWrapper airport window, once you have closed the EuroWrapper main window yourself. |
| `mise run caves` | Assembles `patcher\caves` and prints the bytes the patch files carry. |
| `mise run logo` | Renders the logos. |
| `mise run clean` | Removes the plug-in, toolbar and patcher build output. |

Without mise, run `pwsh plugin\build.ps1` for the plug-in, and `dotnet publish src/<project> -c Release -o bin` in `toolbar` or `patcher`.

## Testing

Prefer `mise run test`. Tests that need your own EuroScope files (`EuroScope.exe` for the patcher, your profile for one toolbar test) skip themselves when the files are missing, and only read them.

Live tests open EuroScope windows. Run them against a sandbox, so they leave your own session and files alone: copy your profile to a temp folder, write an `EW settings.json` whose `Profile` points at the copy, and pass it with `--settings <file>` to `EWLayout.exe` or `EWToolbar.exe`. AGENTS.md describes the details.

## Commits and releases

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org) with the tool as scope: `feat(patcher): …`, `fix(toolbar): …`, `docs: …`.

[release-please](https://github.com/googleapis/release-please) reads them to pick each tool's next version and write its `CHANGELOG.md`. Each tool is released on its own, with tags like `patcher-v0.1.0`; its version is in `<tool>/version.txt`, which only release-please writes. The configuration is in `.github/`. AGENTS.md lists the steps to add a new tool.
