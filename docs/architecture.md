# Gakumas RPC DMM architecture

English | [日本語](architecture.ja.md)

Gakumas RPC DMM turns the game state supplied by Gakumas State into Discord activity. State handles data acquisition inside the game, while RPC chooses and sends the text, images, and timestamps.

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

[PresenceSession.cs](../src/GakumasDiscordPresence/PresenceSession.cs) coordinates this flow. New results from State only trigger a Discord update if the text, activity type, timestamps, or idol image has changed.

RPC references State through the `Gakumas-State/` submodule and bundles the required reader DLL and loader. If State is also installed separately, the two products share the in-game reader. See [State's architecture](https://github.com/sino87/Gakumas-State/blob/main/docs/architecture.md) for acquisition details.

## Choosing display content

[Activity.cs](../src/GakumasDiscordPresence/Activity.cs) builds the display using the current screen, where it was opened from, and the playback state.

| Value | Discord display |
| --- | --- |
| `Details` | First line: feature, scenario, song title, or similar text |
| `State` | Second line: idol, episode, or progress; omitted where unnecessary |
| `Type` | `Playing` for gameplay, `Watching` for video, `Listening` for music |
| `SmallImageKey` | Idol image at the corner of the main image |

Modals and child screens within a feature inherit that feature's display rules. Entering another feature or starting commu, music, or live playback switches to that destination's rules.

For example, a replay opened from rankings uses the ranking display, while live playback after a produce run retains the scenario and difficulty. Since the same playback screen can serve different purposes, RPC considers both the screen type and where it was opened from.

### Unavailable data

When detailed information is unavailable, RPC shows the generic playing activity. It clears activity if the game's start time is also unavailable or the game has exited.

| State read status | RPC behavior |
| --- | --- |
| `Ready` | Build activity from available data |
| `SceneUnavailable` | Retain context during a known produce/live transition; otherwise show generic playing activity |
| `Starting` / `ProbeUnavailable` / `Stale` / `ReadFailed` | Show generic playing activity if the game start time is known |
| `NotRunning` / `ProcessUnavailable` | Clear activity |

### Text and images

RPC uses the game's displayed names, headings, song titles, and credits, preserving whitespace within names. Before sending, it removes `nobr` and `size` tags, replaces the game's literal `\n` line-break markers with spaces, and trims outer whitespace. Text is limited to 128 UTF-16 code units without splitting surrogate pairs; single-character `Details` receives a zero-width space to meet Discord's minimum length.

Idol images use a registered `small_image-<ID>` key for the acquired ID. IDs are not inferred from names. The main image key is `icon-1`. See [Discord images](maintenance.md#discord-images) for registration.

## Avoiding flicker during transitions

Screen and progress data may briefly be unavailable while the game changes screens. [PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) uses loading state, screens, and audition stages to identify these transitions and retain the previous activity in the following cases:

- Loading is active, or the individual screen has not opened yet.
- Old audition-day or countdown data reappears while the audition name is pending or a post-audition event is running.

Audition context is retained only for matching produce and idol-card IDs. A new produce run or game restart resets it.

[ProduceDisplayContext.cs](../src/GakumasDiscordPresence/ProduceDisplayContext.cs) retains audition results during post-audition dialogue and switches to produce evaluation when the evaluation screen opens.

Updates resume as soon as the transition conditions clear, with no fixed waiting period. A read failure such as `Stale` or `ReadFailed` ends the hold and switches to the activity appropriate to that status.

## Elapsed play time and playback bars

[PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) treats normal play time separately from video and music playback.

The game clock uses the game's start time, so screen and text changes do not reset elapsed time. Playback bars instead use position, duration, and speed to calculate start and end timestamps:

```text
Start time = Current time − Playback position / Playback speed
End time = Current time + (Duration − Playback position) / Playback speed
```

With a playback target ID and valid data, the first update already includes these timestamps. Valid data requires finite position, duration, and speed values, with position at least zero and less than duration, and speed greater than zero. Playback timestamps are omitted while playback is stopped or data is missing.

Timestamps are also removed if the position stays unchanged for at least 2.5 seconds. To avoid updates caused by small timing differences between reads, RPC reuses the previous timestamps when speed and duration are unchanged and each recalculated timestamp differs by at most 1.5 seconds. A different track or video, a change in speed or duration, or a larger seek causes the timestamps to be recalculated.

## Sending and tray controls

RPC uses DiscordRichPresence, and [DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs) notifies the library as soon as an update is queued. This avoids waiting for the sender's next scheduled wake-up.

Because this notification relies on private library fields, it needs to be validated when the dependency is updated. [Sender validation](maintenance.md#validating-the-sender) is also part of every distribution build.

The tray's pause control clears Discord activity while leaving game-state acquisition running. On resume, RPC reads the latest state and distinguishes results from before and after the pause, preventing a delayed result from restoring old activity.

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

Fixed Discord text is kept in `locales/activity/`, separate from tray, setup, and other application text in `locales/app/`. If either directory lacks the selected language, that part uses English. Headings, names, and credits read from the game keep their original text.

The initial language follows the Windows display language, defaulting to English when unsupported. `zh-Hans` uses the `zh-CN` dictionary. Settings are stored in `%LOCALAPPDATA%\Gakumas RPC DMM\settings.json`.

Changing language from the tray rebuilds the text while keeping images and timestamps. See the [translation guide](../locales/README.md) for editing and validation.
