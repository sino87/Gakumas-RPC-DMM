# ビルドとリリース

[English](maintenance.md) | 日本語

## ビルド

PowerShell 7.6以降、`global.json` で指定した.NET 10 SDK、Visual Studio C++ Build Tools (x64とWindows SDK)を使います。Stateのソースを、同じ親フォルダの `Gakumas-State` に置いてください。別の場所なら `-StateRoot` で指定できます。

ゲーム内で使う.NET 10ランタイムとDoorstopは、Stateの `build/runtime.json` に記録した公式配布物から取得します。ゲーム外のRPCには.NET 10デスクトップ ランタイムの別途導入が必要です。

```powershell
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

配布ZIPは `dist` に出力されます。State単独版と併用する場合は、両方を同じStateコミットからビルドしてください。

取得済みZIPの利用、同梱ランタイムの更新、共通のライセンス処理はStateの `docs/maintenance.ja.md` を参照してください。診断用の `-IncludeTransitionDiagnostics` を使う場合はDobbyも取得し、取得済みZIPを指定する場合は同じフォルダーへ `dobby.zip` を追加します。

RPC固有のライセンス資料は [`licenses/`](../licenses/) にあります。単一EXEに含める依存を含め、公開時の依存一覧と `packages.json` を照合して資料を同梱します。ZIP展開後は `GakumasRpcSetup.exe --verify-package` でファイルとライセンス資料を検証できます。

読み取りDLLの更新についてはStateの `docs/maintenance.ja.md`、翻訳は [翻訳ガイド](../locales/README.md) を参照してください。

## リリース

GitHubのリポジトリ変数を設定します。

- `GAKUMAS_STATE_REPOSITORY`: Stateの公開リポジトリ (`owner/repo`)
- `GAKUMAS_STATE_COMMIT`: ビルドに使う40桁のコミットSHA

Actionsの「Build release draft」でバージョン番号を入力します。生成されたドラフトと添付ZIPを確認してから公開してください。

## Discordの画像

キャラクター画像は [`assets/discord/small_image/`](../assets/discord/small_image/) にあります。拡張子を除いたファイル名をDeveloper Portalの登録キーに使います。メイン画像のキーは `icon-1` です。
