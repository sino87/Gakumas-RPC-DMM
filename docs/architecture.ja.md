# Gakumas RPC DMMの仕組み

[English](architecture.md) | 日本語

Gakumas RPC DMMは、Gakumas Stateが読み取ったゲームの状態から表示文・画像・再生時間を決め、DiscordのRich Presenceへ送信する。

ビルドと配布については [ビルドとリリース](maintenance.ja.md) を参照。

## Stateとの分担

```mermaid
flowchart LR
    Source["ゲーム内のProbe<br/>probe-result.jsonを出力"]
    subgraph RPC[RPCプロセス]
        direction TB
        Reader["ゲームの状態を読む<br/>GameStateReader"]
        Display["表示内容を決める<br/>画面遷移を確認"]
        Send["時刻と画像を付ける<br/>変更があれば送信"]
        Reader --> Display --> Send
    end
    Source --> RPC --> Discord[Discordデスクトップ版]
```

StateのProbeはゲーム内で動く読み取りDLLである。取得した状態を `probe-result.json` に書き出し、RPCがStateの `GameStateReader` で読み込む。ゲームからの取得方法は [Stateの技術解説](https://github.com/sino87/Gakumas-State/blob/main/docs/architecture.ja.md) にまとめている。

Stateのソースは `Gakumas-State/` サブモジュールに置いている。RPCはこの中のライブラリを参照し、配布物にもProbeとUnity Doorstopを同梱する。StateとRPCを同じゲームにインストールした場合は、Probeを共用する。

## プロジェクトと起動の流れ

| プロジェクト | 役割 |
| --- | --- |
| [`GakumasDiscordPresence`](../src/GakumasDiscordPresence/) | ゲームの状態を監視してDiscordへ送信する本体。トレイUIも含む |
| [`GakumasRpcStartup`](../src/GakumasRpcStartup/) | インストール先の本体をバックグラウンドで起動するランチャー |
| [`GakumasRpcSetup`](../src/GakumasRpcSetup/) | Stateと共通の処理でインストールし、ショートカットとスタートアップ起動を登録する |
| [`GakumasRpcLocalization`](../src/GakumasRpcLocalization/) | 表示文の翻訳と言語設定を扱う |

### セットアップとランチャー

セットアップはStateの `Installation` で本体・Probe・ローダーを配置し、[`SetupInstallation.cs`](../src/GakumasRpcSetup/SetupInstallation.cs) でスタートメニューのショートカットを更新する。初回はスタートアップ起動を有効にし、インストール完了後に本体を起動する。

スタートアップ起動の登録先は現在のユーザーの `Software\Microsoft\Windows\CurrentVersion\Run` である。[`StartupRegistration.cs`](../src/Shared/StartupRegistration.cs) は、自分のランチャーを指す登録だけを更新・削除する。ユーザーが無効にした設定はアップデート後も維持する。

[`GakumasRpcStartup/Program.cs`](../src/GakumasRpcStartup/Program.cs) は、自分の配置場所からゲームフォルダーを特定する。インストール処理と共通のロックを取得し、[`RpcProcess.cs`](../src/GakumasRpcStartup/RpcProcess.cs) で本体を起動する。引数にはゲームのパス、DiscordのApplication ID、`--tray` を渡す。

### 本体

[`GakumasDiscordPresence/Program.cs`](../src/GakumasDiscordPresence/Program.cs) は、言語設定と引数を読み、指定先に `gakumas.exe` があることを確認する。Discordへ接続する場合は、名前付きMutexで同じApplication IDの二重起動を防ぐ。

`PresenceSession` がゲームの状態を監視し、別のWindows FormsのSTAスレッドでトレイUIを動かす。どちらかが終了すると、もう一方もキャンセルして終了を待つ。

## 読み取り結果から表示内容を決める

[`Activity.cs`](../src/GakumasDiscordPresence/Activity.cs) が、Stateの読み取り結果 `GameStateReadResult` から表示用の `Activity` を作る。

| 項目 | 内容 |
| --- | --- |
| `Details` | 機能名、シナリオ名、曲名などの主な表示文 |
| `State` | キャラクター名、話数、試験名などの補足 |
| `Type` | プレイは `Playing`、視聴は `Watching`、音楽は `Listening` |
| `SmallImageKey` | キャラクター画像のキー |
| `Playback` | 再生対象のID、位置、長さ、速度 |
| `ProduceAuditionStage` / `ProduceCountdownStage` | 試験の段階。画面遷移中に表示を更新してよいかの判断に使う |

表示は現在の画面だけでなく、リプレイかどうかや、どこから開いたかも見て決める。同じ試験画面でも、ランキングのリプレイならランキングの表示を優先する。プロデュース後のライブではシナリオ名を維持する。

プロデュース中は `Details` にシナリオ名と難易度、`State` にキャラクター名と進行状況を入れる。進行に合わせて、試験までの残り期間、試験名、クリア、インターバル、H.I.F.の試験結果、プロデュース評価を表示する。準備画面ではその画面から取得したシナリオ情報を使う。

### 情報を取得できないときの表示

| 読み取り結果 | Discordの表示 |
| --- | --- |
| `Ready` | 取得した情報を表示する。詳しい状況が不明なら「プレイ中」 |
| `SceneUnavailable` | 「プレイ中」 |
| `Starting` / `ProbeUnavailable` / `Stale` / `ReadFailed` | ゲームの起動時刻が分かれば「プレイ中」 |
| `NotRunning` / `ProcessUnavailable` | `null` を返して表示を消す |

ただし、画面遷移中は前の表示を残すことがある。条件は後述する。

### 文字列と画像

ゲームから取得した文字列は、前後の空白と `nobr`・`size` タグを除いて使う。128 UTF-16コード単位を超える文字列は、サロゲートペアを分断しない位置で切り詰める。`State` に複数の情報を入れる場合は、辞書の `activity.stateParts` でつなぐ。表示文が1文字だけの場合は、`FormatDetails()` でゼロ幅スペースを付ける。

キャラクターIDが画像の対応一覧にあり、名前も取得できていれば、`small_image-<キャラクターID>` を使う。大きな画像には `icon-1` を使う。画像ファイルと登録方法は [Discordの画像](maintenance.ja.md#discordの画像) を参照。

## 画面遷移中の表示

画面の切り替え中には画面名や進行状況が一時的に取れなくなることがある。[`PresenceTransition.cs`](../src/GakumasDiscordPresence/PresenceTransition.cs) は、前の表示がある場合に限り、次の条件でその表示を残して更新を待つ。

| 理由 | 更新を待つ場面 |
| --- | --- |
| `Loading` | `SimpleLoadingView` が表示されている |
| `ScreenOpening` | シーンやウィンドウのPresenterしか取れず、個別の画面をまだ特定できない |
| `AuditionUnavailableForSelection` | 直前の試験までの残り期間が返ってきたが、画面・進行段階・選択肢を見ても、その試験を選べる状態ではない |
| `AuditionNamePending` | 同じ試験の当日に画面が切り替わっており、試験名を表示するための情報がまだ取れていない |
| `AuditionCompleting` | 試験後のイベント中で、進行データにはまだ同じ試験が残っている |

試験の判定には、前回と `ProduceId`・`IdolCardId` が一致するデータだけを使う。別のプロデュースを始めたときに、前の試験情報を引き継がないためである。

待っている間は、Discordの表示と `lastResult` を変えない。固定秒数では打ち切らず、条件が解消したら更新する。`Stale` や `ReadFailed` になった場合は待つのをやめ、読み取り結果に応じた表示に切り替える。ゲームの起動時刻が変わった場合も、前の表示と試験の記録をリセットする。

## 経過時間と再生時間の表示

[`PlaybackClock.cs`](../src/GakumasDiscordPresence/PlaybackClock.cs) がDiscordへ渡す時刻を計算する。`Playing` ではゲームの起動時刻を使うため、画面が変わってもプレイ経過時間はリセットされない。

ライブ・初星コミュ・メディア動画の `Watching` と、音楽の `Listening` では、再生位置から開始・終了時刻を求める。

```text
開始時刻 = 現在時刻 − 再生位置 / 再生速度
終了時刻 = 現在時刻 ＋ (全体の長さ − 再生位置) / 再生速度
```

計算には再生対象のIDが必要で、位置・長さ・速度は有限の数値に限る。位置は0以上かつ全体の長さ未満、速度は正の値でなければならない。再生・停止状態も確認し、条件を満たさなければ再生用の時刻を付けない。

再生位置が2.5秒以上変わらなければ、再生用の時刻を外す。速度と長さが変わらず、計算し直した開始・終了時刻もそれぞれ前回との差が1.5秒以内なら、前回の時刻を使う。読み取りのタイミングが少しずれただけで、Discordの表示を更新しないようにするためである。

再生対象・速度・長さが変わったときや、シークなどで時刻のずれがこの範囲を超えたときは再計算する。ゲームの再起動時も記録を更新する。

## 監視・一時停止・送信

[`PresenceSession.cs`](../src/GakumasDiscordPresence/PresenceSession.cs) は、`GameStateReader.WatchAsync()` の結果を受け取り、次の順で処理する。

1. `Activity` で表示内容を作る。
2. 通常モードでは `PresenceTransition` で更新を待つ必要があるか確認する。
3. `PlaybackClock` で時刻と画像を付けた `RichPresence` を作る。
4. 表示文・種類・時刻・キャラクター画像キーを前回の送信内容と比較し、変更があれば送る。

Stateはファイル変更時と1秒ごとに読み直すため、同じ結果が続くこともある。その場合は送信しない。`RichPresence` が `null` になったときや監視の終了時は、Discordの表示を消す。

トレイから一時停止するとDiscordの表示を消すが、ゲームの監視は続ける。再開時は再生時刻と画面遷移の記録をリセットし、最新の状態を読み直す。停止前に始めた読み取りの結果が後から表示されないよう、停止・再開のたびに世代番号を更新して古い結果を無視する。

### Discordの送信キュー

送信には `DiscordRichPresence` を使う。[`DiscordPresenceSender.cs`](../src/GakumasDiscordPresence/DiscordPresenceSender.cs) は、`SetPresence()` でキューに追加した後、`queueUpdatedEvent` を通知して待機中の送信処理を起こす。

`DiscordRichPresence 1.6.1.70` の非公開フィールド `connection` と `queueUpdatedEvent` をリフレクションで参照している。ライブラリ更新時は [`ValidateDiscordSender.ps1`](../tools/ValidateDiscordSender.ps1) で動作を確認する。配布ビルドでもこの検証を実行する。

Discordが受信したかどうかは、`OnPresenceUpdate` のログで確認する。

## 言語設定

[`LocaleCatalog.cs`](../src/GakumasRpcLocalization/LocaleCatalog.cs) が、アセンブリに埋め込んだ翻訳辞書を読み込む。Discordの定型文は `locales/activity/`、トレイやセットアップの文言は `locales/app/` にある。それぞれ選択した言語を使い、辞書がない側は英語を使う。

初回はWindowsの表示言語から辞書を選び、対応していなければ英語を使う。簡体字中国語の `zh-Hans` は `zh-CN` の辞書を使う。選択した言語は `%LOCALAPPDATA%\Gakumas RPC DMM\settings.json` に保存する。

[`Locale.cs`](../src/GakumasRpcLocalization/Locale.cs) はSmartFormatで `{name}` などの引数と複数形を処理する。書式には辞書の言語設定を使う。ゲームから取得した名前・見出し・クレジットは再翻訳しない。

トレイで言語を変えると、現在の表示に使ったデータで文を作り直す。画像と時刻は変えない。一時停止中や表示がない場合は、次の表示から選んだ言語を使う。翻訳の編集方法は [翻訳ガイド](../locales/README.md) を参照。

## 調査と修正の手順

`GakumasDiscordPresence.exe` のあるフォルダーで実行する。

```powershell
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --state
.\GakumasDiscordPresence.exe '<ゲームのインストール先>'
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --screen-title
```

| 指定 | 出力 |
| --- | --- |
| `--state` | Stateの読み取り結果 |
| ゲームのパスのみ | 通常の表示内容 |
| `--screen-title` | 前面の画面の見出し `ForegroundTitle` |

いずれも1回だけ読み取り、Discordには送信しない。継続監視時の更新保留も行わない。`--screen-title` は通常の表示文を組み立てず、取得した見出しをそのまま使う。

プロデュース中の更新・保留の理由を調べる場合は、Discordへの接続時に `--trace-produce` を付ける。

```powershell
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --discord '<Application ID>' --trace-produce
```

[`ProduceTransitionTrace.cs`](../src/GakumasDiscordPresence/ProduceTransitionTrace.cs) が、進行状況・表示内容・保留理由をJSONで記録する。結果は `Held` (保留)、`Unchanged` (変更なし)、`Queued` (送信キューへ追加)のいずれか。プロデュース中と、プロデュースを離れたときだけ記録し、前回と同じ内容は省く。

| 症状 | 確認する場所・方法 |
| --- | --- |
| 情報が取れない、画面の種類が違う | `--state` と実際の画面を比べ、StateのProbe・モデル・画面分類を確認する |
| 表示項目や優先順位が違う | `Activity.cs`。ゲームのパスだけを指定して表示内容を確認する |
| 画面遷移中に表示が戻る・ちらつく | `PresenceTransition.cs`。プロデュース中は `--trace-produce` で保留理由を見る |
| 再生時間がずれる | `PlaybackClock.cs`。Stateの再生位置・長さ・再生状態と、Discord受信ログの開始・終了時刻を比べる |
| 定型文が不自然 | `locales/activity/`。辞書を検証し、トレイで言語を切り替えて表示を確認する |
| 送信から表示までに時間がかかる | トレースの送信記録、`DiscordPresenceSender`、Discord受信ログの順に確認する |
| スタートアップ起動や更新後の起動に失敗する | `GakumasRpcStartup` と `StartupRegistration`。スタートメニューからの起動と、次回サインイン時の起動を確認する |
