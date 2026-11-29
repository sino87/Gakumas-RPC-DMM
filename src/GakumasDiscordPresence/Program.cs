using GakumasRpcLocalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using DiscordRPC;
using GakumasDiscordPresence;
using GakumasGameState;

Console.OutputEncoding = System.Text.Encoding.UTF8;

try { Text.Current = LanguageSettings.CurrentUser.Read(); }
catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

var useTray = args is [_, "--discord", _, "--tray"];
var useDiscord = useTray || args is [_, "--discord", _] or [_, "--discord", _, "--screen-title" or "--trace-produce"];
if (args is not ([_] or [_, "--state"] or [_, "--screen-title"]) && !useDiscord)
{
    Console.Error.WriteLine("Gakumas RPC DMM");
    Console.Error.WriteLine(Text.Get("rpc.usage"));
    return 2;
}

if (!File.Exists(Path.Combine(args[0], "gakumas.exe")))
{
    Console.Error.WriteLine(Text.Get("ui.gameMissing"));
    return 2;
}

var source = new GameStateReader(args[0]);
if (!useDiscord)
{
    var result = source.Read();
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    var json = args is [_, "--state"]
        ? JsonSerializer.Serialize(result, options)
        : JsonSerializer.Serialize(new
        {
            result.Status,
            Activity = args is [_, "--screen-title"] ? Activity.FromScreenTitle(result) : Activity.FromReadResult(result),
        }, options);
    Console.WriteLine(json);
    return 0;
}

if (!args[2].All(char.IsAsciiDigit) || !ulong.TryParse(args[2], out var appId) || appId == 0)
{
    Console.Error.WriteLine(Text.Get("rpc.invalidApplicationId"));
    return 2;
}

using var instance = new Mutex(initiallyOwned: false, $@"Local\GakumasRpcDmm.{appId}", out var newInstance);
if (!newInstance)
{
    Console.Error.WriteLine(Text.Get("rpc.alreadyRunning"));
    return 1;
}

using var client = new DiscordRpcClient(args[2]) { SkipIdenticalPresence = false };
var sender = new DiscordPresenceSender(client);
client.OnReady += (_, _) => Console.WriteLine(Text.Get("rpc.connected"));
client.OnError += (_, error) => Console.Error.WriteLine(Text.Format("rpc.connectionError", new { code = error.Code, message = error.Message }));
client.OnPresenceUpdate += (_, update) =>
{
    var presence = update.Presence;
    if (presence is null)
    {
        Console.WriteLine(Text.Get("rpc.cleared"));
        return;
    }

    var label = presence.State is { Length: > 0 } ? $"{presence.Details} / {presence.State}" : presence.Details;
    Console.WriteLine(Text.Format("rpc.received", new { label }));
    if (presence.Assets?.SmallImageID is { Length: > 0 } imageId)
        Console.WriteLine(Text.Format("rpc.receivedImage", new { image = imageId }));
    if (presence.Timestamps is { StartUnixMilliseconds: { } start, EndUnixMilliseconds: { } end })
        Console.WriteLine(Text.Format("rpc.receivedPlayback", new { start, end }));
    else if (presence is { Type: ActivityType.Playing, Timestamps: { StartUnixMilliseconds: { } gameStart } })
        Console.WriteLine(Text.Format("rpc.receivedStart", new { start = gameStart }));
};
client.Initialize();

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

var showScreenTitle = args is [_, "--discord", _, "--screen-title"];
var produceTrace = args is [_, "--discord", _, "--trace-produce"] ? new ProduceTransitionTrace(Console.Out) : null;
var session = new PresenceSession(source, sender.Send, showScreenTitle, produceTrace);
var watch = session.WatchAsync(cancellation.Token);
if (useTray)
{
    var tray = PresenceTray.RunAsync(session, cancellation.Token);
    await Task.WhenAny(watch, tray);
    cancellation.Cancel();
    await Task.WhenAll(watch, tray);
}
else
    await watch;

return 0;
