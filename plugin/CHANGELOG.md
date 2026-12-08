# Changelog

## 0.1.0 (2026-12-08)


### ⚠ BREAKING CHANGES

* **toolbar:** the PowerShell scripts and module are gone, and main windows started before "EW main.prf" existed are no longer recognised.

### Features

* **patcher:** lines along parallels curve under the stereographic projection ([1b339c2](https://github.com/thor/eurowrapper/commit/1b339c2effadc7fc210933e39ec6183e77ce9170))
* **plugin:** .ew statusline shown|chatonly|hidden hides EuroScope's status line ([e66faee](https://github.com/thor/eurowrapper/commit/e66faee7d4044957aba4038c2e9baa063642fd5d))
* **plugin:** collapse the chat EuroScope opens at startup, once per airport window ([1dd22dc](https://github.com/thor/eurowrapper/commit/1dd22dca48d169ec240e16d26d6d609f0b71675c))
* **plugin:** magnetic variation where plug-ins ask for it ([df2fc8c](https://github.com/thor/eurowrapper/commit/df2fc8c39446a8335b04117f22cc8734ccdc9fd5))
* **plugin:** stereographic projection through ".ew projection stereo|flat" (prototype) ([4e68ab0](https://github.com/thor/eurowrapper/commit/4e68ab0b028184166383118b0d51bd20df6a7512))
* **plugin:** World Magnetic Model for the distance tool's headings ([881a6de](https://github.com/thor/eurowrapper/commit/881a6de33e2ae624d208e89a50c659e9815e514b))
* **toolbar:** C# toolbar and command line replace the PowerShell engine ([b6c9b57](https://github.com/thor/eurowrapper/commit/b6c9b579b0325cca6b1783febc6f4888f5fef976))
* **toolbar:** frame in the projection EuroScope.exe has instead of switching it ([2184c7f](https://github.com/thor/eurowrapper/commit/2184c7fcb8d2598cdb99bc70991459060771192d))
* **toolbar:** globe-correct (stereographic) map option for every EW window ([78bd6fd](https://github.com/thor/eurowrapper/commit/78bd6fd0d865e5f92e06424a960e25c67c8fe43a))


### Bug Fixes

* **patcher:** keep the grabbed point under the cursor when a drag re-centres the map ([ec2c5f1](https://github.com/thor/eurowrapper/commit/ec2c5f13b6ebfdad3a37cdf8efb6ee5c28e5fca6))
* **plugin:** frame views in the stereographic plane and keep a plain ASR's view across a switch ([8a88305](https://github.com/thor/eurowrapper/commit/8a883051668fa135090533cc3aa8768313ee7915))
* **plugin:** recognise the stereographic caves at their new place ([f4e25eb](https://github.com/thor/eurowrapper/commit/f4e25eb71fca05126743e64a60c8f8020dce5c0f))
