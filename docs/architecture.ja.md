# Gakumas RPC DMMの仕組み

[English](architecture.md) | 日本語

Gakumas RPC DMMは、Gakumas Stateが取得したゲームの状態をもとに、Discordの表示内容を組み立てるアプリです。ゲーム内の情報取得はStateが担い、表示文・画像・時刻の決定と送信はRPCが担当しています。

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

[PresenceSession.cs](../src/GakumasDiscordPresence/PresenceSession.cs) が、この一連の処理を管理しています。表示文・種類・時刻・アイドル画像が前回と同じなら、Stateから更新を受け取ってもDiscordへは送信されません。

Stateは `Gakumas-State/` サブモジュールとして参照していて、RPCの配布物には必要な読み取りDLLとローダーが同梱されています。Stateを別途インストールした場合も、ゲーム内の読み取り機能は両製品で共用されます。取得方法は [Stateの技術解説](https://github.com/sino87/Gakumas-State/blob/main/docs/architecture.ja.md) を参照してください。

## 表示内容を決める

[Activity.cs](../src/GakumasDiscordPresence/Activity.cs) では、現在の画面・開き元・再生状況から表示内容を組み立てています。

| 項目 | Discordでの表示 |
| --- | --- |
| `Details` | 1行目。機能名、シナリオ名、曲名など |
| `State` | 2行目。アイドル名、話数、進行状況など。不要な画面では送らない |
| `Type` | ゲームは `Playing`、動画は `Watching`、音楽は `Listening` |
| `SmallImageKey` | メイン画像の右下に表示するアイドル画像 |

モーダルや同じ機能の子画面には親の表示ルールを引き継ぎ、別機能への移動やコミュ・音楽・ライブの再生時には、移動先のルールへ切り替えるようにしています。

たとえば、ランキングから開いたリプレイにはランキングの表示を使っていますが、プロデュース後のライブではシナリオ名と難易度を維持しています。同じ再生画面でも開き元によって表示が変わるため、画面の種類と開き元を組み合わせて判定しています。

### 取得できない情報がある場合

詳しい状況を取得できないときは、共通表示の「プレイ中」となります。ゲームの起動時刻も確認できない場合やゲーム終了後は、Discordの表示を解除する仕様です。

| Stateの読み取り状態 | RPCの扱い |
| --- | --- |
| `Ready` | 取得できた情報で表示を作る |
| `SceneUnavailable` | 既知のプロデュース・ライブ間の遷移では表示を維持し、それ以外は「プレイ中」 |
| `Starting` / `ProbeUnavailable` / `Stale` / `ReadFailed` | 起動時刻が分かれば「プレイ中」 |
| `NotRunning` / `ProcessUnavailable` | 表示を解除する |

### 文字列と画像

名前・見出し・曲名・クレジットには、ゲームの表示文字列を使っています。送信前に `nobr`・`size` タグと前後の空白を除き、ゲームの改行指定 `\n` をスペースに置き換えますが、名前の途中の空白はそのまま残ります。Discordの制限に合わせて128 UTF-16コード単位以内へ切り詰める際も、サロゲートペアは分断しないようにしています。1文字の `Details` には、最小文字数を満たすためにゼロ幅スペースを付けています。

アイドル画像に使うのは、取得したIDに対応する登録画像 `small_image-<ID>` です。名前からIDを推測する処理は入れていません。メイン画像のキーは `icon-1` で、登録方法は [Discordの画像](maintenance.ja.md#discordの画像) にまとめています。

## 画面遷移中のちらつきを抑える

画面の切り替え時には、次の画面や進行情報を一時的に取得できなくなることがあります。そこで [PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) がローディング状態や画面・試験の段階から遷移を判定し、次の場合は前の表示を保っています。

- ローディング中、または個別の画面がまだ開いていない場合。
- 試験名の取得待ちや試験後のイベント中に、古い「当日」「残り期間」の情報が返ってきた場合。

試験情報の引き継ぎは、プロデュースIDとPアイドルIDの両方が一致する範囲に限っていて、別のプロデュースやゲーム再起動時には記録をリセットしています。

試験後の会話で結果表示を保ち、評価画面が開いたら「プロデュース評価」へ切り替える役割を担うのが、[ProduceDisplayContext.cs](../src/GakumasDiscordPresence/ProduceDisplayContext.cs) です。

表示を保つ時間は固定秒数で決めず、遷移条件が解消した時点で更新を再開します。ただし、`Stale` や `ReadFailed` などの読み取り異常を検出した場合は、前の表示の保持をやめ、その読み取り状態に応じた表示へ切り替わります。

## プレイ経過時間と再生バー

[PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) では、プレイ経過時間と動画・音楽の再生バーを別々に管理しています。

通常プレイの基準はゲームの起動時刻なので、画面や表示文が変わっても経過時間はリセットされません。動画・音楽の再生バーでは、再生位置・長さ・速度から開始と終了の時刻を次のように計算しています。

```text
開始時刻 = 現在時刻 − 再生位置 / 再生速度
終了時刻 = 現在時刻 ＋ (全体の長さ − 再生位置) / 再生速度
```

再生対象のIDと有効な再生データが揃えば、最初の送信からこの時刻が含まれます。有効とみなすのは、位置・長さ・速度がすべて有限値で、位置が0以上かつ長さ未満、速度が正の値である場合です。停止中やデータ不足の間は、再生バー用の時刻を送らないようにしています。

位置が2.5秒以上変わらなければ、再生バー用の時刻を外します。取得タイミングの小さなずれによる不要な更新を抑えるため、速度と長さが同じで、再計算した開始・終了時刻の差がそれぞれ1.5秒以内なら前の値を使っています。曲や動画の切り替え、速度・長さの変更、シークによる大きなずれがあれば、新しく計算した時刻に切り替わります。

## 送信とトレイ操作

Discordへの送信にはDiscordRichPresenceを使っています。[DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs) が更新をキューに追加した直後に送信処理へ通知することで、次の待機終了まで送信が遅れるのを防ぐ構成です。

この通知にライブラリの非公開フィールドを使っているため、依存ライブラリを更新するときは [送信処理の検証](maintenance.ja.md#送信処理の検証) が必要です。この検証は配布ビルドにも組み込まれています。

トレイの「Discord表示を停止」で止まるのはDiscordの表示だけで、ゲームの状態取得は続いています。再開時には最新の状態を読み直し、停止前の結果が遅れて届いても表示が復活しないよう、停止・再開ごとに結果を区別しています。

監視とトレイUIは並行して動いており、アプリ終了時には両方の処理が終わり、Discord表示も解除されます。

## 起動とインストール

| プロジェクト | 役割 |
| --- | --- |
| [GakumasDiscordPresence](../src/GakumasDiscordPresence/) | 状態監視・Discord送信・トレイUI |
| [GakumasRpcStartup](../src/GakumasRpcStartup/) | インストール先のRPC本体を起動するランチャー |
| [GakumasRpcSetup](../src/GakumasRpcSetup/) | インストール・ショートカット・スタートアップ登録 |
| [GakumasRpcLocalization](../src/GakumasRpcLocalization/) | 翻訳と設定言語の管理 |

Stateと共通のセットアップ処理で必要なファイルがインストールされ、完了後にはRPCが起動します。スタートメニューとWindowsのスタートアップに登録されるのはランチャーで、スタートアップ起動は初回ONになります。ユーザーがOFFにした設定は、アップデート後もそのまま引き継がれます。

ランチャーは自身の保存場所をもとにゲームのインストール先を特定し、RPC本体を起動します。同じDiscord Application IDでの二重起動は、RPC本体側で防いでいます。

## 言語設定

Discordの定型文は `locales/activity/`、トレイ・セットアップなどの文言は `locales/app/` で、それぞれ分けて管理しています。選択した言語の辞書がない側では英語が使われます。ゲームから取得した見出し・名前・クレジットは、その表記のまま表示しています。

Windowsの表示言語をもとに初期言語が選ばれ、未対応の場合は英語になります。`zh-Hans` では `zh-CN` の辞書が使われます。設定の保存先は `%LOCALAPPDATA%\Gakumas RPC DMM\settings.json` です。

トレイで言語を変えると、画像や時刻はそのままに表示文が組み立て直されます。辞書の編集と検証は [翻訳ガイド](../locales/README.md) を参照してください。
