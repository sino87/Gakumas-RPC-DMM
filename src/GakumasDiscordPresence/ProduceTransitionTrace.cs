using System.Text.Json;
using System.Text.Json.Serialization;
using GakumasGameState;

namespace GakumasDiscordPresence;

internal enum PresenceDecision
{
    Held,
    Unchanged,
    Queued,
}

internal sealed class ProduceTransitionTrace(TextWriter writer)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private string? previousSample;
    private bool wasProducing;

    public void Write(GameStateReadResult result, Activity? candidate, PresenceTransition transition, PresenceDecision decision)
    {
        var state = result.State;
        var isProducing = state?.SceneKind == GameSceneKind.Produce;
        if (!isProducing && !wasProducing)
            return;

        wasProducing = isProducing;
        var screen = state?.Screen;
        var progress = state?.Progress;
        var sample = JsonSerializer.SerializeToElement(new
        {
            result.Status,
            SceneKind = state?.SceneKind,
            Screen = screen?.Presenter,
            ScreenKind = screen?.Kind,
            Overlay = screen?.Overlay?.Id,
            Phase = progress?.Phase,
            ProduceId = progress?.ProduceId,
            IdolCardId = progress?.IdolCardId,
            StepType = progress?.StepType,
            StepNumber = progress?.StepNumber,
            ActionOptions = progress?.ActionOptions,
            AuditionName = progress?.AuditionName,
            PreviousAuditionName = progress?.PreviousAuditionName,
            NextAudition = progress?.NextAudition,
            ClearedProduceAudition = state?.ClearedProduceAudition,
            IsWin = screen?.AuditionResult?.IsWin,
            result.Loading,
            CandidateState = isProducing ? candidate?.State : null,
            ProduceAuditionStage = candidate?.ProduceAuditionStage,
            ProduceCountdownStage = candidate?.ProduceCountdownStage,
            transition.EnteredAudition,
            transition.HoldReason,
            Decision = decision,
        }, JsonOptions);
        var sampleText = sample.GetRawText();
        if (sampleText == previousSample)
            return;

        writer.WriteLine(JsonSerializer.Serialize(new { Trace = "produceTransition", At = DateTimeOffset.UtcNow, Sample = sample }, JsonOptions));
        previousSample = sampleText;
    }
}
