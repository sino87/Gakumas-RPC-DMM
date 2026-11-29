using GakumasGameState;

namespace GakumasDiscordPresence;

internal enum PresenceHoldReason
{
    Loading,
    AuditionUnavailableForSelection,
    ScreenOpening,
    AuditionNamePending,
    AuditionCompleting,
}

internal sealed class PresenceTransition
{
    private sealed record AuditionContext(string ProduceId, string IdolCardId, ProduceAuditionKind Stage)
    {
        public bool Matches(ProduceProgress? progress) =>
            progress is not null && progress.ProduceId == ProduceId && progress.IdolCardId == IdolCardId;
    }

    private DateTime? gameStartedAt;
    private bool hasActivity;
    private AuditionContext? audition;
    public PresenceHoldReason? HoldReason { get; private set; }
    public ProduceAuditionKind? EnteredAudition => audition?.Stage;

    public bool ShouldHold(GameStateReadResult result, Activity? candidate)
    {
        HoldReason = null;
        if (result.GameStartedAt != gameStartedAt || result.GameStartedAt is null)
        {
            gameStartedAt = result.GameStartedAt;
            hasActivity = false;
            audition = null;
        }

        if (hasActivity && result.Status is GameStateReadStatus.Ready or GameStateReadStatus.Starting or GameStateReadStatus.SceneUnavailable)
        {
            var reason = result.Loading is { IsActive: true, View: "Campus.Common.SimpleLoadingView" }
                ? PresenceHoldReason.Loading
                : result.Status == GameStateReadStatus.Ready ? GetScreenHoldReason(result.State, candidate) : null;
            if (reason is { } holdReason)
            {
                HoldReason = holdReason;
                return true;
            }
        }

        hasActivity = candidate is not null;
        audition = result.Status == GameStateReadStatus.Ready && result.State is
            { SceneKind: GameSceneKind.Produce, Progress: { ProduceId: { Length: > 0 } produceId, IdolCardId: { Length: > 0 } idolCardId } } &&
            candidate?.ProduceAuditionStage is { } stage ? new(produceId, idolCardId, stage) : null;
        return false;
    }

    private PresenceHoldReason? GetScreenHoldReason(GameState? state, Activity? candidate)
    {
        if (IsScreenOpening(state))
            return PresenceHoldReason.ScreenOpening;
        if (state is not { SceneKind: GameSceneKind.Produce, Progress: { } progress, Screen: { } screen } ||
            audition is not { } previous || !previous.Matches(progress))
            return null;

        if (candidate?.ProduceCountdownStage == previous.Stage && !CanSelectAudition(state, previous.Stage))
            return PresenceHoldReason.AuditionUnavailableForSelection;

        var sameAuditionDue = progress.NextAudition is { Remaining: 0 } upcoming && upcoming.Kind == previous.Stage;
        if (candidate?.ProduceAuditionStage is null && sameAuditionDue &&
            progress.Phase is ProducePhase.SelectNextStep or ProducePhase.StepAction &&
            screen.Kind is GameScreenKind.ProduceAuditionSelection or GameScreenKind.ProduceAuditionStart or GameScreenKind.Exam)
            return PresenceHoldReason.AuditionNamePending;

        if (sameAuditionDue && progress.StepType == (int)previous.Stage && screen.Kind == GameScreenKind.ProduceScheduleEvent &&
            progress.Phase is ProducePhase.AfterStepAuditionCharacterEvent or ProducePhase.CharacterEventEnding)
            return PresenceHoldReason.AuditionCompleting;
        return null;
    }

    private static bool IsScreenOpening(GameState? state) => (state?.SceneKind, state?.Screen?.Presenter) switch
    {
        (GameSceneKind.OutGame, ScreenIds.OutGameScene or ScreenIds.HomeWindow) => true,
        (GameSceneKind.Produce or GameSceneKind.Tower or GameSceneKind.Contest or GameSceneKind.Seminar,
            ScreenIds.ProduceScene or ScreenIds.ProduceWindow) => true,
        _ => false,
    };

    private static bool CanSelectAudition(GameState? state, ProduceAuditionKind audition) => state is
        { SceneKind: GameSceneKind.Produce, Screen.Kind: GameScreenKind.ProduceActionSelection,
          Progress: { Phase: ProducePhase.SelectNextStep, ActionOptions: { } options } } &&
        options.Contains((ProduceAction)audition);
}
