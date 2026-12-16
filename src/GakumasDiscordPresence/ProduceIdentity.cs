using GakumasGameState;

namespace GakumasDiscordPresence;

internal readonly record struct ProduceIdentity(string ProduceId, string IdolCardId)
{
    public static ProduceIdentity? From(ProduceProgress? progress) => progress is
        { ProduceId.Length: > 0, IdolCardId.Length: > 0 }
        ? new(progress.ProduceId, progress.IdolCardId) : null;
}
