# Building and releasing

English | [日本語](maintenance.ja.md)

## Building

Use PowerShell 7.6 or later, the .NET 10 SDK specified in `global.json`, and Visual Studio C++ Build Tools with x64 tools and the Windows SDK. Place the State source in a sibling directory named `Gakumas-State`. Use `-StateRoot` if it is elsewhere.

The .NET 10 runtime used inside the game and Doorstop are obtained from the official distributions recorded in State's `build/runtime.json`. RPC outside the game requires a separately installed .NET 10 Desktop Runtime.

```powershell
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

The distribution ZIP is written to `dist`. If it will be used alongside standalone State, build both from the same State commit.

See State's `docs/maintenance.md` for using previously downloaded ZIPs, updating bundled runtimes, and shared license handling. Diagnostic builds using `-IncludeTransitionDiagnostics` also require Dobby. When supplying previously downloaded ZIPs, add `dobby.zip` to the same directory.

RPC-specific license materials are in [`licenses/`](../licenses/). The build checks the dependencies being published, including those bundled in a single EXE, against `packages.json` and includes their materials. After extracting the ZIP, run `GakumasRpcSetup.exe --verify-package` to verify files and license materials.

See State's `docs/maintenance.md` for reader DLL updates and the [translation guide](../locales/README.md) for localization.

## Releasing

Set these GitHub repository variables:

- `GAKUMAS_STATE_REPOSITORY`: State's public repository (`owner/repo`)
- `GAKUMAS_STATE_COMMIT`: The 40-character commit SHA to build from

Run the "Build release draft" workflow in Actions and enter the version. Check the generated draft and attached ZIP before publishing.

## Discord images

Character images are in [`assets/discord/small_image/`](../assets/discord/small_image/). Use the filename without its extension as the registration key in the Developer Portal. The main image key is `icon-1`.
