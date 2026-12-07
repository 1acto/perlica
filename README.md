# Perlica

[![Website](https://img.shields.io/badge/Website-1acto.github.io%2Fpelica-3FA9F5?style=flat-square&logo=githubpages&logoColor=white)](https://1acto.github.io/pelica/)
[![CI](https://img.shields.io/github/actions/workflow/status/1acto/pelica/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/1acto/pelica/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/1acto/pelica?include_prereleases&style=flat-square&color=8C6BF2)](https://github.com/1acto/pelica/releases)
[![Windows x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D4?style=flat-square&logo=windows&logoColor=white)](https://github.com/1acto/pelica/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-34D399?style=flat-square)](LICENSE)
[![Ko-fi](https://img.shields.io/badge/Ko--fi-Support-FF5E5B?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/1acto)

A Windows app that installs [OptiScaler](https://github.com/optiscaler/OptiScaler) into your games, switches between Stable and Nightly builds, and removes it cleanly.

> **Unofficial.** Perlica is a community tool. It is not made by or affiliated with the OptiScaler team.
> OptiScaler is downloaded directly from its official GitHub releases when you install it.
>
> **Don't use OptiScaler in online games.** Anti-cheat may ban your account.

## What it does

- Finds your Steam games, or add any game by choosing or dropping its `.exe`.
- Install, switch (Stable ↔ Nightly), update, roll back, repair and uninstall OptiScaler.
- Records every file it places in `<game>\.perlica\manifest.json`, so uninstall puts the game folder back exactly as it was.
- Keeps your `OptiScaler.ini` edits when you switch versions, and tells you which settings the new version dropped.
- Verifies downloads against GitHub's SHA-256 checksums.

## Build

Requirements: Windows 10 22H2 or 11 (x64), .NET 10 SDK. Visual Studio with the *WinUI application development* workload is optional.

```powershell
dotnet build src/Perlica.App
dotnet test --project tests/Perlica.Core.Tests
```

The app runs from `src/Perlica.App/bin/x64/Debug/net10.0-windows10.0.19041.0/win-x64/Perlica.exe`.

## Layout

| Path | What |
|---|---|
| `src/Perlica.Core` | All logic: manifest, installer, ini merge, GitHub releases, download cache, Steam scan |
| `src/Perlica.App` | WinUI 3 app (unpackaged) |
| `tests/Perlica.Core.Tests` | xUnit tests against an in-memory file system |
| `docs/` | Specs |

Data lives in `%LOCALAPPDATA%\Perlica` (library, settings, download cache, `perlica.log`).

## License

MIT
