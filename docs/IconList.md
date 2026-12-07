# 使用アイコン一覧

アプリ固有のUIアイコン24種類を、AvaloniaのGeometryリソースとして定義します。 [QBDrumMapIcons.axaml](../QBDrumMap/Styles/QBDrumMapIcons.axaml)

## 表示方法

- [`App.axaml`](../QBDrumMap/App.axaml) でアイコンのリソース辞書を読み込む。
- `PathIcon` に `Classes="QBIcon"` を指定する。 [`Controls.axaml`](../QBDrumMap/Styles/Controls.axaml) の `PathIcon.QBIcon` では、24×24のCanvasをViewboxで拡縮し、図形の外接矩形ではなく設計枠を基準に描画する。ページ見出しでは `PageIcon` クラスも指定する。
- ナビゲーションでは [`ShellViewModel.cs`](../QBDrumMap/ViewModels/ShellViewModel.cs) でキーを割り当て、[`NavMenuItem.cs`](../QBDrumMap/ViewModels/NavMenuItem.cs) がGeometryを取得し、[`ShellWindow.axaml`](../QBDrumMap/Views/ShellWindow.axaml) のPathIconにバインドする。
- 表示サイズはDIP単位です。14、16、18、22、24 DIPの正方形表示枠を使用します。

## 一覧

画像は、[QBDrumMapIcons.axaml](../QBDrumMap/Styles/QBDrumMapIcons.axaml) のGeometryを48×48pxの枠に描画した資料用です。枠と配色は資料用で、アプリでの色や大きさはテーマと表示サイズによります。Geometryを変更した場合は画像も作り直してください。

| No. | 画像 | 用途 | リソースキー | 表示サイズ（DIP） | 参照ファイル |
| ---: | :---: | --- | --- | ---: | --- |
| 01 | ![追加](images/icons/QBDrumMapAddIcon.png) | 追加 | `QBDrumMapAddIcon` | 18 | `KitPanel.axaml`、`PartPanel.axaml`、`PartsPage.axaml`、`PluginPage.axaml`、`SettingPage.axaml` |
| 02 | ![削除](images/icons/QBDrumMapDeleteIcon.png) | 削除 | `QBDrumMapDeleteIcon` | 18 | `KitPanel.axaml`、`PartPanel.axaml`、`PartsPage.axaml`、`PluginPage.axaml`、`SettingPage.axaml` |
| 03 | ![先頭へ移動](images/icons/QBDrumMapMoveTopIcon.png) | 先頭へ移動 | `QBDrumMapMoveTopIcon` | 18 | `ArticulationsPage.axaml`、`KitPanel.axaml`、`KitPitchesPanel.axaml`、`PartPanel.axaml`、`PartsPage.axaml`、`PluginPage.axaml` |
| 04 | ![上へ移動](images/icons/QBDrumMapMoveUpIcon.png) | 上へ移動 | `QBDrumMapMoveUpIcon` | 18 | `ArticulationsPage.axaml`、`KitPanel.axaml`、`KitPitchesPanel.axaml`、`PartPanel.axaml`、`PartsPage.axaml`、`PluginPage.axaml` |
| 05 | ![下へ移動](images/icons/QBDrumMapMoveDownIcon.png) | 下へ移動 | `QBDrumMapMoveDownIcon` | 18 | `ArticulationsPage.axaml`、`KitPanel.axaml`、`KitPitchesPanel.axaml`、`PartPanel.axaml`、`PartsPage.axaml`、`PluginPage.axaml` |
| 06 | ![末尾へ移動](images/icons/QBDrumMapMoveBottomIcon.png) | 末尾へ移動 | `QBDrumMapMoveBottomIcon` | 18 | `ArticulationsPage.axaml`、`KitPanel.axaml`、`KitPitchesPanel.axaml`、`PartPanel.axaml`、`PartsPage.axaml`、`PluginPage.axaml` |
| 07 | ![ファイル・フォルダー選択](images/icons/QBDrumMapOpenFolderIcon.png) | ファイル・フォルダー選択 | `QBDrumMapOpenFolderIcon` | 18 | `ConvertMidiPage.axaml`、`SettingPage.axaml` |
| 08 | ![辞書のリセット](images/icons/QBDrumMapResetIcon.png) | 辞書のリセット | `QBDrumMapResetIcon` | 18 | `SettingPage.axaml` |
| 09 | ![Articulation検索](images/icons/QBDrumMapSearchIcon.png) | Articulation検索 | `QBDrumMapSearchIcon` | 14 | `ButtonArticulation.axaml` |
| 10 | ![設定値のクリア](images/icons/QBDrumMapClearIcon.png) | 設定値のクリア | `QBDrumMapClearIcon` | 14 | `ButtonArticulation.axaml`、`PartPanel.axaml` |
| 11 | ![Articulation選択確定](images/icons/QBDrumMapConfirmSelectionIcon.png) | Articulation選択確定 | `QBDrumMapConfirmSelectionIcon` | 16 | `SearchArticulation.axaml` |
| 12 | ![全チェック](images/icons/QBDrumMapCheckAllIcon.png) | 全チェック | `QBDrumMapCheckAllIcon` | 18 | `ConvertMidiPage.axaml`、`ExportPage.axaml` |
| 13 | ![全チェック解除](images/icons/QBDrumMapUncheckAllIcon.png) | 全チェック解除 | `QBDrumMapUncheckAllIcon` | 18 | `ConvertMidiPage.axaml`、`ExportPage.axaml` |
| 14 | ![範囲選択](images/icons/QBDrumMapSelectRangeIcon.png) | 範囲選択 | `QBDrumMapSelectRangeIcon` | 18 | `ConvertMidiPage.axaml`、`ExportPage.axaml` |
| 15 | ![全グループ展開](images/icons/QBDrumMapExpandAllIcon.png) | 全グループ展開 | `QBDrumMapExpandAllIcon` | 18 | `ConvertMidiPage.axaml`、`ExportPage.axaml` |
| 16 | ![全グループ折りたたみ](images/icons/QBDrumMapCollapseAllIcon.png) | 全グループ折りたたみ | `QBDrumMapCollapseAllIcon` | 18 | `ConvertMidiPage.axaml`、`ExportPage.axaml` |
| 17 | ![Pluginページ](images/icons/QBDrumMapPluginIcon.png) | Pluginページ | `QBDrumMapPluginIcon` | 24 | `PluginPage.axaml`、`ShellViewModel.cs` |
| 18 | ![Partsページ](images/icons/QBDrumMapPartsIcon.png) | Partsページ | `QBDrumMapPartsIcon` | 24 | `PartsPage.axaml`、`ShellViewModel.cs` |
| 19 | ![Articulationsページ](images/icons/QBDrumMapArticulationsIcon.png) | Articulationsページ | `QBDrumMapArticulationsIcon` | 24 | `ArticulationsPage.axaml`、`ShellViewModel.cs` |
| 20 | ![Exportページ](images/icons/QBDrumMapExportIcon.png) | Exportページ | `QBDrumMapExportIcon` | 24 | `ExportPage.axaml`、`ShellViewModel.cs` |
| 21 | ![Convert MIDIページ](images/icons/QBDrumMapConvertMidiIcon.png) | Convert MIDIページ | `QBDrumMapConvertMidiIcon` | 24 | `ConvertMidiPage.axaml`、`ShellViewModel.cs` |
| 22 | ![発音確認](images/icons/QBDrumMapPlayNoteIcon.png) | 発音確認 | `QBDrumMapPlayNoteIcon` | 22 | `ButtonSound.axaml` |
| 23 | ![メニュー開閉](images/icons/QBDrumMapMenuIcon.png) | メニュー開閉 | `QBDrumMapMenuIcon` | 24 | `ShellWindow.axaml` |
| 24 | ![Settingページ](images/icons/QBDrumMapSettingsIcon.png) | Settingページ | `QBDrumMapSettingsIcon` | 24 | `SettingPage.axaml`、`ShellViewModel.cs` |

No. 17〜21および24は、ページ見出しとナビゲーションの両方で使用します。

## 対象外

- libQBAvaloniaが管理するダイアログ系アイコン。
- Expanderの開閉記号など、コントロールテンプレートに属する記号。
- アプリケーションアイコン（`QB.ico`）や国旗画像など、GeometryによるUI操作アイコンとは別の画像資産。
