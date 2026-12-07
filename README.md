# Perlica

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
