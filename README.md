<p align="center">
  <img src="docs/assets/cover-dark.svg" alt="Perlica — Install, switch, and cleanly remove OptiScaler" width="100%" />
</p>

# Perlica

[![Website](https://img.shields.io/badge/Website-1acto.github.io%2Fperlica-3FA9F5?style=flat-square&logo=githubpages&logoColor=white)](https://1acto.github.io/perlica/)
[![CI](https://img.shields.io/github/actions/workflow/status/1acto/perlica/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/1acto/perlica/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/1acto/perlica?include_prereleases&style=flat-square&color=8C6BF2)](https://github.com/1acto/perlica/releases)
[![Windows x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D4?style=flat-square&logo=windows&logoColor=white)](https://github.com/1acto/perlica/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-34D399?style=flat-square)](LICENSE)
[![Ko-fi](https://img.shields.io/badge/Ko--fi-Support-FF5E5B?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/1acto)

A free Windows app that puts [OptiScaler](https://github.com/optiscaler/OptiScaler) into your PC games in two clicks—so you can try DLSS, FSR, and XeSS upscaling or frame generation without copying files by hand, and undo everything cleanly whenever you want.

> **Offline & single-player games only.** Online anti-cheat may flag graphics mods and ban your account.
>
> **Unofficial.** Perlica is a community tool and is not made by or affiliated with the OptiScaler team. OptiScaler is downloaded directly from its official GitHub releases.

## Download & get started

Grab the latest build from [**Releases**](https://github.com/1acto/perlica/releases) (Windows 10 22H2 or Windows 11, 64-bit) — either the installer (`Setup.exe`) or the portable `.zip` (unzip and run).

1. **Open Perlica** — your Steam games show up automatically. For any other PC game, drag and drop its `.exe` onto the window.
2. **Click Install** — Perlica downloads OptiScaler and handles all the setup for you.
3. **Press `Insert` in-game** — open the OptiScaler menu while playing to choose your upscaler and frame generation.

> Preview builds aren't code-signed yet, so Windows SmartScreen may ask the first time you open Perlica. Click **More info**, then **Run anyway**.

## What it does

- **Automatic Steam library scan**, plus drag-and-drop for any non-Steam game (with cover art lookup).
- **2-click install & clean uninstall** — remembers every file it adds or replaces so uninstalling restores your game folder back to stock.
- **Switch builds anytime** — move between Stable and Nightly, update, repair missing files, or roll back in one click.
- **Keeps your settings** — preserves your `OptiScaler.ini` edits across updates and lets you adjust upscalers, frame generation, FPS caps, and more from clean menus.
- **Verified downloads & offline cache** — checks downloads against GitHub's SHA-256 checksums and keeps saved builds ready offline.
- **Windows 11 look** — Light, Dark, and See-through Acrylic window styles.

---

## Contributing

Bug reports, ideas, and pull requests are welcome. Commits follow [Conventional Commits](https://www.conventionalcommits.org) (`feat:`, `fix:`, `refactor:`, `docs:`, `ci:`, `build:`, `test:`, `chore:`); see [`docs/VERSIONING.md`](docs/VERSIONING.md) for release and versioning rules.

### Build from source

Requirements: Windows 10 22H2 or 11 (x64) and the **.NET 10 SDK**. Visual Studio with the *WinUI application development* workload is optional.

```powershell
git clone https://github.com/1acto/perlica.git
cd perlica
dotnet build src/Perlica.App
dotnet test --project tests/Perlica.Core.Tests
```

The debug binary runs from `src/Perlica.App/bin/x64/Debug/net10.0-windows10.0.19041.0/win-x64/Perlica.exe`.

### Codebase layout

| Path | What |
| --- | --- |
| `src/Perlica.Core` | Core logic: manifest tracking, installer transactions, INI merge, GitHub releases, download cache, Steam scan |
| `src/Perlica.App` | WinUI 3 desktop app (unpackaged) |
| `tests/Perlica.Core.Tests` | xUnit tests against an in-memory file system |
| `site/` | GitHub Pages website |
| `docs/` | Specs, versioning guide, and README assets |

Per-game install state is recorded in `<game>\.perlica\manifest.json`. App data (library, settings, download cache, `perlica.log`) lives in `%LOCALAPPDATA%\Perlica`.

---

## License & legal

© 2026 **1acto and fellow contributors**. Released under the [MIT License](LICENSE) — software is provided "as is", without warranty of any kind.

Perlica is an unofficial community tool and is not affiliated with, endorsed by, or maintained by the [OptiScaler](https://github.com/optiscaler/OptiScaler) team. OptiScaler files are not bundled or redistributed by Perlica; they are downloaded directly from official OptiScaler GitHub releases under their respective license.

NVIDIA, DLSS, AMD, FidelityFX Super Resolution (FSR), Intel, XeSS, Steam, Valve, Windows, and ReShade are trademarks or registered trademarks of their respective owners. Optional components (such as `fakenvapi` and Nukem's `dlssg-to-fsr3`) remain the property of their respective authors.
