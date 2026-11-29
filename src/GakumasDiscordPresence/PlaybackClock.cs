using DiscordRPC;
using GakumasGameState;

namespace GakumasDiscordPresence;

internal sealed record PlaybackProgress(string Episode, double Position, double Duration, double Speed)
{
    public bool IsPlaybackConfirmed { get; init; }

    public static PlaybackProgress? FromStory(StoryPlayback story)
    {
        if (story.Progress is not { IsPlaying: not false, PlaybackSpeed: { } speed } progress)
            return null;

        return Create(story.StoryId, progress.PositionSeconds, progress.DurationSeconds, speed,
            isPlaybackConfirmed: progress.IsPlaying is true);
    }

    public static PlaybackProgress? FromLive(LivePlayback live) =>
        live.IsPlaybackSuspended is false ? Create(live.MusicId, live.PositionSeconds, live.DurationSeconds) : null;

    public static PlaybackProgress? FromMusic(MusicPlayerPlayback playback) =>
        playback.Status == MusicPlayerPlaybackStatus.Playing
            ? Create(playback.MusicId, playback.PositionSeconds, playback.DurationSeconds) : null;

    public static PlaybackProgress? FromMediaMovie(MediaMoviePlayback movie) =>
        movie.Status == MediaMoviePlaybackStatus.Playing
            ? Create(movie.Id ?? movie.AssetId, movie.PositionSeconds, movie.DurationSeconds) : null;

    private static PlaybackProgress? Create(string? episode, double? positionSeconds, double? durationSeconds,
        double speed = 1, bool isPlaybackConfirmed = true) =>
        !string.IsNullOrWhiteSpace(episode) && positionSeconds is { } position && durationSeconds is { } duration &&
        double.IsFinite(position) && double.IsFinite(duration) && position >= 0 && position < duration &&
        double.IsFinite(speed) && speed > 0
            ? new(episode, position, duration, speed) { IsPlaybackConfirmed = isPlaybackConfirmed } : null;
}

internal sealed class PlaybackClock
{
    private static readonly TimeSpan StalledAfter = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(1.5);

    private DateTime? gameStartedAt;
    private Timestamps? gameTimestamps;
    private PlaybackProgress? previous;
    private DateTime lastPositionChange;
    private Timestamps? timestamps;

    // Discord requires at least two characters in details.
    internal static string FormatDetails(string details) => details.Length == 1 ? details + "\u200B" : details;

    public RichPresence? CreatePresence(Activity? activity, DateTime now, DateTime? startedAt)
    {
        if (gameStartedAt != startedAt)
        {
            gameStartedAt = startedAt;
            gameTimestamps = startedAt is { } start ? new Timestamps(start) : null;
            previous = null;
        }

        var timing = UpdateTimestamps(activity?.Playback, now);
        return activity is null ? null : new RichPresence
        {
            Details = FormatDetails(activity.Details),
            State = activity.State,
            Type = activity.Type,
            Assets = new Assets
            {
                LargeImageKey = "icon-1",
                LargeImageText = "Gakumas RPC DMM",
                SmallImageKey = activity.SmallImageKey,
            },
            Timestamps = activity.Type == ActivityType.Playing ? gameTimestamps : timing,
        };
    }

    private Timestamps? UpdateTimestamps(PlaybackProgress? progress, DateTime now)
    {
        var prior = previous;
        previous = progress;
        if (progress is null)
            return timestamps = null;

        var timingChanged = prior is not null &&
            (prior.Speed != progress.Speed || prior.Duration != progress.Duration);
        if (prior is null || prior.Episode != progress.Episode)
        {
            timestamps = null;
            if (!progress.IsPlaybackConfirmed)
                return null;
        }
        else if (!timingChanged && prior.Position == progress.Position &&
            (prior.IsPlaybackConfirmed || !progress.IsPlaybackConfirmed))
        {
            if (now - lastPositionChange >= StalledAfter)
                timestamps = null;
            return timestamps;
        }

        lastPositionChange = now;
        var elapsed = progress.Position / progress.Speed;
        var remaining = (progress.Duration - progress.Position) / progress.Speed;
        if (elapsed >= (now - DateTime.UnixEpoch).TotalSeconds || remaining >= (DateTime.MaxValue - now).TotalSeconds)
            return timestamps = null;

        var start = now.AddSeconds(-elapsed);
        var end = now.AddSeconds(remaining);
        if (!timingChanged && timestamps is { Start: { } previousStart, End: { } previousEnd } && previousEnd > now &&
            (start - previousStart).Duration() <= ClockTolerance && (end - previousEnd).Duration() <= ClockTolerance)
            return timestamps;

        return timestamps = new Timestamps(start, end);
    }
}
