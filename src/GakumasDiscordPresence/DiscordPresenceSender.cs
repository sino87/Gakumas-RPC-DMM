using System.Reflection;
using DiscordRPC;

namespace GakumasDiscordPresence;

internal sealed class DiscordPresenceSender(DiscordRpcClient client)
{
    private readonly AutoResetEvent queueUpdated = GetQueueSignal(client);

    public void Send(RichPresence? presence)
    {
        client.SetPresence(presence);
        queueUpdated.Set();
    }

    private static AutoResetEvent GetQueueSignal(DiscordRpcClient client)
    {
        // DiscordRichPresence 1.6.1.70 does not signal its send loop when SetPresence enqueues an update.
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var connection = typeof(DiscordRpcClient).GetField("connection", fields)!.GetValue(client)!;
        return (AutoResetEvent)connection.GetType().GetField("queueUpdatedEvent", fields)!.GetValue(connection)!;
    }
}
