# Gakumas RPC DMMの仕組み

[English](architecture.md) | 日本語

Gakumas RPC DMMは、Gakumas Stateが取得した情報をもとに、ゲームのプレイ状況をDiscordのRich Presenceに表示する。表示中の画面やゲームの進行状況から、表示文、画像、再生時間を決め、Discordデスクトップ版へ送信する。

この文書では、取得した情報から表示内容を決め、Discordの表示を更新するまでの仕組みを説明する。ビルドと配布の手順は [ビルドとリリース](maintenance.ja.md)、表示文の変更方法は [翻訳ガイド](../locales/README.md) を参照。

## Stateとの分担

```mermaid
flowchart LR
    Source["ゲーム内のProbe<br/>probe-result.jsonを出力"]
    subgraph RPC[RPCプロセス]
        direction TB
        Reader["ゲームの状態を読み取る<br/>GameStateReader"]
        Display["表示内容を作る<br/>更新を保留するか判断"]
        Send["時刻と画像を設定<br/>変更があれば送信"]
        Reader --> Display --> Send
    end
    Source --> RPC --> Discord[Discordデスクトップ版]
```

Stateはゲーム内のオブジェクトから情報を読み取り、JSONファイルへ書き出す。さらに、外部アプリがJSONを読み込んでC#のデータとして使うためのライブラリも提供する。RPCはそのライブラリを使い、Discordに表示する内容と、更新するタイミングを決める。

Stateは `Gakumas-State/` サブモジュールとして組み込んでいる。取得先のURLは [`.gitmodules`](../.gitmodules)、使用するコミットはRPCのGitインデックスとコミットに記録する。[`GakumasDiscordPresence.csproj`](../src/GakumasDiscordPresence/GakumasDiscordPresence.csproj) は、サブモジュール内の `GakumasGameState` を `ProjectReference` で参照する。ビルドスクリプトも同じサブモジュールのProbeと共通インストール処理を使い、そのコミットをパッケージのマニフェストに記録する。

RPCの配布物には、ゲーム内で動く読み取りDLLであるProbeと、そのDLLを読み込むUnity Doorstopを同梱する。RPCを使うために、StateのCLI・TUIを起動する必要はない。両製品を同じゲームにインストールした場合は、Probeを共用する。ゲームから情報を取得する方法と、共有ファイルの管理方法は、[Stateの技術解説](https://github.com/sino87/Gakumas-State/blob/main/docs/architecture.ja.md) で説明している。

## プロジェクトと起動の流れ

| プロジェクト | 役割 |
| --- | --- |
| [`GakumasDiscordPresence`](../src/GakumasDiscordPresence/) | ゲームの状態を監視し、Discordの表示を更新する本体。トレイUIもここにある |
| [`GakumasRpcStartup`](../src/GakumasRpcStartup/) | インストール先を確認し、本体をバックグラウンドで起動するランチャー |
| [`GakumasRpcSetup`](../src/GakumasRpcSetup/) | Stateと共通のインストール処理を呼び出し、ショートカットと自動起動を登録する |
| [`GakumasRpcLocalization`](../src/GakumasRpcLocalization/) | Discordとアプリの表示文、言語設定を管理する |

### セットアップとランチャー

セットアップでは、Stateの `Installation` を使って本体・Probe・ローダーを配置する。RPC用の処理は [`SetupInstallation.cs`](../src/GakumasRpcSetup/SetupInstallation.cs) にあり、スタートメニューのショートカットを更新する。初回インストールでは、既定で自動起動も登録する。インストールが完了したら、本体を起動する。

自動起動の設定は、現在のユーザーのレジストリにある `Software\Microsoft\Windows\CurrentVersion\Run` に保存する。[`StartupRegistration.cs`](../src/Shared/StartupRegistration.cs) は、既存の登録内容がこのランチャーを指していることを確認してから更新・削除する。ユーザーが自動起動を無効にしていれば、アプリの更新時もその設定を維持する。

[`GakumasRpcStartup/Program.cs`](../src/GakumasRpcStartup/Program.cs) は、ランチャー自身の配置場所からゲームフォルダのパスを求める。インストール処理と同じロックを取得できれば、[`RpcProcess.cs`](../src/GakumasRpcStartup/RpcProcess.cs) を使って本体を起動する。その際、ゲームフォルダのパス、DiscordのApplication ID、`--tray` を引数として渡す。

### 本体

[`GakumasDiscordPresence/Program.cs`](../src/GakumasDiscordPresence/Program.cs) は言語設定と引数を読み込み、指定されたフォルダに `gakumas.exe` があるかを確認する。Discordへ接続する場合は、同じApplication IDを使う本体が重複して起動しないよう、名前付きMutexを使う。その後、`DiscordRpcClient`、送信処理、`PresenceSession` を初期化する。

`PresenceSession` による状態の監視と、トレイUIは並行して動作する。トレイUIはWindows FormsのSTAスレッドで動かす。どちらかの処理が終了したら、もう一方にもキャンセルを通知し、両方が終了するまで待つ。

## 読み取り結果から表示内容を決める

[`Activity.cs`](../src/GakumasDiscordPresence/Activity.cs) は `GameStateReadResult` を受け取り、Discordに表示する内容を `Activity` として作成する。実際に送信するかどうかは、後述する `PresenceSession` で判断する。

| `Activity` の値 | 用途 |
| --- | --- |
| `Details` | 活動の種類、シナリオ名、曲名など、主となる表示文 |
| `State` | キャラクター名、話数、試験名など、補足の表示文 |
| `Type` | プレイ中の `Playing`、視聴中の `Watching`、音楽再生中の `Listening` |
| `SmallImageKey` | キャラクター画像の登録キー |
| `Playback` | 再生対象のID、位置、長さ、速度 |
| `ProduceAuditionStage` / `ProduceCountdownStage` | 画面遷移中に表示を更新してよいか判断するための、試験の段階 |

読み取り結果が `Ready` なら、リプレイ、プロデュース中のライブ、音楽・動画・コミュ、メニューや遷移経路、現在のシーンなどを順に確認し、表示内容を決める。たとえば通常の試験とリプレイは同じPresenterを使うが、ランキングのリプレイならランキングの情報を優先して表示する。プロデュース中のライブでは、そのシナリオ名を表示する。

プロデュース中は、シナリオ名と難易度を `Details` に、キャラクター名と進行状況を `State` に表示する。進行状況に応じて、インターバル、H.I.F.の試験結果、評価、試験クリア、試験名、次の試験までの残り期間などを表示する。開始前の準備画面では、その画面から取得したシナリオ情報を使う。

### 情報を取得できないときの表示

通常モードでは、読み取り結果に応じて次の表示内容を返す。

| 読み取り結果 | 表示内容 |
| --- | --- |
| `Ready` | 取得した情報から表示内容を作る。詳しい状況が分からなければ、プレイ中であることだけを表示する |
| `SceneUnavailable` | プレイ中であることだけを表示する |
| `Starting` / `ProbeUnavailable` / `Stale` / `ReadFailed` | ゲームの起動時刻を取得できていれば、プレイ中であることだけを表示する |
| `NotRunning` / `ProcessUnavailable` | `null` を返し、Discordの表示を解除する |

画面遷移中は、ここで作った内容をすぐに送らず、前の表示を残すことがある。更新を保留する条件は後述する。

`--screen-title` を指定した場合は、取得した `ForegroundTitle` をそのまま表示文として使う。このモードでは通常の表示内容を生成せず、画面遷移中も更新を保留しない。

### 文字列と画像

ゲームから取得した文字列は、前後の空白と `nobr`・`size` タグを取り除いてから使う。長い文字列は128 UTF-16コード単位以内に収まるよう末尾を省略し、その際にサロゲートペアを分断しないようにする。`State` に複数の情報を表示するときは、辞書の `activity.stateParts` に定義した区切り文字でつなぐ。

表示文が1文字の場合は、`FormatDetails()` でゼロ幅スペースを付けて送信する。

キャラクターIDが画像の対応一覧にあり、名前も取得できていれば、画像キーに `small_image-<キャラクターID>` を設定する。大きな画像には `icon-1` を使う。キャラクター画像は [`assets/discord/small_image/`](../assets/discord/small_image/) に置いている。Discordへの登録キーは [Discordの画像](maintenance.ja.md#discordの画像) を参照。

## 画面遷移中は前の表示を残す

画面が切り替わる途中では、画面名や進行状況を一時的に取得できなくなることがある。[`PresenceTransition.cs`](../src/GakumasDiscordPresence/PresenceTransition.cs) は、前回の表示内容があり、次の条件に当てはまる場合に更新を保留する。ゲームの起動時刻が変わったら、前回記録した表示の有無や試験の情報をリセットする。

| 更新を保留する理由 | 条件 |
| --- | --- |
| `Loading` | `SimpleLoadingView` が表示されている |
| `ScreenOpening` | 取得できたPresenterがシーンやウィンドウのもので、個別の画面をまだ特定できない |
| `AuditionUnavailableForSelection` | 前回表示していた試験までの残り期間を表示しようとしているが、その試験を選べる画面・進行段階・選択肢がそろっていない |
| `AuditionNamePending` | 同じ試験の当日に画面が切り替わる途中で、試験名を表示するための情報がまだそろっていない |
| `AuditionCompleting` | 試験後のイベント中で、進行データにはまだ同じ試験が残っている |

試験に関する条件を判定するときは、`ProduceId` と `IdolCardId` が前回と一致することも確認する。別のプロデュースを始めた場合に、前回記録した試験の情報を使わないためである。

更新を保留している間は、Discordの表示と `lastResult` を前回のままにする。保留に時間制限はなく、次の読み取り結果で条件に当てはまらなくなったら更新する。`Stale` や `ReadFailed` になった場合も保留をやめ、読み取り結果に応じた表示に切り替える。

## 経過時間と再生時間の表示

[`PlaybackClock.cs`](../src/GakumasDiscordPresence/PlaybackClock.cs) は、ゲームを起動してからの経過時間と、動画や音楽の再生時間を計算する。

`Playing` の場合は、ゲームの起動時刻を開始時刻に設定する。ライブ、初星コミュ、メディア動画を `Watching` として表示する場合や、音楽プレイヤーを `Listening` として表示する場合は、再生位置をもとに開始時刻と終了時刻を計算する。

```text
開始時刻 = 現在時刻 − 再生位置 / 再生速度
終了時刻 = 現在時刻 ＋ (全体の長さ − 再生位置) / 再生速度
```

計算には、再生対象のIDがあり、再生位置・長さ・速度が有効な数値であることが必要になる。再生位置は0以上かつ全体の長さ未満、速度は正の値に限り、無限大などの値は使わない。対象ごとの再生状態や停止状態も確認し、条件を満たさなければ再生用のタイムスタンプを付けない。

同じ対象の再生位置が2.5秒以上変わらなければ、再生用のタイムスタンプを外す。一方、再計算した開始時刻と終了時刻が前回の値からそれぞれ1.5秒以内のずれに収まり、速度と長さも変わっていなければ、前回の時刻をそのまま使う。情報を取得するタイミングのわずかな差で、表示が繰り返し更新されるのを防ぐためである。

再生対象・速度・長さが変わった場合や、シークなどでこの範囲を超えるずれが生じた場合は、時刻を更新する。ゲームが再起動した場合も、記録していた時刻を更新する。

## 監視・一時停止・送信

[`PresenceSession.cs`](../src/GakumasDiscordPresence/PresenceSession.cs) は、`GameStateReader.WatchAsync()` から結果を受け取るたびに、次の処理を行う。

1. 表示内容を `Activity` として作成する。
2. 通常モードなら `PresenceTransition` で、更新を保留するかどうか判断する。
3. `PlaybackClock` で、時刻と画像を設定した `RichPresence` を作成する。
4. 表示文、種類、タイムスタンプ、キャラクター画像キーを、前回送信した値と比較する。
5. 変更があれば送信する。

Stateの監視処理は、ファイルの変更時に加えて1秒ごとに読み直すため、前回と同じ結果を返すことがある。`PresenceSession` は前回送信した内容と比較し、変更がなければ送信しない。表示がある状態から `RichPresence` が `null` に変わった場合は、Discordの表示を解除する。

トレイから一時停止すると、Discordの表示を解除する。その間もゲームの状態の監視は続けるが、表示には反映しない。再開時には、記録していた再生時刻と画面遷移の情報をリセットし、その時点のゲームの状態を読み直す。

一時停止や再開が、読み取り結果を待っている途中で行われることもある。`PresenceSession` は停止・再開のたびに世代番号を更新し、番号が古い結果を表示に反映しない。監視が終了したときも、Discordに表示中の内容があれば解除する。

### Discordの送信キュー

Discordへの送信には `DiscordRichPresence` ライブラリを使う。[`DiscordPresenceSender.cs`](../src/GakumasDiscordPresence/DiscordPresenceSender.cs) は `SetPresence()` を呼び出した後、ライブラリ内部の `queueUpdatedEvent` をシグナル状態にして、待機中の送信処理を再開させる。

現在は `DiscordRichPresence 1.6.1.70` を使い、非公開フィールドの `connection` と `queueUpdatedEvent` をリフレクションで取得している。ライブラリを更新したら、同じフィールドを取得して送信処理を再開できるか、[`ValidateDiscordSender.ps1`](../tools/ValidateDiscordSender.ps1) で確認する。配布用のビルドスクリプトでも、この検証を実行する。

`PresenceSession` が送信処理を呼び出すと、表示内容がライブラリの送信キューに入る。Discordが実際に受信したかどうかは、`OnPresenceUpdate` のログで確認する。

## 言語設定

[`LocaleCatalog.cs`](../src/GakumasRpcLocalization/LocaleCatalog.cs) は、アセンブリに埋め込まれた `locales/activity/` と `locales/app/` の翻訳辞書を読み込む。`activity/` はDiscordに表示する定型文、`app/` はトレイやセットアップの表示文を収録している。いずれかに対象言語の辞書がなければ、そのフォルダの英語辞書を使う。

初回起動時はOSのUIカルチャーを調べ、その親カルチャーまで順にたどって対応する辞書を探す。簡体字中国語の `zh-Hans` には `zh-CN` の辞書を使い、対応する辞書がなければ英語を使う。選択した言語は `%LOCALAPPDATA%\Gakumas RPC DMM\settings.json` に保存する。

[`Locale.cs`](../src/GakumasRpcLocalization/Locale.cs) はSmartFormatを使い、`{name}` などへの値の埋め込みや、複数形の書き分けを行う。これらの書式は、使用する辞書のカルチャーに従って処理する。ゲームから取得した名前・見出し・クレジットは、翻訳辞書による変換を行わずに表示する。

トレイから言語を変更すると、現在の表示に使った読み取り結果から文章を作り直し、画像とタイムスタンプはそのままで送信する。一時停止中や表示がない場合は、次に表示を更新するときに、選択した言語を使う。

## 調査と修正の手順

本体には、Discordへ接続せずに、読み取り結果や表示内容を出力するモードがある。`GakumasDiscordPresence.exe` のあるフォルダで、次のように実行する。

```powershell
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --state
.\GakumasDiscordPresence.exe '<ゲームのインストール先>'
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --screen-title
```

`--state` はStateの読み取り結果を出力する。引数がゲームフォルダだけなら通常の表示内容を、`--screen-title` を付けた場合は前面の画面の見出しを出力する。いずれも読み取りは1回だけで、継続監視時の更新保留やDiscordへの送信は行わない。

プロデュース中に表示を更新・保留した理由を調べるには、Discordへの接続時に `--trace-produce` を付ける。

```powershell
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --discord '<Application ID>' --trace-produce
```

[`ProduceTransitionTrace.cs`](../src/GakumasDiscordPresence/ProduceTransitionTrace.cs) が、プロデュースの進行状況、作成した表示内容、更新を保留した理由、処理結果をJSONで記録する。処理結果には、保留した `Held`、変更がなかった `Unchanged`、送信キューへ登録した `Queued` のいずれかが入る。記録するのはプロデュース中と、プロデュースを離れたときに限り、前回と同じ内容は記録しない。

| 直したい内容 | 主な変更箇所・確認方法 |
| --- | --- |
| 必要な情報が取れない、画面の種類が違う | `--state` の出力と実際の画面を照合し、StateのProbe、公開モデル、画面の分類処理を確認する |
| 表示項目や優先順位が違う | `Activity.cs` を確認する。引数をゲームフォルダだけにして起動し、出力される表示内容と実際の画面を照合する |
| 画面遷移中に表示が戻る・ちらつく | `PresenceTransition.cs` を確認する。プロデュース中は `--trace-produce` を使い、画面の切り替え時に更新を保留した理由を確認する |
| 表示される再生時間がずれる | `PlaybackClock.cs` を確認する。`--state` で取得した再生位置・長さ・再生状態と、Discordの受信ログにある開始・終了時刻を照合する |
| 英語などの定型文が不自然 | `locales/activity/` を修正し、[翻訳ガイド](../locales/README.md) のコマンドで辞書を検証する。トレイで言語を切り替え、表示も確認する |
| 送信してから表示が変わるまでに時間がかかる | トレースの送信記録、`DiscordPresenceSender`、Discordの受信ログを順に調べる |
| 自動起動や更新後の起動に問題がある | `GakumasRpcStartup` と `StartupRegistration` を確認する。更新後はスタートメニューから起動できるか、自動起動は次回のWindowsサインイン時に起動するかを確認する |

Probeや読み取りデータの互換性に関わる変更は、StateとRPCの両方で対応し、同じStateコミットを使ってビルドする。配布手順と画像の登録方法は [ビルドとリリース](maintenance.ja.md) を参照。
