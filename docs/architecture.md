# Gakumas RPC DMM architecture

English | [日本語](architecture.ja.md)

Gakumas RPC DMM uses information read by Gakumas State to show gameplay status through Discord Rich Presence. It derives text, images, and playback timestamps from the current screen and game progress, then sends them to the Discord desktop app.

This document explains how RPC turns read results into activity and updates Discord. See [Building and releasing](maintenance.md) for build and distribution instructions, and the [translation guide](../locales/README.md) for editing display text.

## Responsibilities of State and RPC

```mermaid
flowchart LR
    Source["In-game Probe<br/>Writes probe-result.json"]
    subgraph RPC[RPC process]
        direction TB
        Reader["Read game state<br/>GameStateReader"]
        Display["Build activity<br/>Decide whether to defer updates"]
        Send["Set timestamps and images<br/>Send changes"]
        Reader --> Display --> Send
    end
    Source --> RPC --> Discord[Discord desktop app]
```

State reads in-game objects and writes their data to JSON. It also provides a library for external applications to read that JSON as C# data. RPC uses the library to decide what Discord should display and when to update it.

State is included as the `Gakumas-State/` submodule. RPC records the State repository URL in [`.gitmodules`](../.gitmodules) and the selected commit in its Git index and commits. [`GakumasDiscordPresence.csproj`](../src/GakumasDiscordPresence/GakumasDiscordPresence.csproj) references the submodule's `GakumasGameState` through a `ProjectReference`. The build script also uses this submodule for the Probe and shared installation code, and records its commit in the package manifest.

RPC bundles the Probe, the reader DLL that runs inside the game, and Unity Doorstop, which loads it. The State CLI or TUI does not need to run for RPC to work. If both products are installed for the same game, they share the Probe. [State's architecture](https://github.com/sino87/Gakumas-State/blob/main/docs/architecture.md) explains game-state acquisition and shared-file management.

## Projects and startup

| Project | Role |
| --- | --- |
| [`GakumasDiscordPresence`](../src/GakumasDiscordPresence/) | Main application that watches game state and updates Discord; also contains the tray UI |
| [`GakumasRpcStartup`](../src/GakumasRpcStartup/) | Launcher that locates the installation and starts the main application in the background |
| [`GakumasRpcSetup`](../src/GakumasRpcSetup/) | Calls State's shared installation logic and registers shortcuts and startup behavior |
| [`GakumasRpcLocalization`](../src/GakumasRpcLocalization/) | Manages Discord and application text and language settings |

### Setup and launcher

Setup uses State's `Installation` to install the main application, Probe, and loader. RPC-specific logic in [`SetupInstallation.cs`](../src/GakumasRpcSetup/SetupInstallation.cs) updates the Start menu shortcut. On first installation, startup is enabled by default. Setup starts the main application after installation completes.

Startup registration is stored in the current user's registry under `Software\Microsoft\Windows\CurrentVersion\Run`. [`StartupRegistration.cs`](../src/Shared/StartupRegistration.cs) checks that an existing entry points to this launcher before updating or removing it. If the user disables startup, application updates preserve that setting.

[`GakumasRpcStartup/Program.cs`](../src/GakumasRpcStartup/Program.cs) derives the game directory from the launcher's own location. If it can acquire the same lock used by installation, it starts the main application through [`RpcProcess.cs`](../src/GakumasRpcStartup/RpcProcess.cs), passing the game directory, Discord Application ID, and `--tray`.

### Main application

[`GakumasDiscordPresence/Program.cs`](../src/GakumasDiscordPresence/Program.cs) loads language settings and arguments, then checks that the specified directory contains `gakumas.exe`. When connecting to Discord, it uses a named Mutex to prevent duplicate instances with the same Application ID. It then initializes `DiscordRpcClient`, the sender, and `PresenceSession`.

State monitoring through `PresenceSession` runs alongside the tray UI. The tray UI runs on a Windows Forms STA thread. When either component exits, it requests cancellation of the other and waits for both to finish.

## Building activity from read results

[`Activity.cs`](../src/GakumasDiscordPresence/Activity.cs) takes a `GameStateReadResult` and builds an `Activity` describing what Discord should display. `PresenceSession`, described below, decides whether to send it.

| `Activity` value | Purpose |
| --- | --- |
| `Details` | Primary text, such as activity type, scenario name, or song title |
| `State` | Additional text, such as character name, episode, or audition name |
| `Type` | `Playing` for gameplay, `Watching` for video, or `Listening` for music |
| `SmallImageKey` | Registered character image key |
| `Playback` | Playback target ID, position, duration, and speed |
| `ProduceAuditionStage` / `ProduceCountdownStage` | Audition stages used to decide whether an update is appropriate during a screen transition |

For a `Ready` result, activity selection checks replays, produce lives, music, videos, commu, menus and navigation paths, and the current scene in order. For example, ordinary auditions and replays use the same Presenter, but ranking replays prioritize ranking information. Lives during produce retain the scenario name.

During produce, `Details` contains the scenario name and difficulty, while `State` contains the character name and progress. Depending on progress, it shows the interval, H.I.F. audition results, evaluation, audition completion, audition name, or time remaining until the next audition. Preparation screens use the scenario information read from that screen.

### When information is unavailable

In normal mode, activity depends on the read status:

| Read result | Activity |
| --- | --- |
| `Ready` | Build activity from the available data; if details are unknown, show only that the game is being played |
| `SceneUnavailable` | Show only that the game is being played |
| `Starting` / `ProbeUnavailable` / `Stale` / `ReadFailed` | Show only that the game is being played if its start time is available |
| `NotRunning` / `ProcessUnavailable` | Return `null` and clear Discord activity |

During screen transitions, RPC may retain the previous activity instead of sending this result immediately. The conditions for deferring updates are described below.

With `--screen-title`, the acquired `ForegroundTitle` is used directly as display text. This mode does not generate normal activity or defer updates during screen transitions.

### Text and images

Text read from the game is trimmed and has `nobr` and `size` tags removed before use. Long strings are truncated to at most 128 UTF-16 code units without splitting surrogate pairs. Multiple values in `State` are joined with the separator defined by `activity.stateParts` in the locale dictionary.

For single-character display text, `FormatDetails()` appends a zero-width space before sending.

If the character ID is in the image mapping and a name is available, the image key is `small_image-<character-ID>`. The large image uses `icon-1`. Character images are in [`assets/discord/small_image/`](../assets/discord/small_image/). See [Discord images](maintenance.md#discord-images) for registration keys.

## Retaining activity during screen transitions

Screen names or progress may briefly become unavailable while screens change. [`PresenceTransition.cs`](../src/GakumasDiscordPresence/PresenceTransition.cs) defers updates when previous activity exists and one of the following conditions applies. If the game's start time changes, it resets the recorded activity state and audition information.

| Reason for deferring | Condition |
| --- | --- |
| `Loading` | `SimpleLoadingView` is visible |
| `ScreenOpening` | The acquired Presenter belongs to a scene or window, and the individual screen is not yet identifiable |
| `AuditionUnavailableForSelection` | The next activity would show the countdown to the previously displayed audition, but the screen, progress stage, and choices needed to select it are not all available |
| `AuditionNamePending` | Screens are changing on the day of the same audition, and the information needed to display its name is not yet available |
| `AuditionCompleting` | A post-audition event is in progress, while progress data still refers to the same audition |

Audition-related checks also require `ProduceId` and `IdolCardId` to match the previous result. This prevents audition information from a previous produce run from being reused in a new run.

While an update is deferred, both Discord activity and `lastResult` remain unchanged. There is no time limit: updates resume when the next read result no longer meets the conditions. A `Stale` or `ReadFailed` result also ends the hold and switches to activity appropriate for that status.

## Elapsed time and playback time

[`PlaybackClock.cs`](../src/GakumasDiscordPresence/PlaybackClock.cs) calculates elapsed time since game startup and playback time for videos and music.

For `Playing`, the start timestamp is the game's start time. For lives, Hatsuboshi Commu, and media videos shown as `Watching`, or the music player shown as `Listening`, start and end timestamps are calculated from playback position:

```text
Start time = Current time − Playback position / Playback speed
End time = Current time + (Duration − Playback position) / Playback speed
```

This requires a playback target ID and valid numeric position, duration, and speed. Position must be at least zero and less than the duration; speed must be positive, and values such as infinity are rejected. Target-specific playback and stopped states are also checked. Playback timestamps are omitted if these conditions are not met.

If the same target's playback position remains unchanged for at least 2.5 seconds, playback timestamps are removed. If recalculated start and end timestamps each differ from their previous values by no more than 1.5 seconds, and speed and duration are unchanged, the previous timestamps are reused. This avoids repeated display updates caused by small differences in when information is read.

Timestamps are updated when the target, speed, or duration changes, or when seeking or other changes cause a larger difference. Recorded timestamps are also updated when the game restarts.

## Monitoring, pausing, and sending

Each time [`PresenceSession.cs`](../src/GakumasDiscordPresence/PresenceSession.cs) receives a result from `GameStateReader.WatchAsync()`, it:

1. Builds an `Activity`.
2. In normal mode, asks `PresenceTransition` whether to defer the update.
3. Uses `PlaybackClock` to create a `RichPresence` with timestamps and images.
4. Compares text, type, timestamps, and character image key with the last sent values.
5. Sends the activity if it changed.

State rereads once per second as well as on file changes, so it may return the same result. `PresenceSession` compares against the last sent activity and skips unchanged results. If an existing activity changes to a `null` `RichPresence`, it clears Discord activity.

Pausing from the tray clears Discord activity. Game-state monitoring continues while paused, but results are not displayed. On resume, recorded playback timestamps and transition information are reset, and the current game state is read again.

Pausing or resuming can occur while a read result is pending. `PresenceSession` increments a generation number on each pause or resume and does not display results from an older generation. When monitoring ends, it also clears any remaining Discord activity.

### Discord send queue

RPC sends through the `DiscordRichPresence` library. After calling `SetPresence()`, [`DiscordPresenceSender.cs`](../src/GakumasDiscordPresence/DiscordPresenceSender.cs) signals the library's internal `queueUpdatedEvent` to wake the waiting sender.

The current version is `DiscordRichPresence 1.6.1.70`. RPC uses reflection to access the private `connection` and `queueUpdatedEvent` fields. After updating the library, run [`ValidateDiscordSender.ps1`](../tools/ValidateDiscordSender.ps1) to confirm that these fields remain accessible and the sender can be woken. The distribution build script also runs this check.

Calling the sender from `PresenceSession` places activity in the library's send queue. Use the `OnPresenceUpdate` log to confirm whether Discord actually received it.

## Language settings

[`LocaleCatalog.cs`](../src/GakumasRpcLocalization/LocaleCatalog.cs) loads locale dictionaries embedded in the assembly from `locales/activity/` and `locales/app/`. `activity/` contains fixed Discord activity text, while `app/` contains tray and setup text. If a directory lacks the selected language, that directory's English dictionary is used.

On first launch, RPC checks the OS UI culture, then its parent cultures, for a supported dictionary. Simplified Chinese `zh-Hans` uses the `zh-CN` dictionary. If no supported dictionary is found, it uses English. The selected language is saved in `%LOCALAPPDATA%\Gakumas RPC DMM\settings.json`.

[`Locale.cs`](../src/GakumasRpcLocalization/Locale.cs) uses SmartFormat for placeholders such as `{name}` and plural forms. Formatting follows the culture of the dictionary being used. Names, headings, and credits read from the game are displayed without translation through the dictionaries.

Changing language from the tray rebuilds the text from the read result used for the current activity, then sends it with the same images and timestamps. If paused or no activity is displayed, the selected language is used on the next activity update.

## Investigating and fixing issues

The main application can output read results or activity without connecting to Discord. Run these commands from the directory containing `GakumasDiscordPresence.exe`:

```powershell
.\GakumasDiscordPresence.exe '<game-install-directory>' --state
.\GakumasDiscordPresence.exe '<game-install-directory>'
.\GakumasDiscordPresence.exe '<game-install-directory>' --screen-title
```

`--state` outputs State's read result. With only the game directory argument, the application outputs normal activity. With `--screen-title`, it outputs the foreground screen heading. Each mode reads once; it does not apply the update holds used during continuous monitoring or send to Discord.

To investigate why activity was updated or held during produce, add `--trace-produce` when connecting to Discord:

```powershell
.\GakumasDiscordPresence.exe '<game-install-directory>' --discord '<Application ID>' --trace-produce
```

[`ProduceTransitionTrace.cs`](../src/GakumasDiscordPresence/ProduceTransitionTrace.cs) records produce progress, generated activity, the reason for any hold, and the outcome as JSON. Outcomes are `Held`, `Unchanged`, or `Queued`. It records only during produce and when leaving produce, and skips content identical to the previous entry.

| Issue | Where to look and how to verify |
| --- | --- |
| Missing data or incorrect screen type | Compare `--state` output with the actual screen; inspect State's Probe, public models, and screen classification |
| Incorrect display fields or priority | Inspect `Activity.cs`; run with only the game directory argument and compare activity output with the actual screen |
| Activity reverts or flickers during transitions | Inspect `PresenceTransition.cs`; during produce, use `--trace-produce` to check why updates were held as screens changed |
| Incorrect playback time | Inspect `PlaybackClock.cs`; compare position, duration, and playback state from `--state` with start and end timestamps in Discord's receipt logs |
| Unnatural fixed text in English or another language | Edit `locales/activity/` and validate dictionaries with the command in the [translation guide](../locales/README.md); switch languages from the tray and check the display |
| Delay between sending and the display changing | Check the trace's send records, `DiscordPresenceSender`, and Discord's receipt logs in order |
| Startup or launch after an update fails | Inspect `GakumasRpcStartup` and `StartupRegistration`; verify launch from the Start menu after updating, and automatic launch at the next Windows sign-in |

Changes affecting the Probe or reader-data compatibility must be handled in both State and RPC, building both from the same State commit. See [Building and releasing](maintenance.md) for distribution steps and image registration.
