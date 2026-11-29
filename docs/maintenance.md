# Building and releasing

English | [日本語](maintenance.ja.md)

## Building

Use Git, PowerShell 7.6 or later, the .NET 10 SDK specified in `global.json`, and Visual Studio C++ Build Tools with x64 tools and the Windows SDK. After cloning RPC, initialize its State submodule:

```powershell
git submodule update --init --recursive
```

The .NET 10 runtime used inside the game and Doorstop are obtained from the official distributions recorded in State's `build/runtime.json`. RPC outside the game requires a separately installed .NET 10 Desktop Runtime.

```powershell
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

The distribution ZIP is written to `dist`. The build uses `Gakumas-State/` and records its commit in the package manifest. If it will be used alongside standalone State, build both from that State commit.

See [State's build guide](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.md) for using previously downloaded ZIPs, updating bundled runtimes, and shared license handling. Diagnostic builds using `-IncludeTransitionDiagnostics` also require Dobby. When supplying previously downloaded ZIPs, add `dobby.zip` to the same directory.

RPC-specific license materials are in [`licenses/`](../licenses/). The build checks the dependencies being published, including those bundled in a single EXE, against `packages.json` and includes their materials. After extracting the ZIP, run `GakumasRpcSetup.exe --verify-package` to verify files and license materials.

See [State's build guide](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.md#updating-the-reader-dll) for reader DLL updates and the [translation guide](../locales/README.md) for localization.

## Updating State

Publish the State commit first, then select it in the submodule and stage the updated reference in RPC:

```powershell
git -C Gakumas-State fetch origin
git -C Gakumas-State checkout <commit>
git add Gakumas-State
```

Commit the updated reference with any related RPC changes. Other checkouts can load the recorded version with `git submodule update --init --recursive`.

## Releasing

Run the "Build release draft" workflow in Actions and enter the version. The workflow checks out RPC and its recorded State submodule; no State repository variables are needed. Check the generated draft and attached ZIP before publishing.

## Discord images

Character images are in [`assets/discord/small_image/`](../assets/discord/small_image/). Use the filename without its extension as the registration key in the Developer Portal. The main image key is `icon-1`.
