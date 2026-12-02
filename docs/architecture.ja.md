# Gakumas RPC DMMの仕組み

[English](architecture.md) | 日本語

Gakumas RPC DMMは、Gakumas Stateの取得結果からDiscordの表示内容を作るアプリです。ゲーム内の情報取得はState、表示文・画像・時刻の決定と送信はRPCが担当します。

導入方法は [README](../README.ja.md)、ビルドや調査の手順は [開発・保守ガイド](maintenance.ja.md) を参照してください。

## データの流れ

```mermaid
flowchart TB
    State["Stateの読み取りDLL<br/>ゲーム内でJSONを保存"] --> Reader["GameStateReader<br/>最新の状態を読む"]
    Reader --> Activity["Activity<br/>表示内容を決める"]
    Activity --> Transition["PresenceTransition<br/>遷移中の更新を判断する"]
    Transition --> Clock["PlaybackClock<br/>画像と時刻を付ける"]
    Clock --> Sender["変更があればDiscordへ送信"]
```

[PresenceSession.cs](../src/GakumasDiscordPresence/PresenceSession.cs) がこの流れを管理します。Stateから同じ結果を受け取っても、表示文・種類・時刻・アイドル画像が変わらなければ送信しません。

Stateは `Gakumas-State/` サブモジュールとして参照し、動作に必要な読み取りDLLとローダーをRPCに同梱します。Stateを別途インストールした場合も、ゲーム内の読み取り機能は共用します。取得方法は [Stateの技術解説](https://github.com/sino87/Gakumas-State/blob/main/docs/architecture.ja.md) を参照してください。

## 表示内容を決める

[Activity.cs](../src/GakumasDiscordPresence/Activity.cs) が、現在の画面・開き元・再生状況から表示を作ります。

| 項目 | Discordでの表示 |
| --- | --- |
| `Details` | 1行目。機能名、シナリオ名、曲名など |
| `State` | 2行目。アイドル名、話数、進行状況など。不要な画面では送らない |
| `Type` | ゲームは `Playing`、動画は `Watching`、音楽は `Listening` |
| `SmallImageKey` | メイン画像の右下に表示するアイドル画像 |

モーダルや同じ機能の子画面では、親の表示ルールを引き継ぎます。別機能への移動や、コミュ・音楽・ライブの再生では、移動先のルールへ切り替えます。

たとえば、ランキングから開いたリプレイではランキングの表示を使います。一方、プロデュース後のライブではシナリオ名と難易度を維持します。同じ再生画面でも開き元によって表示が異なるため、画面の種類だけでは決められません。

### 取得できない情報がある場合

詳しい状況が不明な場合は「プレイ中」を表示します。ゲームの起動時刻も確認できない場合や、ゲームが終了した場合は表示を解除します。

| Stateの読み取り状態 | RPCの扱い |
| --- | --- |
| `Ready` | 取得できた情報で表示を作る |
| `SceneUnavailable` | 「プレイ中」 |
| `Starting` / `ProbeUnavailable` / `Stale` / `ReadFailed` | 起動時刻が分かれば「プレイ中」 |
| `NotRunning` / `ProcessUnavailable` | 表示を解除する |

### 文字列と画像

名前・見出し・曲名・クレジットはゲームの表示文字列を使います。送信時に `nobr`・`size` タグと前後の空白を除き、サロゲートペアを分断せず128 UTF-16コード単位以内へ切り詰めます。名前の途中の空白は維持します。1文字の `Details` には、Discordの最小文字数に合わせてゼロ幅スペースを付けます。

アイドル画像は、取得したIDに対応する登録画像 `small_image-<ID>` を使います。名前からIDを推測しません。メイン画像のキーは `icon-1` です。登録方法は [Discordの画像](maintenance.ja.md#discordの画像) を参照してください。

## 画面遷移中のちらつきを抑える

画面の切り替え中は、次の画面や進行情報を一時的に取得できないことがあります。[PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) は、ゲームのローディング状態や画面・試験の段階から遷移を判断し、その間は前の表示を保ちます。

- ローディング中、または個別の画面がまだ開いていない場合。
- 試験名の取得待ちや試験後のイベント中に、古い「当日」「残り期間」の情報が返ってきた場合。

試験の情報を引き継ぐのは、同じプロデュースID・PアイドルIDのときに限ります。別のプロデュースやゲームの再起動では記録をリセットします。

固定秒数の待機は設けていません。遷移条件が解消すれば更新し、`Stale` や `ReadFailed` などの読み取り異常では前の表示を保持し続けず、読み取り状態に応じた表示へ切り替えます。

## プレイ経過時間と再生バー

[PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) は、通常プレイと動画・音楽の時刻を分けて扱います。

通常プレイではゲームの起動時刻を使うため、画面や表示文が変わっても経過時間はリセットされません。動画・音楽では、再生位置・長さ・速度から開始と終了の時刻を計算します。

```text
開始時刻 = 現在時刻 − 再生位置 / 再生速度
終了時刻 = 現在時刻 ＋ (全体の長さ − 再生位置) / 再生速度
```

再生対象のIDと有効な再生データが揃えば、最初の送信からこの時刻を含めます。位置・長さ・速度は有限値で、位置は0以上かつ長さ未満、速度は正の値に限ります。停止中やデータ不足のときは、再生バー用の時刻を送りません。

位置が2.5秒以上変わらない場合も時刻を外します。速度・長さが同じで、計算し直した開始・終了時刻の差がそれぞれ1.5秒以内なら、前の時刻を使います。取得タイミングのわずかなずれによる更新を減らすためです。曲や動画の切り替え、速度・長さの変更、シークで大きくずれた場合は再計算します。

## 送信とトレイ操作

送信にはDiscordRichPresenceを使います。[DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs) は、更新をキューに入れた直後に送信処理へ通知し、次の待機時間まで送信が遅れることを防ぎます。

この通知はライブラリの非公開フィールドを参照するため、依存ライブラリの更新時に検証が必要です。[送信処理の検証](maintenance.ja.md#送信処理の検証) は配布ビルドでも行います。

トレイの「Discord表示を停止」は表示だけを消し、ゲームの状態取得は続けます。再開時は最新の状態を読み直します。停止前の読み取り結果が遅れて届いても再表示しないよう、停止・再開ごとに結果を区別しています。

監視とトレイUIは並行して動き、アプリ終了時には両方を終了させてDiscord表示を解除します。

## 起動とインストール

| プロジェクト | 役割 |
| --- | --- |
| [GakumasDiscordPresence](../src/GakumasDiscordPresence/) | 状態監視・Discord送信・トレイUI |
| [GakumasRpcStartup](../src/GakumasRpcStartup/) | インストール先のRPC本体を起動するランチャー |
| [GakumasRpcSetup](../src/GakumasRpcSetup/) | インストール・ショートカット・スタートアップ登録 |
| [GakumasRpcLocalization](../src/GakumasRpcLocalization/) | 翻訳と設定言語の管理 |

セットアップはStateと共通のインストール処理で必要なファイルを保存し、完了後にRPCを起動します。スタートメニューとWindowsのスタートアップにはランチャーを登録します。スタートアップ起動は初回ONで、ユーザーがOFFにした設定はアップデートでも維持します。

ランチャーは自身の保存場所からゲームのインストール先を特定します。RPC本体は同じDiscord Application IDで二重起動しないようにしています。

## 言語設定

Discordの定型文は `locales/activity/`、トレイ・セットアップなどは `locales/app/` にあります。選択した言語の辞書がない側では英語を使います。ゲームから取得した見出し・名前・クレジットは辞書で翻訳し直しません。

初回はWindowsの表示言語から選び、未対応なら英語を使います。`zh-Hans` は `zh-CN` の辞書を使います。設定は `%LOCALAPPDATA%\Gakumas RPC DMM\settings.json` に保存します。

トレイから言語を変えると、画像や時刻を維持したまま表示文を作り直します。辞書の編集と検証は [翻訳ガイド](../locales/README.md) を参照してください。
