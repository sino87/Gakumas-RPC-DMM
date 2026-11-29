#requires -Version 7.6
param([Parameter(Mandatory)][string]$BridgeDirectory)

$ErrorActionPreference = 'Stop'
foreach ($name in 'Newtonsoft.Json.dll', 'DiscordRPC.dll', 'GakumasDiscordPresence.dll') {
    $stream = [IO.MemoryStream]::new([IO.File]::ReadAllBytes((Join-Path $BridgeDirectory $name)))
    try { $assembly = [Runtime.Loader.AssemblyLoadContext]::Default.LoadFromStream($stream) }
    finally { $stream.Dispose() }
}
$senderType = $assembly.GetType('GakumasDiscordPresence.DiscordPresenceSender', $true)
$constructor = $senderType.GetConstructors()[0]
$send = $senderType.GetMethod('Send')
$fields = [Reflection.BindingFlags]'Instance, NonPublic'
$connectionField = [DiscordRPC.DiscordRpcClient].GetField('connection', $fields)

$references = @((Join-Path $BridgeDirectory 'DiscordRPC.dll')) + @(
    'netstandard.dll', 'System.Runtime.dll', 'System.Threading.dll' | ForEach-Object { Join-Path $PSHOME "ref\$_" })
# Add-Type treats the .NET 9-to-10 reference-unification warning as an error.
Add-Type -ReferencedAssemblies $references -CompilerOptions '/nowarn:1701' -TypeDefinition @'
using System.Threading;
using DiscordRPC.IO;
using DiscordRPC.Logging;

public sealed class OfflineDiscordPipe : INamedPipeClient
{
    public ILogger Logger { get; set; }
    public bool IsConnected => false;
    public int ConnectedPipe => -1;
    public int Attempts;
    public bool Connect(int pipe) { Interlocked.Increment(ref Attempts); return false; }
    public bool ReadFrame(out PipeFrame frame) { frame = default; return false; }
    public bool WriteFrame(PipeFrame frame) => false;
    public void Close() { }
    public void Dispose() { }
}
'@
$offlinePipe = [OfflineDiscordPipe]::new()
$initializationClient = [DiscordRPC.DiscordRpcClient]::new('1493398919126974484', -1, $null, $true, $offlinePipe)
try {
    if (!$initializationClient.Initialize() -or !$initializationClient.IsInitialized -or
        ![Threading.SpinWait]::SpinUntil([Func[bool]] { $offlinePipe.Attempts -gt 0 }, 2000)) {
        throw '新しいクライアントの初回初期化に失敗しました。'
    }
    'OK Discordへの接続ができない場合も初回初期化は成功し、接続処理は別に開始される'
}
finally { $initializationClient.Dispose() }

$client = [DiscordRPC.DiscordRpcClient]::new('1493398919126974484')
try {
    $client.SkipIdenticalPresence = $false
    $connection = $connectionField.GetValue($client)
    $signalField = $connection.GetType().GetField('queueUpdatedEvent', $fields)
    $signal = $signalField.GetValue($connection)
    $queue = $connection.GetType().GetField('_rtqueue', $fields).GetValue($connection)
    $sender = $constructor.Invoke(@($client))
    $presence = [DiscordRPC.RichPresence]::new()
    $presence.Details = 'ホーム'
    $presence.State = 'テスト'
    $presence.Timestamps = [DiscordRPC.Timestamps]::new([DateTime]::UtcNow.AddMinutes(-5))
    $presence.Assets = [DiscordRPC.Assets]::new()
    $presence.Assets.LargeImageKey = 'icon-1'
    $presence.Assets.SmallImageKey = 'small_image-hski'
    foreach ($next in @($presence, $null, $presence)) {
        $null = $signal.Reset()
        $before = $queue.Count
        $null = $send.Invoke($sender, @($next))
        if (!$signal.WaitOne(0) -or $queue.Count -ne $before + 1) {
            throw '表示・解除・再開の更新でキューへの追加と即時通知が行われませんでした。'
        }
        $queued = $queue.ToArray()[-1].Presence
        if ($null -eq $next) {
            if ($null -ne $queued -or $null -ne $client.CurrentPresence) { throw '解除後も表示内容が残りました。' }
        }
        elseif ($queued.Details -cne $presence.Details -or $queued.State -cne $presence.State -or
            $queued.Timestamps.StartUnixMilliseconds -ne $presence.Timestamps.StartUnixMilliseconds -or
            $queued.Assets.SmallImageKey -cne $presence.Assets.SmallImageKey) {
            throw '送信キューの文字・時刻・画像が変わりました。'
        }
    }
    'OK 実際のDiscord RPCライブラリで、表示・解除・再開のキュー追加と即時通知を確認'
}
finally { $client.Dispose() }
