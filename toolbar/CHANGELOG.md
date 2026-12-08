# Changelog

## 0.1.0 (2026-12-08)


### ⚠ BREAKING CHANGES

* **toolbar:** EW profiles in the EW folder; airport ASRs name the sector file
* **toolbar:** keep settings, state and airport list in the EW folder
* **toolbar:** EW settings.json must use FallbackGroundASR instead of Asr.
* **toolbar:** the PowerShell scripts and module are gone, and main windows started before "EW main.prf" existed are no longer recognised.

### Features

* logo icons for the toolbar and patcher; mise run logo renders them ([6a1dea8](https://github.com/thor/eurowrapper/commit/6a1dea80329a21c4b40191e0034d74898ca6bcd6))
* **plugin:** stereographic projection through ".ew projection stereo|flat" (prototype) ([4e68ab0](https://github.com/thor/eurowrapper/commit/4e68ab0b028184166383118b0d51bd20df6a7512))
* **toolbar:** airport windows start from the airport's own GROUND ASR when there is one ([691491e](https://github.com/thor/eurowrapper/commit/691491e3ae7775125ecb7e0a59989b4715b1c16c))
* **toolbar:** ask for the EuroScope profile on the first run instead of defaulting to one user's ([ec5b465](https://github.com/thor/eurowrapper/commit/ec5b465a28e5702c052bd42228c003ab4013c225))
* **toolbar:** C# toolbar and command line replace the PowerShell engine ([b6c9b57](https://github.com/thor/eurowrapper/commit/b6c9b579b0325cca6b1783febc6f4888f5fef976))
* **toolbar:** check GitHub for newer toolbar and EWPatcher releases and install them ([74684f9](https://github.com/thor/eurowrapper/commit/74684f9dc8aa039b16ff54453c8082eee833f18d))
* **toolbar:** EW profiles in the EW folder; airport ASRs name the sector file ([04acb5f](https://github.com/thor/eurowrapper/commit/04acb5fbdd6e933e12e8656c3c68c5823574bedd))
* **toolbar:** Fill zooms each airport to fit its window ([3283952](https://github.com/thor/eurowrapper/commit/328395274e4cfea1a7ab28cdc9e8a435d3abf8e4))
* **toolbar:** frame in the projection EuroScope.exe has instead of switching it ([2184c7f](https://github.com/thor/eurowrapper/commit/2184c7fcb8d2598cdb99bc70991459060771192d))
* **toolbar:** globe-correct (stereographic) map option for every EW window ([78bd6fd](https://github.com/thor/eurowrapper/commit/78bd6fd0d865e5f92e06424a960e25c67c8fe43a))
* **toolbar:** hide EuroScope's status line below airport windows ([c838e1b](https://github.com/thor/eurowrapper/commit/c838e1b0bb5652276fb8554e0848b4f4e8395640))
* **toolbar:** keep settings, state and airport list in the EW folder ([fcf8b51](https://github.com/thor/eurowrapper/commit/fcf8b51c9951f0a5adb9197971b83925326deac0))
* **toolbar:** link to the repository from the context menu ([7a9fba4](https://github.com/thor/eurowrapper/commit/7a9fba42282cdc2720b70e1307a3cd9b4be92988))
* **toolbar:** per-airport settings overrides; airport windows hide chat handlers and put METAR top right ([a199a04](https://github.com/thor/eurowrapper/commit/a199a04d0e68d12d2418d5f9b184c5d462dcc3ab))
* **toolbar:** ship the plug-in with the toolbar, from toolbar/plugin ([55b5715](https://github.com/thor/eurowrapper/commit/55b57151a9bcbefbd11e7d819039fc5be7e606d0))
* **toolbar:** write PluginSettings into other plug-ins' local settings files before starting windows ([a6aadb0](https://github.com/thor/eurowrapper/commit/a6aadb030112231f9c86bb733a43a9bccbb79114))


### Bug Fixes

* **toolbar:** a hidden status line gives its rows to the airport ([2e8d870](https://github.com/thor/eurowrapper/commit/2e8d870fe2ff8bcf1353b5b37b5c4a1af2f99473))
* **toolbar:** a sibling folder such as "EuroScope2" is outside the profile folder ([ec0bf76](https://github.com/thor/eurowrapper/commit/ec0bf76f225e39e95b5c4d5b8c5c91cff067d092))
* **toolbar:** never close the main window; kill airport windows ([82d69a8](https://github.com/thor/eurowrapper/commit/82d69a8a01b5ae8dcb4b8da414a0578d52e11c5b))
* **toolbar:** offer only releases whose files are uploaded, and harden the update ([bb61b97](https://github.com/thor/eurowrapper/commit/bb61b97e9c618a0e619a96cf92caf4cfdfffbd17))
* **toolbar:** recognise EW windows whose profile path is unquoted ([e308965](https://github.com/thor/eurowrapper/commit/e308965e22120f6a19ab3654a2b8f1b02d605c94))
* **toolbar:** start EuroScope in the profile folder; chat levels don't keep the chat closed ([d38e9e2](https://github.com/thor/eurowrapper/commit/d38e9e20d1a0fcee02f5d8e78f5daf3a7f9ee961))


### Code Refactoring

* **toolbar:** rename settings Asr to FallbackGroundASR and MainAsr to MainASR ([ea37f88](https://github.com/thor/eurowrapper/commit/ea37f8891019107310b9ac69b4abadafee67e492))
