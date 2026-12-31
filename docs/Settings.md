# 設定

設定の保存先と項目、TOMLの読み書き、バックアップの扱いを説明します。 [アーキテクチャ](Architecture.md)

## 保存先と内容

保存先は `%APPDATA%\QBDrumMap\Setting.toml`（`App.SettingFilePath`。フォルダ名はアセンブリ名）。実行ディレクトリではなく、ユーザーが通常書き込める場所にしています。ファイルは存在しなくてもよく、保存時にフォルダごと作成されます。

`AppSettings` がTOMLへ保存する値を定義し、`SettingService.Load` が読み込んだ値を現在の設定に反映します。プロパティの正本はモデルです。 [AppSettings.cs](../QBDrumMap/Models/AppSettings.cs)

| 領域 | プロパティと既定値 |
| --- | --- |
| 表示と言語 | `BaseTheme` は `Dark`、`ThemeColor` は `Steel`、`Language` は `en-US` |
| 起動 | `StartUpPage` は `PluginPage`、`IsOpenTheLastFileOpened` は `true`、`LastOpenedFilePath` は空文字 |
| 画面・インポート | `IsPartScoreViewExtended` は `false`、`IsPartComparisonPaneOpen` は `false`、`PartComparisonPaneWidth` は `440`、`LastImportFilePath` は空文字 |
| ドラムマップ出力 | `UseArticulationPitchName` と `UseArticulation` は `true` |
| 出力先 | `ExportStudioOneDefaultPath`、`ExportCubaseDefaultPath`、`ExportReaperDefaultPath`、`ExportTextDefaultPath`、`ExportCubaseBaseOnDefaultPath`、`ExportNoteMapperDefaultPath`、`ExportQBDrummerDefaultPath` は空文字 |
| MIDI・Cubase | `ConvertMIDIFormat` は `Format1`、`CubaseInstallPath` と `MidiInDevice` は空文字、`MidiInFixedPitch` は `-1` |
| パーツ名辞書 | `PartNameDictionary` のモデル初期値は空のリスト。読み込み後に空なら既定の項目を登録 |

アクセント色は23色で、空または一覧にない値は読み込み時に `Steel` に正規化されます。起動ページの旧設定値 `Page1`〜`Page5` は、順に `PluginPage`、`PartsPage`、`ArticulationsPage`、`ExportPage`、`ConvertMidiPage` に読み替えます。MIDI出力デバイスと出力チャンネルはプラグインごとにQBDへ保存します。

enumはTOMLに名前の文字列で保存します（例 `BaseTheme = "Dark"`）。定義済みの名前だけを読み込みます。

手動移行と復旧の手順は操作ガイドにあります。アプリを起動して「ヘルプ」から「ドキュメント」を開き、目次の「旧版からの移行」を参照してください。

## 責務

- `AppSettings`：保存される値だけを持ちます。
- `SettingService`：現在の設定値の保持、テーマ・言語の適用、読み込み結果の `SettingLoadReport` への変換を担当します。
- `TomlSettingStore<AppSettings>`：ファイルの読み書き（共通ライブラリ）。DIには `App.ConfigureServices` で手動登録します。
- `StartupNotice`：異常の通知文言とダイアログを担当します。

## 読み込み（起動時）

設定の読み込みは、メインウィンドウの生成前に `App` が `ISettingService.Load()` を呼んで行います。結果は次のとおりです。

| 状況 | ストアの結果 | 起動 | 通知 |
|---|---|---|---|
| ファイルなし（初回起動など） | `FileNotFound` | 既定値で継続 | なし |
| 正常 | `Loaded` | 継続 | なし |
| 内容が不正（TOML構文エラー、型・enum値の不一致、不正なUTF-8） | `Invalid` | 既定値で継続。**原本をバックアップ** | あり（バックアップ先を含む） |
| 読み取り不能（アクセス拒否・I/Oエラー） | 例外（`SettingReadException`） | **中止** | あり |
| バックアップ失敗 | 例外（`SettingBackupException`） | **中止** | あり |
| 予期しない例外 | — | **中止** | あり（読み込めなかった扱い） |

起動を中止する場合は、ホストを破棄して設定を保護します。終了時に保存（上書き）されないようにし、エラーダイアログだけを表示します。

言語コードだけが不正な場合の扱いは [Localization](Localization.md) を参照してください。

## バックアップ

内容が不正だったときは、既定値で起動する前に原本のバイト列をそのままバックアップします。

- ファイル名：`Setting.toml.{yyyyMMdd-HHmmss}.bak`（同じ場所）です。
- 名前が衝突した場合は `-2`、`-3` ... と連番を付けます。既存のバックアップは上書きしません。
- 連番を100回試しても空きがない、または書き込めない場合は `SettingBackupException` とし、既定値では起動しません。

## 保存（終了時）

アプリ終了時は `ShutdownCoordinator` が `ISettingService.Save()` を呼びます。

- 設定の読み込みが完了していない場合は保存しません。既定値で原本を上書きしないためです。
- 一時ファイルへ書き切ってから置き換えるため、保存に失敗しても既存の設定ファイルは保存前の内容のまま残ります。
- 保存に失敗した場合は `SettingSaveException` となり、アプリは終了を止めずに、失敗をダイアログで通知します。通知自体を表示できなかった場合は、トレースへ記録して終了処理を続けます。

## テスト

ストアの読み書き、言語のフォールバック、起動通知、アクセント色、WPF版2.1.0の設定移行を自動テストで確認します。 [テストソース](../tests/QbdTests/)
