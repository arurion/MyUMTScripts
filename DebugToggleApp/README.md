# DebugToggleApp

UNDERTALEのデバッグ機能を選択して強制有効化する独立ツールです。UndertaleModToolスクリプト `NoDebugFlag_DebugFunctionsToggle.csx` のスタンドアロン版で、CorruptorAppの「デバッグ機能」タブと同じ項目一覧（`CorruptorApp/DebugCatalog.cs`）とツリー部品・スタイルを共有しています。GUIはAvalonia UIです。

`global.debug` は立てず、選択したコード内の `if (global.debug == 1)` を `if (true)` に書き換えるため、デバッグモード全体にはならず、選んだ機能だけが有効になります。

## できること

- ガスターのフォロワー出現、壁抜け、部屋ワープ、どこでもセーブ、次元ボックス、ショップ／ボス戦のデバッグキーなど93項目の選択式有効化
- カテゴリ単位の一括チェック（三状態表示）、展開・折りたたみ、キーボード操作
- 実行時に保存ダイアログで出力先を選択（既定ファイル名は `<元の名前>_debug.win`）
- 生成前に原本バックアップを `~/.cache/UndertaleCorruptor/original/` に保持（CorruptorAppと共通）
- 入力と出力が同じパスなら中止（原本上書き防止）
- 生成は非同期で、生成中も画面が固まらない
- GUIなしで生成するCLIモード

## ビルド

.NET 10 SDKが必要です。UndertaleModToolを、このリポジトリと同じ階層にサブモジュール込みでcloneしてください。

```bash
git clone --recurse-submodules https://github.com/UnderminersTeam/UndertaleModTool.git
cd MyUMTScripts/DebugToggleApp
dotnet build -c Release   # Windows / Linux 共通
```

想定する配置は次の通りです。

```text
.
├── MyUMTScripts/
│   ├── CorruptorApp/
│   └── DebugToggleApp/
└── UndertaleModTool/
    └── UndertaleModLib/
```

## CLIモード（GUIなし生成）

```bash
dotnet DebugToggleApp.dll --list-debug
dotnet DebugToggleApp.dll --input data_original.win --output data.win --debug 0,5,12
dotnet DebugToggleApp.dll --input data_original.win --output data.win --debug-all
```

- 既存の出力は `--force` なしでは上書きしません
- 生成後は出力を再読み込みして検証します

## ライセンス

DebugToggleAppは、GNU General Public License v3.0（GPL-3.0）のもとで配布します。詳細は[LICENSE](LICENSE)を参照してください。

DebugToggleAppはGPL-3.0で配布されているUndertaleModToolの`UndertaleModLib`を参照しています。UndertaleModToolおよびUndertaleModLibの著作権は、それぞれの権利者に帰属します。
