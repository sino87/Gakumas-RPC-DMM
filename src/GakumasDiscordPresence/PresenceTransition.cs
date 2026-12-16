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
    private sealed record AuditionContext(ProduceIdentity Identity, ProduceAuditionKind Stage, bool HasEntered);

    private DateTime? gameStartedAt;
    private bool hasActivity;
    private AuditionContext? audition;
    public PresenceHoldReason? HoldReason { get; private set; }
    public ProduceAuditionKind? EnteredAudition => audition is { HasEntered: true } entered ? entered.Stage : null;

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
        audition = ReadAuditionContext(result, candidate);
        return false;
    }

    private static AuditionContext? ReadAuditionContext(GameStateReadResult result, Activity? candidate)
    {
        if (result.Status != GameStateReadStatus.Ready || result.State is not
            { SceneKind: GameSceneKind.Produce, Progress: { } progress } || ProduceIdentity.From(progress) is not { } identity)
            return null;
        var stage = candidate?.ProduceAuditionStage ?? candidate?.ProducePendingAuditionStage;
        return stage is { } current ? new(identity, current, candidate?.ProduceAuditionStage is not null) : null;
    }

    private PresenceHoldReason? GetScreenHoldReason(GameState? state, Activity? candidate)
    {
        if (IsScreenOpening(state))
            return PresenceHoldReason.ScreenOpening;
        if (state is not { SceneKind: GameSceneKind.Produce, Progress: { } progress, Screen: { } screen } ||
            audition is not { } previous || ProduceIdentity.From(progress) != previous.Identity)
            return null;

        var sameAuditionDue = progress.NextAudition is { Remaining: 0 } upcoming && upcoming.Kind == previous.Stage;
        var isAuditionOpening = screen.Kind is GameScreenKind.ProduceAuditionSelection or GameScreenKind.ProduceAuditionStart or GameScreenKind.Exam ||
            screen.Presenter == ScreenIds.ScheduleStoryPlayerScreen && (int?)progress.CurrentAction == (int)previous.Stage;
        if (candidate?.ProduceAuditionStage is null && sameAuditionDue &&
            progress.Phase is ProducePhase.SelectNextStep or ProducePhase.StepAction && isAuditionOpening)
            return PresenceHoldReason.AuditionNamePending;

        if (!previous.HasEntered)
            return null;
        if (candidate?.ProduceCountdownStage == previous.Stage && !CanSelectAudition(state, previous.Stage))
            return PresenceHoldReason.AuditionUnavailableForSelection;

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
        (GameSceneKind.Tops, ScreenIds.ProduceScene or ScreenIds.RefineWindow or ScreenIds.ExamBattleWindow) => true,
        _ => false,
    };

    private static bool CanSelectAudition(GameState? state, ProduceAuditionKind audition) => state is
        { SceneKind: GameSceneKind.Produce, Screen.Kind: GameScreenKind.ProduceActionSelection,
          Progress: { Phase: ProducePhase.SelectNextStep, ActionOptions: { } options } } &&
        options.Contains((ProduceAction)audition);
}
