# 開発・保守ガイド

[English](maintenance.md) | 日本語

RPCのビルド方法と、表示・送信の問題を調べる手順をまとめています。処理の流れは [技術解説](architecture.ja.md) を参照してください。

## ビルド

次の環境を用意し、RPCのリポジトリのルートでコマンドを実行してください。

- Git
- PowerShell 7.6以降
- `global.json` で指定した.NET 10 SDK
- Visual Studio C++ Build Tools (x64ビルドツールとWindows SDK)

```powershell
git submodule update --init --recursive
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

ZIPは `dist/` に出力されます。RPCの実行には.NET 10デスクトップ ランタイムも必要です。

ビルド時には、`Gakumas-State/build/runtime.json` に従ってDoorstop・ゲーム内の.NETランタイム・Dobbyが自動取得されます。更新方法とライセンスの扱いは [Stateの開発・保守ガイド](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.ja.md) を参照してください。RPC側のライセンス文書は [licenses/](../licenses/) にあります。

ZIPを展開したフォルダーで、配布ファイルを検証できます。

```powershell
.\GakumasRpcSetup.exe --verify-package
```

### 送信処理の検証

送信処理はDiscordRichPresenceの非公開フィールド `connection`・`queueUpdatedEvent` を使っているため、ライブラリを更新するときは即時送信が動作するか確認が必要です。この検証は [ValidateDiscordSender.ps1](../tools/ValidateDiscordSender.ps1) としてビルドにも組み込まれています。

手動で検証する場合は、`GakumasDiscordPresence.dll`・`DiscordRPC.dll`・`Newtonsoft.Json.dll` があるフォルダーを `-BridgeDirectory` に指定してください。

## リリース

Stateを変更した場合は、先にState側でコミット・pushを済ませ、RPC側にサブモジュールの参照コミットを記録してください。Actionsは、RPCに記録されたコミットのStateを取得してビルドする仕組みです。

GitHub Actionsの「Build release draft」にバージョン番号を指定して実行すると、ZIP付きのリリースドラフトが作成されます。ドラフトとZIPを確認してから公開してください。

## 表示内容を確認する

次のコマンドは、`GakumasDiscordPresence.exe` のあるフォルダーで実行してください。

```powershell
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --state
.\GakumasDiscordPresence.exe '<ゲームのインストール先>'
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --screen-title
```

| 指定 | 出力 |
| --- | --- |
| `--state` | Stateの読み取り結果 |
| ゲームのパスのみ | 通常のRPC表示内容 |
| `--screen-title` | 前面の画面の見出し `ForegroundTitle` |

いずれも1回だけ読み取って結果を出力するコマンドで、Discordには送信されません。継続監視時の更新保留も適用されないため、遷移中の挙動を調べる場合は次の記録方法を使ってください。

### プロデュース中のちらつき・送信遅延

常駐RPCを終了してから、次のように起動します。

```powershell
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --discord '<Application ID>' --trace-produce
```

この起動方法では、進行状況・表示内容・更新を保留した理由がJSONで記録されます。結果は `Held` (保留)、`Unchanged` (変更なし)、`Queued` (送信キューへ追加) のいずれかです。プロデュース中と、そこから離れるときが記録対象で、同じ内容の繰り返しは省かれます。

Discordに届いたかどうかは `OnPresenceUpdate` のログで確認できます。ただし、これは受信の記録であり、プロフィールの表示が変わった時刻を表すものではありません。

| 問題 | 確認箇所 |
| --- | --- |
| 値が取れない、画面分類が違う | `--state` とゲーム画面を比較し、State側を調べる |
| 表示項目や親画面の継承が違う | [Activity.cs](../src/GakumasDiscordPresence/Activity.cs) |
| 遷移中に古い表示へ戻る | [PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) と更新保留のログ |
| 再生バーがずれる | [PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) とStateの位置・長さ・速度 |
| 送信後の表示が遅い | 送信キューへの追加記録、[DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs)、受信ログ |
| 起動できない | [GakumasRpcStartup](../src/GakumasRpcStartup/) と [StartupRegistration.cs](../src/Shared/StartupRegistration.cs) |

### ゲーム内の遷移を記録する

Dobbyはゲーム終了時の制御に使っているため、通常のパッケージにも同梱されています。遷移の診断は明示的に有効にした場合だけ動き、専用のビルドオプションは不要です。取得済みのZIPを `-DependencyDirectory` で指定する場合は、Doorstop・.NETランタイムと一緒に `dobby.zip` も置いてください。

有効化と記録方法は [Stateの画面遷移の調査手順](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.ja.md#画面遷移を記録する) を参照してください。

## Discordの画像

アイドル画像は [assets/discord/small_image/](../assets/discord/small_image/) にあります。Discord Developer Portalへ登録し、拡張子を除いたファイル名を画像キーにします。メイン画像のキーは `icon-1` です。

翻訳の編集と検証は [翻訳ガイド](../locales/README.md) を参照してください。
