# Development and maintenance

English | [日本語](maintenance.ja.md)

This guide covers building RPC and investigating display or transmission issues. See [Architecture](architecture.md) for the processing flow.

## Building

Install the following, then run the commands from the RPC repository root:

- Git
- PowerShell 7.6 or later
- The .NET 10 SDK specified in `global.json`
- Visual Studio C++ Build Tools with x64 tools and the Windows SDK

```powershell
git submodule update --init --recursive
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

The ZIP is written to `dist/`. Running RPC also requires the .NET 10 Desktop Runtime.

Doorstop and the in-game .NET runtime are downloaded according to `Gakumas-State/build/runtime.json`. See [State's development and maintenance guide](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.md) for updates and licensing. RPC's license documents are in [licenses/](../licenses/).

Verify the distribution files from the extracted ZIP directory:

```powershell
.\GakumasRpcSetup.exe --verify-package
```

### Validating the sender

The build runs [ValidateDiscordSender.ps1](../tools/ValidateDiscordSender.ps1) to check immediate sending. The sender uses DiscordRichPresence's private `connection` and `queueUpdatedEvent` fields, so library updates also require validation.

For a manual check, pass the DLL build-output directory as `-BridgeDirectory`. This must contain `GakumasDiscordPresence.dll`, `DiscordRPC.dll`, and `Newtonsoft.Json.dll`, rather than the single-EXE distribution.

## Releasing

If State changed, commit and push it first, then record that submodule commit in RPC. Actions checks out the recorded commit for the build.

Run GitHub Actions' "Build release draft" workflow with a version number to create a draft with the ZIP attached. Review the draft and ZIP before publishing.

## Checking activity

Run these commands from the directory containing `GakumasDiscordPresence.exe`:

```powershell
.\GakumasDiscordPresence.exe '<game-install-directory>' --state
.\GakumasDiscordPresence.exe '<game-install-directory>'
.\GakumasDiscordPresence.exe '<game-install-directory>' --screen-title
```

| Argument | Output |
| --- | --- |
| `--state` | State's read result |
| Game directory only | Normal RPC activity |
| `--screen-title` | Foreground heading, `ForegroundTitle` |

All three read once without sending to Discord. They do not apply the transition holds used during continuous monitoring.

### Produce flicker and transmission delays

Exit the tray application before starting this command:

```powershell
.\GakumasDiscordPresence.exe '<game-install-directory>' --discord '<Application ID>' --trace-produce
```

The trace records progress, activity, and hold reasons as JSON. Outcomes are `Held`, `Unchanged`, or `Queued`. It records during produce and when leaving produce, skipping repeated identical entries.

Use the `OnPresenceUpdate` log to check Discord's receipt. This records receipt, not the time at which the profile display changed.

| Issue | Where to look |
| --- | --- |
| Missing values or wrong screen classification | Compare `--state` with the game screen, then inspect State |
| Wrong display fields or parent inheritance | [Activity.cs](../src/GakumasDiscordPresence/Activity.cs) |
| Old activity reappears during navigation | [PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) and hold logs |
| Incorrect playback bar | [PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) and State's position, duration, and speed |
| Display changes late after sending | Queue records, [DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs), and receipt logs |
| Application fails to start | [GakumasRpcStartup](../src/GakumasRpcStartup/) and [StartupRegistration.cs](../src/Shared/StartupRegistration.cs) |

### Recording in-game transitions

Build with `-IncludeTransitionDiagnostics` to include the Dobby hooking library. If using downloaded ZIPs through `-DependencyDirectory`, place `dobby.zip` alongside the Doorstop and .NET runtime ZIPs.

See [State's transition diagnostic instructions](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.md#recording-screen-transitions) for enabling and recording.

## Discord images

Idol images are in [assets/discord/small_image/](../assets/discord/small_image/). Upload them in Discord Developer Portal and use filenames without extensions as image keys. The main image key is `icon-1`.

See the [translation guide](../locales/README.md) for editing and validating translations.
