# QBDrumMap 開発者向け概要

QBDrumMapは、ドラム音源のピッチや奏法をQBDファイルで管理し、DAW用ドラムマップの出力やMIDIファイルの変換を行うWindowsアプリケーションです。3.x系では、従来のQBDrumMapの編集・変換機能をAvaloniaの画面で利用できます。導入・移行・ビルド手順はルートREADMEにあります。 [README](../README.md)

## 主な処理と入口

| 領域 | 実装 |
| --- | --- |
| QBDの読み込み・保存 | [`ShellViewModel`](../QBDrumMap/ViewModels/ShellViewModel.cs) がファイル操作と未保存の確認を扱い、[`MapData`](../QBDrumMap/Class/MapModels/MapData.cs) がデータを保持して読み書きします |
| プラグイン、パーツ、アーティキュレーションの編集 | 対応するViewModelがデータの操作と選択状態を扱います。 [ViewModels](../QBDrumMap/ViewModels/) |
| ドラムマップとMIDIの入出力 | [`ExportViewModel`](../QBDrumMap/ViewModels/ExportViewModel.cs) と [`ConvertMidiViewModel`](../QBDrumMap/ViewModels/ConvertMidiViewModel.cs) が出力・変換を調整します |
| MIDI機器 | [`MidiService`](../QBDrumMap/Services/MidiService.cs) がWindows MIDI入出力を扱います。出力先の接続は [`MidiOutHub`](../QBDrumMap/Services/MidiOutHub.cs) が共有し、比較ペインの試聴は [`MidiAuditionService`](../QBDrumMap/Services/MidiAuditionService.cs) が扱います |
| 設定、ページ遷移、ローカライズ | [設定](Settings.md)、[ページ遷移](Navigation.md)、[ローカライズ](Localization.md) |

## 依存関係

アプリとテストのターゲットは `net10.0-windows7.0` です。これはプロジェクトファイル上のターゲットで、配布時のWindows対応バージョンはリリース案内で確認してください。

| 役割 | アプリ本体の直接参照 |
| --- | --- |
| UIとスタイル | Avalonia、Avalonia.Desktop、Avalonia.Themes.Fluent、Avalonia.Controls.ColorPicker 各12.2.1 |
| DataGrid・Behavior | Avalonia.Controls.DataGrid 12.1.2、Xaml.Behaviors.Avalonia 12.2.0 |
| 起動ホストとMVVM | Microsoft.Extensions.Hosting 11.0.0、CommunityToolkit.Mvvm 8.4.2 |
| 共通UI・設定ストア・ローカライズ | libQBAvalonia 2.0.0 |
| MIDI処理 | libMidi 2.1.0 |
| その他 | Avalonia.Desktopの依存であるTmds.DBus.Protocol 0.95.2をアプリ側で直接参照 |

パッケージはNuGetから復元します。テストプロジェクトはxUnit v3とAvalonia.Headlessを使用します。版の正本は各プロジェクトファイルです。 [アプリ](../QBDrumMap/QBDrumMap.csproj) · [テスト](../tests/QbdTests/UnitTest.csproj) · [開発環境の準備](../README.md#開発環境の準備)

## 関連資料

- [アーキテクチャ](Architecture.md)
- [ページ遷移とページの寿命](Navigation.md)
- [設定の読み書き](Settings.md)
- [ローカライズ](Localization.md)
- [使用アイコン一覧](IconList.md)
