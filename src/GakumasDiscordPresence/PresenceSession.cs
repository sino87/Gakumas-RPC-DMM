using GakumasRpcLocalization;
using DiscordRPC;
using GakumasGameState;

namespace GakumasDiscordPresence;

internal sealed class PresenceSession(
    GameStateReader source, Action<RichPresence?> send, bool showScreenTitle, ProduceTransitionTrace? trace)
{
    private readonly object sync = new();
    private PlaybackClock playbackClock = new();
    private PresenceTransition transition = new();
    private ProduceDisplayContext produceDisplay = new();
    private GameStateReadStatus? lastStatus;
    private RichPresence? lastPresence;
    private GameStateReadResult? lastResult;
    private bool paused;
    private bool finished;
    private int generation;

    public void SetLanguage(Locale locale)
    {
        lock (sync)
        {
            Text.Current = locale;
            if (finished || paused || lastResult is null || lastPresence is null)
                return;
            var activity = showScreenTitle ? Activity.FromScreenTitle(lastResult) : Activity.FromReadResult(lastResult);
            if (!showScreenTitle)
                activity = produceDisplay.Describe(lastResult, activity);
            if (activity is null)
                return;
            var presence = new RichPresence
            {
                Details = PlaybackClock.FormatDetails(activity.Details),
                State = activity.State,
                Type = lastPresence.Type,
                Assets = lastPresence.Assets,
                Timestamps = lastPresence.Timestamps,
            };
            send(presence);
            lastPresence = presence;
        }
    }

    public void SetPaused(bool value)
    {
        lock (sync)
        {
            if (finished || value == paused)
                return;

            paused = value;
            Interlocked.Increment(ref generation);
            if (paused)
            {
                send(null);
                lastPresence = null;
                return;
            }

            playbackClock = new();
            transition = new();
            produceDisplay = new();
            Apply(source.Read());
        }
    }

    public async Task WatchAsync(CancellationToken cancellationToken)
    {
        await using var updates = source.WatchAsync(cancellationToken).GetAsyncEnumerator();
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var observation = Volatile.Read(ref generation);
                if (!await updates.MoveNextAsync().ConfigureAwait(false))
                    break;

                lock (sync)
                {
                    if (!paused && observation == generation && !cancellationToken.IsCancellationRequested)
                        Apply(updates.Current);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            lock (sync)
            {
                finished = true;
                if (lastPresence is not null)
                    send(null);
            }
        }
    }

    private void Apply(GameStateReadResult result)
    {
        if (result.Status != lastStatus)
        {
            Console.WriteLine(DescribeStatus(result.Status));
            lastStatus = result.Status;
        }

        var activity = showScreenTitle ? Activity.FromScreenTitle(result) : Activity.FromReadResult(result);
        if (!showScreenTitle && transition.ShouldHold(result, activity))
        {
            trace?.Write(result, activity, transition, PresenceDecision.Held);
            return;
        }

        if (!showScreenTitle)
        {
            produceDisplay.Observe(result, activity);
            activity = produceDisplay.Describe(result, activity);
        }
        lastResult = result;
        var presence = playbackClock.CreatePresence(activity, DateTime.UtcNow, result.GameStartedAt);
        if (presence?.Details == lastPresence?.Details && presence?.State == lastPresence?.State &&
            presence?.Type == lastPresence?.Type && presence?.Timestamps == lastPresence?.Timestamps &&
            presence?.Assets?.SmallImageKey == lastPresence?.Assets?.SmallImageKey)
        {
            trace?.Write(result, activity, transition, PresenceDecision.Unchanged);
            return;
        }

        send(presence);
        trace?.Write(result, activity, transition, PresenceDecision.Queued);
        lastPresence = presence;
    }

    private static string DescribeStatus(GameStateReadStatus status) => status switch
    {
        GameStateReadStatus.NotRunning => Text.Get("status.notRunning"),
        GameStateReadStatus.Starting => Text.Get("status.starting"),
        GameStateReadStatus.Ready => Text.Get("status.ready"),
        GameStateReadStatus.SceneUnavailable => Text.Get("status.sceneUnavailable"),
        GameStateReadStatus.ProbeUnavailable => Text.Get("status.probeUnavailable"),
        GameStateReadStatus.Stale => Text.Get("status.stale"),
        GameStateReadStatus.ReadFailed => Text.Get("status.readFailed"),
        GameStateReadStatus.ProcessUnavailable => Text.Get("status.processUnavailable"),
        _ => status.ToString(),
    };
}
