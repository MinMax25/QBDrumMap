# QBDrumMap 3.0.2

[![MIT License](https://img.shields.io/badge/License-MIT-blue)](LICENSE)
[![.NET 10.0](https://img.shields.io/badge/.NET-10.0-blueviolet)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Avalonia UI 12.2.1](https://img.shields.io/badge/Avalonia%20UI-12.2.1-purple)](https://www.nuget.org/packages/Avalonia/12.2.1)
[![CommunityToolkit.Mvvm 8.4.2](https://img.shields.io/badge/CommunityToolkit.Mvvm-8.4.2-orange)](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2)
[![libMidi 2.1.0](https://img.shields.io/badge/libMidi-2.1.0-teal)](https://www.nuget.org/packages/libMidi/2.1.0)
[![libQBAvalonia 2.0.0](https://img.shields.io/badge/libQBAvalonia-2.0.0-slateblue)](https://www.nuget.org/packages/libQBAvalonia/2.0.0)

QBDrumMapは、音源ごとに異なるMIDIノートの割り当てや奏法を一元管理し、DAW用のドラムマップを作るWindowsアプリです。3.0系は、従来のWPF版QBDrumMapを引き継ぐAvalonia版です。

QBDrumMap is a Windows drum map editor for managing MIDI note assignments and articulations across drum instruments and exporting maps for DAWs. The 3.0 series continues the original WPF application with an Avalonia interface.

![QBDrumMap 3.0.2のプラグイン画面。音源、選択中のキット、ピッチ一覧を表示。 / The Avalonia Plugin page showing instruments, the selected kit, and its pitch list.](QBDrumMap/Resources/Document/Manual/ja/image/plugin-kit-pitch.png)

**目次 | Contents**

- [ダウンロードと動作環境 / Downloads and requirements](#配布と動作環境--downloads-and-requirements)
- [導入・更新・削除 / Install, update, and uninstall](#導入更新アンインストール--install-update-and-uninstall)
- [WPF版からの移行 / Migration from WPF](#wpf版からの手動移行)
- [開発環境 / Build and test](#開発環境の準備)

## 主な機能 / Features

- QBDファイルでプラグイン、キット、ピッチ、パーツ、アーティキュレーションを管理します。
- Studio One用 `.pitchlist`、Cubase用 `.drm`、REAPER用Luaスクリプト、テキスト `.tsv` などを出力できます。
- キット間の奏法の対応を使って、MIDI Format 0／1のファイルを別の音源向けに変換できます。Windows MIDI出力を設定すると、編集中に試聴できます。

- 変換先キット別のMIDIファイルや、基準キットで未割り当てのノートを、Format 0のMIDIファイルとしてDAWなどへドラッグ＆ドロップで出力できます。

- Manage plugins, kits, pitches, parts, and articulations in QBD files.
- Export Studio One `.pitchlist`, Cubase `.drm`, REAPER Lua scripts, and text `.tsv`, among other formats.
- Use articulation mappings between kits to convert MIDI files in Format 0 or 1 for a different instrument. Set up a Windows MIDI output device to audition notes while editing.
- Drag and drop a converted MIDI file for an individual target kit, or notes unassigned in the source kit, into a DAW or another application. Both drag outputs use MIDI Format 0.

Cubaseのスコア表示指定は、Doricoエンジンを採用したCubase 14以降に対応します。Cubase 13以前ではこの指定は無効です。ドラムマップ出力など、ほかの機能の対応条件はスコア表示指定と個別です。

Cubase score-display settings apply to Cubase 14 and later, which use the Dorico engine. Cubase 13 and earlier do not apply these settings. Drum map export and other features have separate compatibility requirements.

## デモ動画 / Demo video

動画では、旧WPF版の画面でQBDrumMapの基本コンセプトとマップ変換・エクスポートの流れを紹介しています。現行Avalonia版の画面と操作は、上の画面例と同梱の操作ガイドで確認できます。

This demo introduces QBDrumMap and its map conversion and export workflow using the earlier WPF interface. For the current Avalonia interface and workflow, see the screenshot above and the bundled user guides.

[![旧WPF版のQBDrumMapデモ動画 / QBDrumMap demo recorded with the earlier WPF interface](https://img.youtube.com/vi/dQjmQkXGzZQ/0.jpg)](https://youtu.be/dQjmQkXGzZQ)

[YouTubeで旧WPF版のデモを見る / Watch the earlier WPF demo on YouTube](https://youtu.be/dQjmQkXGzZQ)

## 配布と動作環境 / Downloads and requirements

3.0.2は、Windows x64向けのフレームワーク依存形式で、次の2種類のZIPで配布します。

Version 3.0.2 is distributed as a framework-dependent Windows x64 release in two ZIP files.

| ZIP | 内容 / Contents |
| --- | --- |
| 本体 / Main application | アプリ、実行時依存ファイル、内蔵の日本語・英語ガイド、サンプル `DrumMap.qbd` / Application, runtime dependencies, bundled Japanese and English guides, and the sample `DrumMap.qbd` |
| 追加言語パック / Optional language packs | 追加7言語の翻訳と操作ガイド。使う言語だけ導入できます。 / UI translations and guides for seven languages. Install the languages you need. |

**必要なもの**：Windows（x64）と、.NET 10 ランタイム（x64）。配布物に.NETランタイムは含みません。「.NET デスクトップ ランタイム 10（x64）」を入れている場合は、その中に含まれています。対応するWindowsの版は、[.NET 10の対応OS](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)に従います。

開発と動作確認はWindows 11（x64）で行っています。Windows 10など、ほかの版のWindowsでは動作を確認していません。

入手先はこのリポジトリのReleasesです。導入時はリリースのバージョンと対象アーキテクチャを確認してください。

**Requirements:** Windows (x64) and the .NET 10 Runtime (x64). The runtime is not included in the download; the .NET Desktop Runtime 10 (x64) also contains it. Supported Windows versions follow the [operating systems supported by .NET 10](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md).

Development and testing are done on Windows 11 (x64). Other Windows versions, including Windows 10, have not been tested.

Download from the Releases page of this repository and check the release version and target architecture before installing.

[GitHub Releases](https://github.com/MinMax25/QBDrumMap/releases) · [.NET 10](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

## 導入・更新・アンインストール / Install, update, and uninstall

1. **導入するには**、本体ZIPを展開し、`QBDrumMap.exe` を実行します。付属の `Resources/` などは展開したときの配置を保ってください。WPF版の設定を引き継ぐ場合は、初回起動前に[手動移行](#wpf版からの手動移行)を行います。Avalonia版3.0.0または3.0.1から更新する場合は手動移行は不要です。
2. **更新するには**、アプリを終了し、自分のQBDファイルと設定をバックアップします。新しい本体ZIPを別のフォルダーに展開し、必要に応じて、その版に対応する追加言語パックを導入してください。設定は同じユーザーの `%APPDATA%\QBDrumMap` に保存されます。
3. **アンインストールするには**、アプリを終了し、残したいQBDファイルや言語パックを別の場所に移してから、アプリのフォルダーを削除します。設定も不要なら `%APPDATA%\QBDrumMap` を削除できます。

1. **To install**, extract the main ZIP and run `QBDrumMap.exe`. Keep `Resources/` and the other bundled files in their extracted locations. To carry over settings from the WPF version, [migrate them manually](#migration-from-wpf) before the first launch. Manual migration is not required when updating from Avalonia version 3.0.0 or 3.0.1.
2. **To update**, close the app and back up your QBD files and settings. Extract the new main ZIP to a separate folder and install any matching optional language packs. Settings for the same Windows user are stored in `%APPDATA%\QBDrumMap`.
3. **To uninstall**, close the app, move any QBD files or language packs you want to keep, and delete the application folder. You can also delete `%APPDATA%\QBDrumMap` if you no longer need your settings.

## サンプルデータ / Sample data

付属の `DrumMap.qbd` は、Addictive Drums 2、BFD3、EZdrummer 3、Superior Drummer 3などのドラムマップ、パーツ、奏法の定義を収録しています。各音源製品は別途用意してください。試すには「ファイル」から「開く」を選びます。編集する場合は、サンプルを別の場所にコピーしてから開いてください。

The bundled `DrumMap.qbd` contains drum maps, parts, and articulation definitions for instruments such as Addictive Drums 2, BFD3, EZdrummer 3, and Superior Drummer 3. You supply the drum instruments separately. Choose **File > Open** to try the sample. To edit it, copy it to a separate location and open that copy.

サンプルに含まれる製品名、キット名、楽器名などは、対応対象を示す目的で使用しています。各名称と商標は、それぞれの権利者に帰属します。

Product, kit, and instrument names in the sample are used to identify the products it supports. Those names and trademarks belong to their respective owners.

## 操作ガイドと言語 / User guides and languages

日本語と英語は本体に含まれます。設定画面で言語を選び、「ヘルプ」から「操作ガイド」を開いてください。選択中の言語にガイドがない場合は英語版を開きます。

Japanese and English are built in. Select a language on the **Setting** page and choose **Help > User Guide**. If a guide is unavailable in the selected language, the app opens the English guide.

| カルチャーコード | 追加言語 / Optional language |
| --- | --- |
| `de-DE` | ドイツ語 / German |
| `es-ES` | スペイン語 / Spanish |
| `fr-FR` | フランス語 / French |
| `ko-KR` | 韓国語 / Korean |
| `pt-BR` | ポルトガル語（ブラジル） / Brazilian Portuguese |
| `zh-CN` | 中国語（簡体字） / Simplified Chinese |
| `zh-TW` | 中国語（繁体字） / Traditional Chinese |

- **導入時は**アプリを終了し、言語パックZIPから必要なカルチャーコードのフォルダーだけをアプリの `Languages/` にコピーします。ドイツ語なら `Languages/de-DE/QBDrumMap.Resources.resx` になるように配置し、起動後に設定画面で選びます。
- **更新・削除時は**アプリを終了し、対象のカルチャーコードのフォルダーだけを置き換えるか削除します。選択中のパックを削除すると、次の起動時に英語に戻り、通知が表示されます。

- **To install a language**, close the app and copy only the desired culture folder from the language pack ZIP into the app's `Languages/` folder. For German, the resource file should be at `Languages/de-DE/QBDrumMap.Resources.resx`. Start the app and select the language on the **Setting** page.
- **To update or remove a language**, close the app and replace or delete only its culture folder. If you remove the selected pack, the app switches to English and shows a notice the next time it starts.

追加言語では、翻訳文の長さにより一部のUI表示が見切れる場合があります。必要に応じて、公開リポジトリの使用中のバージョンのソースをクローンし、利用者自身で表示を調整してビルドできます。

Some UI text in optional languages may be clipped because translations can be longer. You can clone the public source for your version, adjust the layout, and build it yourself.

[言語パックの詳細 / Language pack details](QBDrumMap/Languages/README.md) · [開発環境 / Build and test](#開発環境の準備)

## WPF版からの手動移行

この手順はWPF版からAvalonia版へ移行する場合のものです。QBDと `Setting.toml` の互換性はWPF版2.1.0とAvalonia版3.0.0の組み合わせで確認しました。QBDは双方で読み込み・保存できることを確認しています。改行がLFのQBDは3.0.0で保存するとCRLFになります。初めて開く前にQBDを別の場所へバックアップしてください。

1. WPF版・Avalonia版の両方を終了します。起動中に設定をコピーすると、アプリの終了時に上書きされる場合があります。
2. WPF版の実行ファイルと同じフォルダーにある `Setting.toml` を別の場所へ退避します。Avalonia版の `%APPDATA%\QBDrumMap\Setting.toml` がある場合は、そのファイルも別名で退避します。
3. 追加言語を使う場合は、使用するAvalonia版に対応した言語パックを `Languages/` に先に配置します。未導入のまま起動すると保存済みの言語は英語に戻ります。WPF版のパックをそのまま使えるかは未確認です。
4. WPF版の `Setting.toml` を `%APPDATA%\QBDrumMap` にコピーしてからAvalonia版を起動し、設定とパーツ名辞書を確認します。辞書は設定と一緒に引き継がれ、空の場合は既定の項目が補われます。

プラグインオプションで、必要なMIDI機器が選択され、接続済みと表示されることを確認してください。入力デバイスと入力固定ピッチは `Setting.toml` に、出力デバイスと出力チャンネルはプラグインごとにQBDへ保存されます。出力設定を変更したらQBDを保存してください。付属サンプルのMIDI出力先は未設定です。

1.x系の `Setting.json` は3.0.0では読み込めません。設定とパーツ名辞書は設定画面で入力し直してください。

移行後の確認と復旧の手順は、Avalonia版を起動して「ヘルプ」から「操作ガイド」を開き、目次の「旧版からの移行」を参照してください。

### Migration from WPF

These steps apply when migrating from WPF to Avalonia. QBD and `Setting.toml` compatibility was checked between WPF version 2.1.0 and Avalonia version 3.0.0. Both versions were able to open and save QBD files. Saving a QBD file with LF line endings in 3.0.0 changes them to CRLF. Back up your QBD files before opening them in Avalonia.

1. Close both the WPF and Avalonia versions. If you copy settings while either app is running, the file may be overwritten when it exits.
2. Back up `Setting.toml` from the folder containing the WPF executable. If `%APPDATA%\QBDrumMap\Setting.toml` already exists, back it up separately.
3. If you use an optional language, place the language pack matching your Avalonia version in the new app's `Languages/` folder before launching it. Without that pack, the saved language switches to English. Compatibility with the earlier WPF language packs is unverified.
4. Copy the WPF `Setting.toml` to `%APPDATA%\QBDrumMap`, then launch the Avalonia version and check your settings and Part Name Dictionary. The dictionary is carried over with the settings. An empty dictionary is filled with default entries.

In **Plugin Options**, check that the MIDI devices you need are selected and shown as connected. The input device and fixed input pitch are stored in `Setting.toml`. The output device and channel are saved per plugin in the QBD file. Save the QBD file after changing the output settings. The sample has no MIDI output device selected.

Version 3.0.0 cannot read `Setting.json` from version 1.x. Re-enter your settings and Part Name Dictionary on the **Setting** page.

For post-migration checks and recovery, start the Avalonia version, choose **Help > User Guide**, and open **Moving from earlier versions** in the contents.

## 開発環境の準備

### Build and test

Windows x64で、.NET 10を対象にビルドできる.NET SDKを使います。CLIのMicrosoft.Testing.Platformランナーの選択には.NET SDK 10以降が必要です。下記のNuGet復元・ビルド・テストは.NET SDK 11.0.100で確認しています。

On Windows x64, use a .NET SDK that can target .NET 10. Selecting the Microsoft.Testing.Platform runner on the command line requires .NET SDK 10 or later. The restore, build, and test commands below were verified using .NET SDK 11.0.100. [dotnet test runner configuration](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test)

公開リポジトリをクローンして使う版のタグ（3.0.2は `v3.0.2`）に切り替え、以降のコマンドをリポジトリのルートで実行してください。

Clone the public repository, check out the tag for the version you want (`v3.0.2` for 3.0.2), and run the following commands from the repository root.

```powershell
git clone https://github.com/MinMax25/QBDrumMap.git
cd QBDrumMap
git checkout v3.0.2
```

主な依存はAvalonia 12.2.1、CommunityToolkit.Mvvm 8.4.2、libQBAvalonia 2.0.0、libMidi 2.1.0です。依存はNuGetから復元し、参照と版はプロジェクトファイルで管理しています。

The main dependencies are Avalonia 12.2.1, CommunityToolkit.Mvvm 8.4.2, libQBAvalonia 2.0.0, and libMidi 2.1.0. NuGet restores the dependencies declared in the project files. [アプリのプロジェクト / App project](QBDrumMap/QBDrumMap.csproj) · [開発者向け概要 / Developer overview](docs/Overview.md)

```powershell
dotnet restore QBDrumMap.sln --source https://api.nuget.org/v3/index.json
dotnet build QBDrumMap.sln -c Debug --no-restore
dotnet build QBDrumMap.sln -c Release --no-restore
```

ソリューションにはアプリ本体とxUnit v3のテストプロジェクトが1つずつあります。ルートの `global.json` が `dotnet test` のランナーをMicrosoft.Testing.Platformに設定します。上記のビルド後、同じディレクトリで次を実行します。

The solution contains one app project and one xUnit v3 test project. The root `global.json` selects Microsoft.Testing.Platform for `dotnet test`. After building, run these commands in the same directory. [テストプロジェクト / Test project](tests/QbdTests/UnitTest.csproj) · [global.json](global.json)

```powershell
dotnet test --project tests/QbdTests/UnitTest.csproj -c Debug --no-build
dotnet test --project tests/QbdTests/UnitTest.csproj -c Release --no-build
```

## 開発資料 / Development documentation

- [開発者向け概要と依存関係 / Overview and dependencies](docs/Overview.md)
- [アーキテクチャ / Architecture](docs/Architecture.md)
- [ページ遷移とページの寿命 / Navigation and page lifetime](docs/Navigation.md)
- [設定の読み書き / Settings](docs/Settings.md)
- [ローカライズと言語パック / Localization and language packs](docs/Localization.md)
- [使用アイコン一覧 / Icon reference](docs/IconList.md)

## ライセンスと免責 / License and disclaimer

QBDrumMap自身はMITライセンスの無償ソフトウェアです（Copyright (c) 2025-2026 Min Max）。同梱・使用している第三者のライブラリや素材はこのMITライセンスの対象ではなく、それぞれの条件が適用されます。第三者ライブラリの条件は[第三者通知](QBDrumMap/Resources/ThirdPartyNotices.txt)に掲載しています。QBDrumMapのライセンス本文は「ヘルプ」から「QBDrumMapについて」でも確認できます。

QBDrumMap itself is free software under the MIT License (Copyright (c) 2025-2026 Min Max). That license does not cover bundled third-party libraries and assets, which remain subject to their own terms. The terms for third-party libraries are listed in the [Third-Party Notices](QBDrumMap/Resources/ThirdPartyNotices.txt). The QBDrumMap license is also available under **Help > About QBDrumMap**.

This product includes DNG technology under license by Adobe Systems Incorporated.

利用者は自己の責任と費用で本ソフトウェアを利用するものとし、作者・提供者は不具合や利用によって生じた損害について責任を負いません。提供は予告なく終了することがあります。

Use this software at your own risk and expense. The author and provider assume no responsibility for defects or damages arising from use of the software. Distribution may end without prior notice.

[ライセンス本文 / License text](LICENSE) · [第三者通知 / Third-Party Notices](QBDrumMap/Resources/ThirdPartyNotices.txt)
