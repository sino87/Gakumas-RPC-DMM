# Gakumas RPC DMM architecture

English | [日本語](architecture.ja.md)

Gakumas RPC DMM builds Discord activity from data supplied by Gakumas State. State acquires game data; RPC chooses and sends text, images, and timestamps.

See the [README](../README.md) for installation and the [development and maintenance guide](maintenance.md) for building and diagnostics.

## Data flow

```mermaid
flowchart TB
    State["State reader DLL<br/>Writes JSON inside the game"] --> Reader["GameStateReader<br/>Reads current state"]
    Reader --> Activity["Activity<br/>Chooses display content"]
    Activity --> Transition["PresenceTransition<br/>Checks screen transitions"]
    Transition --> Clock["PlaybackClock<br/>Adds images and timestamps"]
    Clock --> Sender["Send changes to Discord"]
```

[PresenceSession.cs](../src/GakumasDiscordPresence/PresenceSession.cs) manages this flow. Even if State returns another result, RPC sends nothing unless the text, activity type, timestamps, or idol image changes.

State is referenced through the `Gakumas-State/` submodule. RPC bundles the required reader DLL and loader. When State is installed separately, both products share the in-game reader. See [State's architecture](https://github.com/sino87/Gakumas-State/blob/main/docs/architecture.md) for acquisition details.

## Choosing display content

[Activity.cs](../src/GakumasDiscordPresence/Activity.cs) builds activity from the current screen, its origin, and playback state.

| Value | Discord display |
| --- | --- |
| `Details` | First line: feature, scenario, song title, or similar text |
| `State` | Second line: idol, episode, or progress; omitted where unnecessary |
| `Type` | `Playing` for gameplay, `Watching` for video, `Listening` for music |
| `SmallImageKey` | Idol image at the corner of the main image |

Modals and child screens within a feature inherit that feature's display rules. Entering another feature or starting commu, music, or live playback switches to that destination's rules.

For example, a replay opened from rankings uses the ranking display. A live after produce retains the scenario and difficulty. The playback screen alone cannot determine the activity because its origin matters.

### Unavailable data

When detailed information is unavailable, RPC shows the generic playing activity. It clears activity if the game's start time is also unavailable or the game has exited.

| State read status | RPC behavior |
| --- | --- |
| `Ready` | Build activity from available data |
| `SceneUnavailable` | Show generic playing activity |
| `Starting` / `ProbeUnavailable` / `Stale` / `ReadFailed` | Show generic playing activity if the game start time is known |
| `NotRunning` / `ProcessUnavailable` | Clear activity |

### Text and images

Names, headings, song titles, and credits use the game's displayed text. Before sending, RPC removes `nobr` and `size` tags, trims outer whitespace, and truncates to 128 UTF-16 code units without splitting surrogate pairs. Whitespace within names is preserved. Single-character `Details` receives a zero-width space to meet Discord's minimum length.

Idol images use a registered `small_image-<ID>` key for the acquired ID. IDs are not inferred from names. The main image key is `icon-1`. See [Discord images](maintenance.md#discord-images) for registration.

## Avoiding flicker during transitions

Screen or progress data can briefly become unavailable during navigation. [PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) checks loading state, screens, and audition stages, retaining previous activity during these transitions:

- Loading is active, or the individual screen has not opened yet.
- Old audition-day or countdown data reappears while the audition name is pending or a post-audition event is running.

Audition context is retained only for matching produce and idol-card IDs. A new produce run or game restart resets it.

There is no fixed waiting period. Updates resume when the transition conditions clear. Read failures such as `Stale` or `ReadFailed` end the hold and use the activity appropriate to that status.

## Elapsed play time and playback bars

[PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) treats normal play time separately from video and music playback.

Normal gameplay uses the game's start time, so changing screens or display text does not reset elapsed time. Video and music use position, duration, and speed to calculate start and end timestamps:

```text
Start time = Current time − Playback position / Playback speed
End time = Current time + (Duration − Playback position) / Playback speed
```

When the playback target ID and valid playback data are available, timestamps are included in the first update. Position, duration, and speed must be finite; position must be at least zero and less than duration, and speed must be positive. Stopped playback or missing data omits playback timestamps.

Timestamps are also removed if position remains unchanged for at least 2.5 seconds. With unchanged speed and duration, previous timestamps are reused if both recalculated values differ by at most 1.5 seconds. This avoids updates caused by small timing differences between reads. A different track or video, changed speed or duration, or a larger seek requires recalculation.

## Sending and tray controls

RPC uses DiscordRichPresence. [DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs) signals the sender immediately after queuing an update, avoiding a delay until its next scheduled wake-up.

This notification accesses private library fields, so dependency updates require validation. [Sender validation](maintenance.md#validating-the-sender) also runs during distribution builds.

Pausing Discord activity from the tray clears the activity while game-state acquisition continues. Resuming reads the latest state. Results are distinguished across pause/resume changes so a delayed result cannot restore activity from before the pause.

Monitoring and the tray UI run concurrently. Exiting the application ends both and clears Discord activity.

## Startup and installation

| Project | Role |
| --- | --- |
| [GakumasDiscordPresence](../src/GakumasDiscordPresence/) | State monitoring, Discord updates, and tray UI |
| [GakumasRpcStartup](../src/GakumasRpcStartup/) | Launcher for the installed RPC application |
| [GakumasRpcSetup](../src/GakumasRpcSetup/) | Installation, shortcuts, and startup registration |
| [GakumasRpcLocalization](../src/GakumasRpcLocalization/) | Translations and language settings |

Setup uses State's shared installation code and launches RPC when finished. The Start menu and Windows startup entries point to the launcher. Startup is enabled on first installation; updates preserve the user's choice to disable it.

The launcher derives the game directory from its own location. The RPC application prevents duplicate instances using the same Discord Application ID.

## Language settings

`locales/activity/` contains fixed Discord text; `locales/app/` contains tray, setup, and other application text. Each directory uses English if it lacks the selected language. Headings, names, and credits acquired from the game are not translated through these dictionaries.

The initial language follows the Windows display language, defaulting to English when unsupported. `zh-Hans` uses the `zh-CN` dictionary. Settings are stored in `%LOCALAPPDATA%\Gakumas RPC DMM\settings.json`.

Changing language from the tray rebuilds the text while keeping images and timestamps. See the [translation guide](../locales/README.md) for editing and validation.
