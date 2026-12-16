using GakumasGameState;
using GakumasRpcLocalization;

namespace GakumasDiscordPresence;

internal sealed class ProduceDisplayContext
{
    private sealed record Run(ProduceIdentity Identity, string? CharacterId, ProduceScenario? Scenario);

    private DateTime? gameStartedAt;
    private Run? run;
    private ProduceOutcome? outcome;
    private bool evaluationSeen;
    private GameStateReadResult? source;

    public void Observe(GameStateReadResult result, Activity? candidate)
    {
        if (result.GameStartedAt != gameStartedAt || result.GameStartedAt is null)
        {
            gameStartedAt = result.GameStartedAt;
            Reset();
        }

        if (result.Status == GameStateReadStatus.SceneUnavailable && IsLiveBoundary(source?.State))
            return;

        if (result.Status != GameStateReadStatus.Ready || result.State is not { } state)
        {
            Reset();
            return;
        }

        if (state is { SceneKind: GameSceneKind.Produce,
            Progress: { } progress } && state.Screen?.ExamReplay is null && ProduceIdentity.From(progress) is { } identity)
        {
            if (run?.Identity != identity)
                Reset();
            run = new(identity,
                UpdateKnown(run?.CharacterId, UpdateKnown(progress.CharacterId, progress.IdolCard?.CharacterId)),
                UpdateKnown(run?.Scenario, progress.Scenario));
            if (progress.Phase is ProducePhase.OpeningAdv or ProducePhase.OpeningCharacterDearnessStory or
                ProducePhase.CharacterEventOpening or ProducePhase.SelectNextStep)
            {
                outcome = null;
                evaluationSeen = false;
            }
            if (candidate?.ProduceOutcome is { } completed)
                outcome = completed;
            if (Activity.IsProduceEvaluationScreen(state.Screen))
                evaluationSeen = true;
            source = result;
            return;
        }

        if (state.SceneKind == GameSceneKind.Live)
        {
            var origin = state.Live?.Origin ?? state.Screen?.LiveReady?.Origin;
            if (origin == LiveOrigin.Produce)
            {
                var character = state.Live?.CharacterId ?? state.Screen?.LiveReady?.CharacterId;
                var scenario = state.Live?.ProduceScenario ?? state.Screen?.LiveReady?.ProduceScenario;
                if (run is not null && (Conflicts(run.CharacterId, character) || Conflicts(run.Scenario, scenario)))
                    Reset();
                source = result;
                return;
            }
            if (state.Live is null && state.Screen?.LiveReady is null && IsLiveBoundary(source?.State))
                return;
        }

        Reset();
    }

    public Activity? Describe(GameStateReadResult result, Activity? candidate)
    {
        if (IsLiveBoundary(source?.State) && (result.Status == GameStateReadStatus.SceneUnavailable ||
            result.State is { SceneKind: GameSceneKind.Live, Live: null } state && state.Screen?.LiveReady is null))
            return DescribeSource() ?? candidate;
        return result.State is { } current ? DescribeProduce(current, candidate) : candidate;
    }

    private Activity? DescribeSource()
    {
        if (source?.State is not { } state)
            return null;
        var activity = DescribeProduce(state, Activity.FromReadResult(source));
        return activity is null ? null : activity with { Playback = null };
    }

    private Activity? DescribeProduce(GameState state, Activity? candidate)
    {
        if (candidate is null || state.Progress is not { } progress || run is not { } active ||
            ProduceIdentity.From(progress) != active.Identity)
            return candidate;
        if (evaluationSeen)
            return candidate.WithProduceStep(progress, Text.Get("activity.evaluation"));
        if (outcome is { } completed && progress.StepType == (int)completed.Kind &&
            state.Screen?.Kind is GameScreenKind.ProduceBeforeLiveEvaluation or GameScreenKind.ProduceScheduleEvent)
            return candidate.WithProduceOutcome(progress, completed);
        return candidate;
    }

    private static string? UpdateKnown(string? previous, string? current) =>
        string.IsNullOrWhiteSpace(current) ? previous : current;

    private static ProduceScenario? UpdateKnown(ProduceScenario? previous, ProduceScenario? current) =>
        previous is null ? current : current is null ? previous : new(
            UpdateKnown(previous.GroupId, current.GroupId), UpdateKnown(previous.Name, current.Name),
            current.Kind ?? previous.Kind, UpdateKnown(previous.DifficultyName, current.DifficultyName));

    private static bool Conflicts(string? previous, string? current) =>
        !string.IsNullOrWhiteSpace(previous) && !string.IsNullOrWhiteSpace(current) && previous != current;

    private static bool Conflicts(ProduceScenario? previous, ProduceScenario? current) =>
        previous is not null && current is not null &&
        (Conflicts(previous.GroupId, current.GroupId) || Conflicts(previous.Name, current.Name) ||
         Conflicts(previous.DifficultyName, current.DifficultyName) ||
         previous.Kind is { } previousKind && current.Kind is { } currentKind && previousKind != currentKind);

    private static bool IsLiveBoundary(GameState? state) => state is
        { SceneKind: GameSceneKind.Live, Live.Origin: LiveOrigin.Produce } or
        { SceneKind: GameSceneKind.Live, Screen.LiveReady.Origin: LiveOrigin.Produce } or
        { SceneKind: GameSceneKind.Produce, Screen.Kind: GameScreenKind.ProduceBeforeLiveEvaluation } or
        { SceneKind: GameSceneKind.Produce, Screen.Kind: GameScreenKind.ProduceScheduleEvent,
            Progress: { StepType: (int)ProduceAction.AuditionFinal,
                Phase: ProducePhase.IdolCardEvent or ProducePhase.CharacterEventEnding } };

    private void Reset()
    {
        run = null;
        outcome = null;
        evaluationSeen = false;
        source = null;
    }
}
