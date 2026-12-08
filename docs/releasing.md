# Releasing

release-please (`.github/release-please-config.json`, `.github/.release-please-manifest.json`, `.github/workflows/release-please.yml`) gives each tool its own release PR, `CHANGELOG.md` and `<component>-v<version>` tag, from Conventional Commits scoped to the tool. It writes each tool's `version.txt`, which the build reads (`Directory.Build.props`; `toolbar/plugin/build.ps1` passes the toolbar's to the plug-in as `EW_VERSION`).

## Adding a tool

1. Create `<tool>/version.txt`.
2. Add `"<tool>": { "release-type": "simple", "component": "<tool>", "changelog-path": "CHANGELOG.md" }` to the config and `"<tool>": "<version>"` to the manifest.
3. Add a job to `release-please.yml` that builds the tool and uploads it to the release when `steps.release.outputs['<tool>--release_created']` is set, and add its tests and build to `workflows/ci.yml`.

The toolbar's job also builds the plug-in and attaches `EWToolbar.exe`, `EWLayout.exe` and `EWPlugin.dll`: the names `Releases.ToolbarFiles` downloads. A job that needs EuroScope's SDK, `EuroScope.exe` or `EuroScopePlugInDll.dll` uses `.github/actions/euroscope-sdk`, which sets `EUROSCOPE_DIR`.
