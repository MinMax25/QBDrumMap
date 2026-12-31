# QBDrumMap 3.1.0

[English](README.md) | **日本語**

[![MIT License](https://img.shields.io/badge/License-MIT-blue)](LICENSE)
[![.NET 10.0](https://img.shields.io/badge/.NET-10.0-blueviolet)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Avalonia UI 12.2.1](https://img.shields.io/badge/Avalonia%20UI-12.2.1-purple)](https://www.nuget.org/packages/Avalonia/12.2.1)
[![CommunityToolkit.Mvvm 8.4.2](https://img.shields.io/badge/CommunityToolkit.Mvvm-8.4.2-orange)](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2)
[![libMidi 2.1.0](https://img.shields.io/badge/libMidi-2.1.0-teal)](https://www.nuget.org/packages/libMidi/2.1.0)
[![libQBAvalonia 2.0.0](https://img.shields.io/badge/libQBAvalonia-2.0.0-slateblue)](https://www.nuget.org/packages/libQBAvalonia/2.0.0)

QBDrumMapは、音源ごとに異なるMIDIノートの割り当てや奏法を一元管理し、DAW用のドラムマップを作るWindowsアプリです。3.x系は、従来のWPF版QBDrumMapを引き継ぐAvalonia版です。

![QBDrumMap 3.1.0のプラグイン画面。音源、選択中のキット、ピッチ一覧を表示。](QBDrumMap/Resources/Document/Manual/ja/image/plugin-kit-pitch.png)

**目次**

- [ダウンロードと動作環境](#配布と動作環境)
- [導入・更新・削除](#導入更新アンインストール)
- [WPF版からの移行](#wpf版からの手動移行)
- [開発環境](#開発環境の準備)

## 主な機能

- QBDファイルでプラグイン、キット、ピッチ、パーツ、アーティキュレーションを管理します。
- **パーツ**ページの比較ペインで、基準キットと別のキットのピッチをベロシティを指定して聴き比べ（Ctrl+クリックで基準の音）、選択中のアーティキュレーションをその場で割り当て・解除できます。
- Studio One用 `.pitchlist`、Cubase用 `.drm`、REAPER用Luaスクリプト、テキスト `.tsv` などを出力できます。
- キット間の奏法の対応を使って、MIDI Format 0／1のファイルを別の音源向けに変換できます。Windows MIDI出力を設定すると、編集中に試聴できます。

- 変換先キット別のMIDIファイルや、基準キットで未割り当てのノートを、Format 0のMIDIファイルとしてDAWなどへドラッグ＆ドロップで出力できます。

Cubaseのスコア表示指定は、Doricoエンジンを採用したCubase 14以降に対応します。Cubase 13以前ではこの指定は無効です。ドラムマップ出力など、ほかの機能の対応条件はスコア表示指定と個別です。

## デモ動画

動画では、旧WPF版の画面でQBDrumMapの基本コンセプトとマップ変換・エクスポートの流れを紹介しています。現行Avalonia版の画面と操作は、上の画面例と同梱の操作ガイドで確認できます。

[![旧WPF版のQBDrumMapデモ動画](https://img.youtube.com/vi/dQjmQkXGzZQ/0.jpg)](https://youtu.be/dQjmQkXGzZQ)

[YouTubeで旧WPF版のデモを見る](https://youtu.be/dQjmQkXGzZQ)

## 配布と動作環境

3.1.0は、Windows x64向けのフレームワーク依存形式で、次の2種類のZIPで配布します。

| ZIP | 内容 |
| --- | --- |
| 本体 | アプリ、実行時依存ファイル、内蔵の日本語・英語ガイド、サンプル `DrumMap.qbd` |
| 追加言語パック | 追加7言語の翻訳と操作ガイド。使う言語だけ導入できます。 |

**必要なもの**：Windows（x64）と、.NET 10 ランタイム（x64）。配布物に.NETランタイムは含みません。「.NET デスクトップ ランタイム 10（x64）」を入れている場合は、その中に含まれています。対応するWindowsの版は、[.NET 10の対応OS](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)に従います。

開発と動作確認はWindows 11（x64）で行っています。Windows 10など、ほかの版のWindowsでは動作を確認していません。

入手先はこのリポジトリのReleasesです。導入時はリリースのバージョンと対象アーキテクチャを確認してください。

[GitHub Releases](https://github.com/MinMax25/QBDrumMap/releases) · [.NET 10](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

## 導入・更新・アンインストール

1. **導入するには**、本体ZIPを展開し、`QBDrumMap.exe` を実行します。付属の `Resources/` などは展開したときの配置を保ってください。WPF版の設定を引き継ぐ場合は、初回起動前に[手動移行](#wpf版からの手動移行)を行います。以前のAvalonia版（3.0.x）から更新する場合は手動移行は不要です。
2. **更新するには**、アプリを終了し、自分のQBDファイルと設定をバックアップします。新しい本体ZIPを別のフォルダーに展開し、必要に応じて、その版に対応する追加言語パックを導入してください。設定は同じユーザーの `%APPDATA%\QBDrumMap` に保存されます。
3. **アンインストールするには**、アプリを終了し、残したいQBDファイルや言語パックを別の場所に移してから、アプリのフォルダーを削除します。設定も不要なら `%APPDATA%\QBDrumMap` を削除できます。

## サンプルデータ

付属の `DrumMap.qbd` は、Addictive Drums 2、BFD3、EZdrummer 3、Superior Drummer 3などのドラムマップ、パーツ、奏法の定義を収録しています。各音源製品は別途用意してください。試すには「ファイル」から「開く」を選びます。編集する場合は、サンプルを別の場所にコピーしてから開いてください。

サンプルに含まれる製品名、キット名、楽器名などは、対応対象を示す目的で使用しています。各名称と商標は、それぞれの権利者に帰属します。

## 操作ガイドと言語

日本語と英語は本体に含まれます。設定画面で言語を選び、「ヘルプ」から「操作ガイド」を開いてください。選択中の言語にガイドがない場合は英語版を開きます。

| カルチャーコード | 追加言語 |
| --- | --- |
| `de-DE` | ドイツ語 |
| `es-ES` | スペイン語 |
| `fr-FR` | フランス語 |
| `ko-KR` | 韓国語 |
| `pt-BR` | ポルトガル語（ブラジル） |
| `zh-CN` | 中国語（簡体字） |
| `zh-TW` | 中国語（繁体字） |

- **導入時は**アプリを終了し、言語パックZIPから必要なカルチャーコードのフォルダーだけをアプリの `Languages/` にコピーします。ドイツ語なら `Languages/de-DE/QBDrumMap.Resources.resx` になるように配置し、起動後に設定画面で選びます。
- **更新・削除時は**アプリを終了し、対象のカルチャーコードのフォルダーだけを置き換えるか削除します。選択中のパックを削除すると、次の起動時に英語に戻り、通知が表示されます。

追加言語では、翻訳文の長さにより一部のUI表示が見切れる場合があります。必要に応じて、公開リポジトリの使用中のバージョンのソースをクローンし、利用者自身で表示を調整してビルドできます。

[言語パックの詳細](QBDrumMap/Languages/README.md) · [開発環境](#開発環境の準備)

## WPF版からの手動移行

この手順はWPF版からAvalonia版へ移行する場合のものです。QBDと `Setting.toml` の互換性はWPF版2.1.0とAvalonia版3.0.0の組み合わせで確認しました。QBDは双方で読み込み・保存できることを確認しています。改行がLFのQBDは3.0.0で保存するとCRLFになります。初めて開く前にQBDを別の場所へバックアップしてください。

1. WPF版・Avalonia版の両方を終了します。起動中に設定をコピーすると、アプリの終了時に上書きされる場合があります。
2. WPF版の実行ファイルと同じフォルダーにある `Setting.toml` を別の場所へ退避します。Avalonia版の `%APPDATA%\QBDrumMap\Setting.toml` がある場合は、そのファイルも別名で退避します。
3. 追加言語を使う場合は、使用するAvalonia版に対応した言語パックを `Languages/` に先に配置します。未導入のまま起動すると保存済みの言語は英語に戻ります。WPF版のパックをそのまま使えるかは未確認です。
4. WPF版の `Setting.toml` を `%APPDATA%\QBDrumMap` にコピーしてからAvalonia版を起動し、設定とパーツ名辞書を確認します。辞書は設定と一緒に引き継がれ、空の場合は既定の項目が補われます。

プラグインオプションで、必要なMIDI機器が選択され、接続済みと表示されることを確認してください。入力デバイスと入力固定ピッチは `Setting.toml` に、出力デバイスと出力チャンネルはプラグインごとにQBDへ保存されます。出力設定を変更したらQBDを保存してください。付属サンプルのMIDI出力先は未設定です。

1.x系の `Setting.json` は3.0.0では読み込めません。設定とパーツ名辞書は設定画面で入力し直してください。

移行後の確認と復旧の手順は、Avalonia版を起動して「ヘルプ」から「操作ガイド」を開き、目次の「旧版からの移行」を参照してください。

## 開発環境の準備

Windows x64で、.NET 10を対象にビルドできる.NET SDKを使います。CLIのMicrosoft.Testing.Platformランナーの選択には.NET SDK 10以降が必要です。下記のNuGet復元・ビルド・テストは.NET SDK 11.0.100で確認しています。 [dotnet test ランナー設定](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test)

公開リポジトリをクローンして使う版のタグ（3.1.0は `v3.1.0`）に切り替え、以降のコマンドをリポジトリのルートで実行してください。

```powershell
git clone https://github.com/MinMax25/QBDrumMap.git
cd QBDrumMap
git checkout v3.1.0
```

主な依存はAvalonia 12.2.1、CommunityToolkit.Mvvm 8.4.2、libQBAvalonia 2.0.0、libMidi 2.1.0です。依存はNuGetから復元し、参照と版はプロジェクトファイルで管理しています。 [アプリのプロジェクト](QBDrumMap/QBDrumMap.csproj) · [開発者向け概要](docs/Overview.md)

```powershell
dotnet restore QBDrumMap.sln --source https://api.nuget.org/v3/index.json
dotnet build QBDrumMap.sln -c Debug --no-restore
dotnet build QBDrumMap.sln -c Release --no-restore
```

ソリューションにはアプリ本体とxUnit v3のテストプロジェクトが1つずつあります。ルートの `global.json` が `dotnet test` のランナーをMicrosoft.Testing.Platformに設定します。上記のビルド後、同じディレクトリで次を実行します。 [テストプロジェクト](tests/QbdTests/UnitTest.csproj) · [global.json](global.json)

```powershell
dotnet test --project tests/QbdTests/UnitTest.csproj -c Debug --no-build
dotnet test --project tests/QbdTests/UnitTest.csproj -c Release --no-build
```

## 開発資料

- [開発者向け概要と依存関係](docs/Overview.md)
- [アーキテクチャ](docs/Architecture.md)
- [ページ遷移とページの寿命](docs/Navigation.md)
- [設定の読み書き](docs/Settings.md)
- [ローカライズと言語パック](docs/Localization.md)
- [使用アイコン一覧](docs/IconList.md)

## ライセンスと免責

QBDrumMap自身はMITライセンスの無償ソフトウェアです（Copyright (c) 2025-2026 Min Max）。同梱・使用している第三者のライブラリや素材はこのMITライセンスの対象ではなく、それぞれの条件が適用されます。第三者ライブラリの条件は[第三者通知](QBDrumMap/Resources/ThirdPartyNotices.txt)に掲載しています。QBDrumMapのライセンス本文は「ヘルプ」から「QBDrumMapについて」でも確認できます。

This product includes DNG technology under license by Adobe Systems Incorporated.

利用者は自己の責任と費用で本ソフトウェアを利用するものとし、作者・提供者は不具合や利用によって生じた損害について責任を負いません。提供は予告なく終了することがあります。

[ライセンス本文](LICENSE) · [第三者通知](QBDrumMap/Resources/ThirdPartyNotices.txt)
