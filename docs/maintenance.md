# Building and releasing

English | [日本語](maintenance.ja.md)

## Building

You need Git, PowerShell 7.6 or later, the .NET 10 SDK specified in `global.json`, and Visual Studio C++ Build Tools. Include the x64 build tools and Windows SDK when installing C++ Build Tools. Running RPC also requires the .NET 10 Desktop Runtime.

Run these commands from the RPC repository root:

```powershell
git submodule update --init --recursive
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

The ZIP file is written to `dist/`.

The build automatically downloads Doorstop and the in-game .NET runtime using the settings in `Gakumas-State/build/runtime.json`. See [State's build guide](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.md) for runtime and license updates.

Specifying `-IncludeTransitionDiagnostics` also downloads Dobby. If you use previously downloaded ZIPs, add `dobby.zip` to the folder containing the Doorstop and .NET runtime ZIPs.

License documents are in [`licenses/`](../licenses/).

After extracting the ZIP file, run this command from the extracted folder to verify the included files:

```powershell
.\GakumasRpcSetup.exe --verify-package
```

## Releasing

Run the "Build release draft" workflow in GitHub Actions and enter the version number. Review the release draft and attached ZIP file before publishing.

## Discord images

Character images are in [`assets/discord/small_image/`](../assets/discord/small_image/). Upload them in the Discord Developer Portal and use each filename without its extension as the image key. The main image key is `icon-1`.
