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

The build automatically downloads Doorstop, the in-game .NET runtime, and Dobby as specified in `Gakumas-State/build/runtime.json`. See [State's development and maintenance guide](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.md) for updates and licensing. RPC's license documents are in [licenses/](../licenses/).

Verify the distribution files from the extracted ZIP directory:

```powershell
.\GakumasRpcSetup.exe --verify-package
```

### Validating the sender

The sender relies on DiscordRichPresence's private `connection` and `queueUpdatedEvent` fields, so immediate sending needs to be checked when the library is updated. The build includes this check through [ValidateDiscordSender.ps1](../tools/ValidateDiscordSender.ps1).

To run the check manually, pass the directory containing `GakumasDiscordPresence.dll`, `DiscordRPC.dll`, and `Newtonsoft.Json.dll` as `-BridgeDirectory`.

## Releasing

If State has changed, commit and push it first, then update RPC's submodule reference to that commit. Actions builds against the State commit recorded in RPC.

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

These commands read state once and print the result without sending anything to Discord. They do not apply the transition holds used during continuous monitoring; use the tracing command below to investigate behavior during transitions.

### Produce flicker and transmission delays

Exit the tray application before starting this command:

```powershell
.\GakumasDiscordPresence.exe '<game-install-directory>' --discord '<Application ID>' --trace-produce
```

This command records progress, activity, and hold reasons as JSON, with each decision marked `Held`, `Unchanged`, or `Queued`. Recording covers produce and the transition out of it, skipping repeated identical entries.

The `OnPresenceUpdate` log confirms that Discord received an update, but does not indicate when it appeared on the user's profile.

| Issue | Where to look |
| --- | --- |
| Missing values or wrong screen classification | Compare `--state` with the game screen, then inspect State |
| Wrong display fields or parent inheritance | [Activity.cs](../src/GakumasDiscordPresence/Activity.cs) |
| Old activity reappears during navigation | [PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) and hold logs |
| Incorrect playback bar | [PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) and State's position, duration, and speed |
| Display changes late after sending | Queue records, [DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs), and receipt logs |
| Application fails to start | [GakumasRpcStartup](../src/GakumasRpcStartup/) and [StartupRegistration.cs](../src/Shared/StartupRegistration.cs) |

### Recording in-game transitions

Dobby is included in every package for game-shutdown handling. Transition diagnostics remain disabled until explicitly enabled; no diagnostic build option is required. If using downloaded ZIPs through `-DependencyDirectory`, place `dobby.zip` alongside the Doorstop and .NET runtime ZIPs.

See [State's transition diagnostic instructions](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.md#recording-screen-transitions) for enabling and recording.

## Discord images

Idol images are in [assets/discord/small_image/](../assets/discord/small_image/). Upload them in Discord Developer Portal and use filenames without extensions as image keys. The main image key is `icon-1`.

See the [translation guide](../locales/README.md) for editing and validating translations.
