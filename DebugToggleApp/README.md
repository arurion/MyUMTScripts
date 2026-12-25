# DebugToggleApp

UNDERTALEのデバッグ機能を選択して強制有効化する独立ツールです。エンジンとデバッグカタログは `UndertaleCorruptor.Core`、ツリー部品とスタイルは `Shared/` をCorruptorAppと共有しています。GUIはAvalonia UIです。

`global.debug` は立てず、選択した機能の判定だけを有効化するため、デバッグモード全体にはならず、選んだ機能だけが有効になります。複合ブロック内の個別キーや、波括弧なし単文の判定も分離して扱えます。

## できること

- ガスターのフォロワー出現、壁抜け、部屋ワープ、どこでもセーブ、四次元ボックス、ショップ／ボス戦のデバッグキーなど全139項目の選択式有効化
- カテゴリ単位の一括チェック（三状態表示）、展開・折りたたみ、キーボード操作
- 実行時に保存ダイアログで出力先を選択（既定ファイル名は `<元の名前>_debug.win`）
- 生成前に原本バックアップをデータフォルダの `UndertaleCorruptor/original/` に保持（CorruptorAppと共通、来歴は隣の `.txt`）
- 入力と出力が同じパスなら中止（原本上書き防止）。書き込みはアトミック
- 生成は非同期で、生成中も画面が固まらない
- GUIなしで生成するCLIモード

## ビルド

.NET 10 SDKが必要です。UndertaleModToolを、このリポジトリと同じ階層にサブモジュール込みでcloneしてください。

```bash
git clone --recurse-submodules https://github.com/UnderminersTeam/UndertaleModTool.git
cd MyUMTScripts/DebugToggleApp
dotnet build -c Release   # Windows / Linux 共通
```

## CLIモード（GUIなし生成）

```bash
dotnet DebugToggleApp.dll --list-debug
dotnet DebugToggleApp.dll --input data_original.win --output data.win --debug boss.asriel_star_s,battle.turn_end_space
dotnet DebugToggleApp.dll --input data_original.win --output data.win --debug-all
```

- `--debug` は安定ID指定です（旧・番号指定は廃止）
- 既存の出力は `--force` なしでは上書きしません
- 生成後は出力を再読み込みして検証し（`--no-verify` で省略可）、`<出力>.settings.txt` に条件を残します（`--no-settings` で省略可）
- 履歴ログはデータフォルダの `UndertaleCorruptor/history.log` に追記されます（Linux: `~/.local/share/`、Windows: `%LOCALAPPDATA%\`）

## ライセンス

DebugToggleAppは、GNU General Public License v3.0（GPL-3.0）のもとで配布します。詳細は[LICENSE](LICENSE)を参照してください。

DebugToggleAppはGPL-3.0で配布されているUndertaleModToolの`UndertaleModLib`を参照しています。UndertaleModToolおよびUndertaleModLibの著作権は、それぞれの権利者に帰属します。
