# Contributing to EuroWrapper

This file is for building, testing and changing EuroWrapper. To use it, see the [README](README.md).

## Layout

Each tool has its own top-level folder and its own build:

| Folder | What it is |
|---|---|
| `toolbar/` | C# (.NET 10): the layout engine `EWLayout.Core`, the WPF toolbar `EWToolbar.exe` and the command line `EWLayout.exe`. |
| `toolbar/plugin/` | C++: the EuroScope plug-in `EWPlugin.dll`, built by `toolbar\plugin\build.ps1`. It ships with the toolbar, in the same release and under the same version. |
| `patcher/` | C# (.NET 10): `EWPatcher.exe`, which patches `EuroScope.exe`. Its machine-code sources are in `patcher/caves`. |
| `logo/` | SVG sources of the logos; `mise run logo` renders the committed `.png` and `.ico` files. |
| `docs/` | [euroscope/](docs/euroscope/README.md): how EuroScope behaves, what its machine code showed, and how the patches work, one page per task. |

[AGENTS.md](AGENTS.md) has the code style, known pitfalls, and how to test safely next to a running EuroScope session. Read it before your first change.

## Requirements

- Windows, and EuroScope 3.2.3.2. The plug-in builds against the SDK in EuroScope's program folder (`C:\Program Files (x86)\EuroScope` by default; set `EUROSCOPE_DIR` to use another folder).
- Visual Studio 2022 Build Tools with the C++ workload, for the plug-in and for `mise run caves`.
- [PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) (`pwsh`), for the plug-in's build script.
- [mise](https://mise.jdx.dev): `mise install` sets up the .NET 10 SDK, Python and resvg that the tasks use.

## Tasks

`mise tasks` lists them. They run in `cmd`; the plug-in's build script runs in `pwsh`. `mise run layout` opens EuroScope windows, and `mise run stop` closes your EuroWrapper airport windows once you have closed the main window yourself.

Without mise, run `pwsh toolbar\plugin\build.ps1` for the plug-in, and `dotnet publish src/<project> -c Release -o bin` in `toolbar` or `patcher`.

## Testing

Prefer `mise run test`: it opens no windows and writes nothing under `%APPDATA%`. Tests that need your own EuroScope files (`EuroScope.exe` for the patcher, your profile for one toolbar test) skip themselves when the files are missing, and only read them.

Live tests open EuroScope windows. Run them against a sandbox, so they leave your own session and files alone: copy your profile to a temp folder, write a settings file whose `Profile` points at the copy, and pass it with `--settings <file>` to `EWLayout.exe` or `EWToolbar.exe`. AGENTS.md has the details.

## Commits and releases

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org) with the tool as scope: `feat(patcher): …`, `fix(toolbar): …`, `docs: …`.

[release-please](https://github.com/googleapis/release-please) reads them to version and release each tool on its own. AGENTS.md has the details, including how to add a tool.
