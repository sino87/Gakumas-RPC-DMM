# 開発・保守ガイド

[English](maintenance.md) | 日本語

RPCをビルドする人、表示や送信の問題を調べる人向けの手順です。処理の流れは [技術解説](architecture.ja.md) を参照してください。

## ビルド

次のものを用意し、RPCのリポジトリのルートで実行します。

- Git
- PowerShell 7.6以降
- `global.json` で指定した.NET 10 SDK
- Visual Studio C++ Build Tools (x64ビルドツールとWindows SDK)

```powershell
git submodule update --init --recursive
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

ZIPは `dist/` に出力されます。RPCの実行には.NET 10デスクトップ ランタイムも必要です。

Doorstopとゲーム内の.NETランタイムは、`Gakumas-State/build/runtime.json` に従って自動取得します。更新方法とライセンスの扱いは [Stateの開発・保守ガイド](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.ja.md) を参照してください。RPC側のライセンス文書は [licenses/](../licenses/) にあります。

ZIPを展開したフォルダーで、配布ファイルを検証できます。

```powershell
.\GakumasRpcSetup.exe --verify-package
```

### 送信処理の検証

ビルドは [ValidateDiscordSender.ps1](../tools/ValidateDiscordSender.ps1) で即時送信を検証します。送信処理がDiscordRichPresenceの非公開フィールド `connection`・`queueUpdatedEvent` を使うため、ライブラリ更新時にも確認が必要です。

手動で実行する場合は、DLL形式のビルド出力フォルダーを `-BridgeDirectory` に指定します。配布用の単一EXEではなく、`GakumasDiscordPresence.dll`・`DiscordRPC.dll`・`Newtonsoft.Json.dll` があるフォルダーです。

## リリース

Stateを変更した場合は、先にState側でコミット・pushし、RPC側にサブモジュールの参照コミットを記録します。Actionsはそのコミットを取得してビルドします。

GitHub Actionsの「Build release draft」にバージョン番号を指定すると、ZIP付きのリリースドラフトを作成します。ドラフトとZIPを確認してから公開してください。

## 表示内容を確認する

`GakumasDiscordPresence.exe` のあるフォルダーで実行します。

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

どれも1回だけ読み取り、Discordには送信しません。継続監視中の遷移による更新保留も行いません。

### プロデュース中のちらつき・送信遅延

常駐RPCを終了してから、次のように起動します。

```powershell
.\GakumasDiscordPresence.exe '<ゲームのインストール先>' --discord '<Application ID>' --trace-produce
```

進行状況・表示内容・更新を保留した理由をJSONで記録します。結果は `Held` (保留)、`Unchanged` (変更なし)、`Queued` (送信キューへ追加) です。プロデュース中と、そこから離れたときに記録し、同じ内容の繰り返しは省きます。

Discordの受信は `OnPresenceUpdate` のログで確認します。これはDiscordが受け取った記録で、プロフィールの表示が変わった時刻とは区別します。

| 問題 | 確認箇所 |
| --- | --- |
| 値が取れない、画面分類が違う | `--state` とゲーム画面を比較し、State側を調べる |
| 表示項目や親画面の継承が違う | [Activity.cs](../src/GakumasDiscordPresence/Activity.cs) |
| 遷移中に古い表示へ戻る | [PresenceTransition.cs](../src/GakumasDiscordPresence/PresenceTransition.cs) と更新保留のログ |
| 再生バーがずれる | [PlaybackClock.cs](../src/GakumasDiscordPresence/PlaybackClock.cs) とStateの位置・長さ・速度 |
| 送信後の表示が遅い | 送信キューへの追加記録、[DiscordPresenceSender.cs](../src/GakumasDiscordPresence/DiscordPresenceSender.cs)、受信ログ |
| 起動できない | [GakumasRpcStartup](../src/GakumasRpcStartup/) と [StartupRegistration.cs](../src/Shared/StartupRegistration.cs) |

### ゲーム内の遷移を記録する

`-IncludeTransitionDiagnostics` を付けてビルドすると、フック用ライブラリDobbyを同梱します。取得済みのZIPを `-DependencyDirectory` で指定する場合は、Doorstop・.NETランタイムと一緒に `dobby.zip` も置きます。

有効化と記録方法は [Stateの画面遷移の調査手順](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.ja.md#画面遷移を記録する) を参照してください。

## Discordの画像

アイドル画像は [assets/discord/small_image/](../assets/discord/small_image/) にあります。Discord Developer Portalへ登録し、拡張子を除いたファイル名を画像キーにします。メイン画像のキーは `icon-1` です。

翻訳の編集と検証は [翻訳ガイド](../locales/README.md) を参照してください。
