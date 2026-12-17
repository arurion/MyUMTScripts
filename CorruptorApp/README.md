# CorruptorApp

UNDERTALEチートバグ動画向けに、UndertaleModToolのスクリプトとして作っていたCustom Corruptorを、Eto.FormsでスタンドアロンGUI化したものです。

PC故障後、Android端末のTermux + PRoot Ubuntu ARM64で開発していました。2026-12-17に会話ログから最終版`Program.cs`を復元し、Muse環境（x86_64 Linux、.NET SDK 10.0.405）でテストビルド成功を確認しています。

## できること

- スプライト、背景、BGM/SE、テキスト、フォント、イベント、パス、ルーム配置などのシャッフル／崩壊
- Seedと全体Powerの指定、項目ごとのPower調整
- 入力`.win`とUNDERTALEランナーのファイルピッカー
- 一時フォルダへの生成とテスト起動
- 本番用フォルダを作成しての起動
- Box64経由起動の切り替え
- GUIなしでSeed/Power/項目を指定して生成するCLIモード
- 入力ファイル、ランナー、保存先などの設定永続化

## ビルド

.NET 10 SDKが必要です。UndertaleModToolを、このリポジトリと同じ階層にサブモジュール込みでcloneしてください。

```bash
git clone --recurse-submodules https://github.com/UnderminersTeam/UndertaleModTool.git
cd MyUMTScripts/CorruptorApp
dotnet build -m:1 /p:BuildInParallel=false /nr:false
```

想定する配置は次の通りです。

```text
.
├── MyUMTScripts/
│   └── CorruptorApp/
└── UndertaleModTool/
    └── UndertaleModLib/
```

PRoot環境では、必要に応じて次の環境変数を設定してください。

```bash
export DOTNET_GCHeapHardLimit=1C0000000
export DOTNET_gcServer=0
export DOTNET_EnableDiagnostics=0
```

## CLIモード（GUIなし生成）

Termux等でGUI操作を挟まずに生成できます。既定は全項目有効・Seed 0・Power 0.6で、GUIの初期値と同じです。

```bash
dotnet CorruptorApp.dll --input data_original.win --output data.win --seed 0 --power 0.6
dotnet CorruptorApp.dll --list-options
dotnet CorruptorApp.dll --input data_original.win --output data.win --only ShuffleSprites,ProtectFrisk --power-for ShuffleSprites=0.8
```

- `--only` / `--disable` / `--power-for 項目=0〜1` で項目と個別Powerを指定できます
- 入力と出力が同じパスなら中止します。既存の出力は `--force` なしでは上書きしません
- 生成後は出力を再読み込みして検証し（`--no-verify` で省略可）、`<出力>.settings.txt` にSeed/Power/有効項目を残します（`--no-settings` で省略可）

## 未検証

- Steam／Proton ARM互換経由でのUNDERTALE実データ起動
- Termux実機でのGUI操作、録画、編集までの一連の流れ

## ライセンス

CorruptorAppは、GNU General Public License v3.0（GPL-3.0）のもとで配布します。詳細は[LICENSE](LICENSE)を参照してください。

CorruptorAppはGPL-3.0で配布されているUndertaleModToolの`UndertaleModLib`を参照しています。UndertaleModToolおよびUndertaleModLibの著作権は、それぞれの権利者に帰属します。
