# ビルドとリリース

[English](maintenance.md) | 日本語

## ビルド

Git、PowerShell 7.6以降、`global.json` で指定した.NET 10 SDK、Visual Studio C++ Build Toolsが必要です。C++ Build Toolsにはx64のビルドツールとWindows SDKを含めてください。RPCの実行には.NET 10デスクトップ ランタイムも必要です。

RPCのルートで実行します。

```powershell
git submodule update --init --recursive
.\scripts\Build-GakumasPresence.ps1 -Version v0.1.0
```

ZIPファイルは `dist/` に出力されます。

Doorstopとゲーム内の.NETランタイムは、ビルド時に `Gakumas-State/build/runtime.json` の設定に従って自動で取得します。ランタイムやライセンスの更新方法は [Stateのビルド手順](https://github.com/sino87/Gakumas-State/blob/main/docs/maintenance.ja.md) を参照してください。

`-IncludeTransitionDiagnostics` を指定するとDobbyも取得します。取得済みのZIPを使う場合は、Doorstopと.NETランタイムのZIPを置いたフォルダーに `dobby.zip` も追加してください。

ライセンス文書は [`licenses/`](../licenses/) にあります。

ZIPファイルを展開したフォルダーで次のコマンドを実行すると、同梱ファイルを検証できます。

```powershell
.\GakumasRpcSetup.exe --verify-package
```

## リリース

GitHub Actionsの「Build release draft」でバージョン番号を指定します。作成されたリリースのドラフトと添付のZIPファイルを確認してから公開してください。

## Discordの画像

キャラクター画像は [`assets/discord/small_image/`](../assets/discord/small_image/) にあります。Discord Developer Portalで画像を登録し、拡張子を除いたファイル名を画像キーに指定します。メイン画像のキーは `icon-1` です。
