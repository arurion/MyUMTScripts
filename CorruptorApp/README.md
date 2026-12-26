# CorruptorApp

UNDERTALEチートバグ動画向けのスタンドアロンGUIです。GUIはAvalonia UIで、ツリーはWinFile風フラットツリー（1px枝線・固定行高・キーボード操作）です。

## 構成

```text
MyUMTScripts/
├── UndertaleCorruptor.Core/  # エンジン・デバッグカタログ・CLI・保存場所（Avalonia依存なし）
├── Shared/                   # WinFileTree・ClassicTreeStyles・App（両アプリ共有）
├── CorruptorApp/             # 薄いUI + Program.cs
└── DebugToggleApp/           # デバッグ機能だけの独立版
```

## できること

- スプライト、背景、BGM/SE、フォント、イベント、パス、ルーム配置などのシャッフル／崩壊（既定13項目）
- テキストは `textdata_ja` / `textdata_en` の制御トークン骨格を固定し、本文断片だけをシャッフル
- 戦闘・物理系4項目（通常エンカウント編成、敵ステータス・報酬、弾幕物理、ソウル物理）は既定オフで、選んだときだけ有効
- Seedと全体Powerの指定、項目ごとのPower調整
- 「デバッグ機能」タブで、global.debugを立てずに選択したデバッグ機能だけを強制有効化（全139項目・安定ID、独立版はDebugToggleApp）
- 生成前に原本バックアップを保持し、入力＝出力なら中止。書き込みはアトミック
- 生成は非同期で、生成中も画面が固まらない
- テスト起動／本番用コピー作成＋起動、Box64経由起動の切り替え
- GUIなしで生成するCLIモード

## ビルド

.NET 10 SDKが必要です。UndertaleModToolを、このリポジトリと同じ階層にサブモジュール込みでcloneしてください。

```bash
git clone --recurse-submodules https://github.com/UnderminersTeam/UndertaleModTool.git
cd MyUMTScripts/CorruptorApp
dotnet build -c Release   # Windows / Linux 共通
```

## CLIモード（GUIなし生成）

```bash
dotnet CorruptorApp.dll --input data_original.win --output data.win --seed 0 --power 0.6
dotnet CorruptorApp.dll --list-options
dotnet CorruptorApp.dll --input data_original.win --output data.win --only ShuffleSprites,ProtectFrisk --power-for ShuffleSprites=0.8
dotnet CorruptorApp.dll --list-debug
dotnet CorruptorApp.dll --input data_original.win --output data.win --debug boss.asriel_star_s,battle.turn_end_space
dotnet CorruptorApp.dll --input data_original.win --output data.win --debug-all
```

- `--only` なし時は既定13項目のみ有効です。戦闘・物理系4項目は `--only` / `--power-for` で明示指定したときだけ有効になります
- `--debug` は安定ID指定です（旧・番号指定は廃止）。`--debug` だけでは既定13項目のコラプトも実行されるため、デバッグのみ適用するには `--debug-only` を付けます
- `--only` 指定時は、指定しなかった項目（`ProtectFrisk` 含む）は無効になります
- 入力と出力が同じパスなら中止します。既存の出力は `--force` なしでは上書きしません
- 生成後は出力を再読み込みして検証し（`--no-verify` で省略可）、`<出力>.settings.txt` に条件を残します（`--no-settings` で省略可）

## 保存場所

OSの標準フォルダを使います（設定タブ「起動・出力設定」にも実パスと「フォルダを開く」ボタンがあります）。旧バージョンの保存場所にあるファイルは移動・削除しません。

- 設定: 設定フォルダの `UndertaleCorruptor/settings.json`（Linux: `~/.config/`、Windows: `%APPDATA%\`）
- 履歴ログ: データフォルダの `UndertaleCorruptor/history.log`（Linux: `~/.local/share/`、Windows: `%LOCALAPPDATA%\`）
- 原本バックアップ: データフォルダの `UndertaleCorruptor/original/`（来歴は隣の `.txt`）
- 生成キャッシュ: キャッシュフォルダの `UndertaleCorruptor/corrupt_seed{seed}.win`（Linux: `~/.cache/`）
- 条件記録: `<出力>.settings.txt`（GUI / CLI共通）

## 検証状況

- Linux (x86_64): 両アプリのビルド、Avalonia GUI起動と描画を確認
- CLI: `--debug-all`（139項目／121ブロック、警告0）、単体ID指定、全テキストシャッフル、戦闘・物理系4項目、既定Seed 0生成と再読み込み検証を確認
- Windows実機: 旧構成でGUI起動と生成を確認（Core分離後は未確認）

## 未検証

- 実ゲームでの起動・プレイ確認（テキストシャッフル、戦闘・物理系）
- Native AOT（linux-arm64）ビルドと実行
- Termux実機でのGUI操作、録画、編集までの一連の流れ

## ライセンス

CorruptorAppは、GNU General Public License v3.0（GPL-3.0）のもとで配布します。詳細は[LICENSE](LICENSE)を参照してください。

CorruptorAppはGPL-3.0で配布されているUndertaleModToolの`UndertaleModLib`を参照しています。UndertaleModToolおよびUndertaleModLibの著作権は、それぞれの権利者に帰属します。
