# QBDrumMap アーキテクチャ

QBDrumMapの全体構成、責務分担、DI、共通ライブラリ `libQBAvalonia` との関係を説明します。概要とビルド方法は [README](../README.md) を参照してください。

## 全体構成

QBDrumMapはC#・Avalonia（Fluentテーマ）のアプリケーションで、MVVMにはCommunityToolkit.Mvvm、ホストとDIにはMicrosoft.Extensions.Hostingを使います。共通UIや設定ストアは、NuGetの `libQBAvalonia` パッケージから参照します。 [開発環境の準備](../README.md#開発環境の準備)

```text
QBDrumMap/
├── QBDrumMap/            アプリ本体
│   ├── App.axaml.cs       起動・終了処理、DI登録
│   ├── Behaviors/         DataGridなどに付けるBehavior
│   ├── Class/            QBDのデータモデル、DAW形式とMIDI関連のモデル
│   ├── Contracts/         サービス・ViewModel・Viewのインターフェース
│   ├── Converters/        値コンバーター、国旗画像の提供
│   ├── Extensions/        拡張メソッド
│   ├── Models/            設定・構成データ、ページ種別
│   ├── Services/          設定、通知、ナビゲーション、ページ管理、テーマ切り替え
│   ├── Styles/            スタイル・リソース辞書
│   ├── Utilities/         単一起動の制御（Mutex、パイプ）、Windowsの前面化補助
│   ├── ViewModels/        ViewModelと表示補助クラス
│   ├── Views/             シェル、編集・出力・設定ページ、ダイアログ
│   ├── Languages/         言語パックの導入案内と実行時の配置先
│   ├── LanguagePacks/     追加7言語ZIPの元になる翻訳とガイド
│   └── Resources/         アイコン、国旗、マニュアル、ライセンス
├── tests/QbdTests/         テスト（UnitTest）
└── docs/                  本ドキュメント
```

## 責務分担

| 領域 | QBDrumMap（アプリ） | libQBAvalonia（共通ライブラリ） |
|---|---|---|
| DI属性 | 属性を走査してサービスを登録する（`App.ConfigureServices`） | 属性の定義（`Attributes/DIAttributes.cs`） |
| ナビゲーション | `NavigationService`、`PageService`、`PageRegistration` | `DIPage` 属性と `PageCacheMode` |
| 設定 | `AppSettings`、`SettingService`、通知文言（`StartupNotice`） | `ISettingStore<T>`、`TomlSettingStore<T>`、読み込み結果・例外 |
| ローカライズ | リソース（`Resources.resx`）、言語切り替えUI、通知文言 | `LocalizationManager`、`LocExtension`、言語パックの検証 |
| ダイアログ・ウィンドウ | 文言の差し替え（`RegisterDialogTexts`） | `DialogService`、`WindowService`、`GenericDialog`、Progress表示 |

ライブラリは「仕組み」と「異常を分類して伝えること」を担い、画面表示・通知文言・起動を継続するか中止するかの判断はアプリ側が担います。

## 共通UIの利用

KitPanelとPartPanelには、共通StyleとComboBoxHelperを使用するComboBoxがあります。MIDI機器のクリアは、一覧にない機器を解除できるようアプリのCommandにつなぎます。DataGridの基底Behaviorは共通ライブラリを参照し、Pluginの選択反映とグループ展開のBehaviorはアプリにあります。PartPanelはFlyoutColorPickerの公開開閉イベントを受け、編集対象とUndo／Redoを管理します。

## DI

DIコンテナはMicrosoft.Extensions.DependencyInjectionを使います。`App.ConfigureServices` が次の2通りで登録します。

- 手動登録では `ApplicationHostService`、`IPageService`、`INavigationService`、`ISettingStore<AppSettings>` と、ダイアログ・Undo・進捗表示・ウィンドウの共通サービスを登録します。
- 属性による登録：アプリのアセンブリ内で `DIAttribute` を持つ型を走査し、`Services/DIAttributeRegistrar.cs` が登録します。属性の種別は型の厳密比較で判定します。未対応の属性、抽象型・オープンジェネリック・型の不整合、同じサービス型を別の実装型へ登録する競合は、起動時（ホスト構築時）に例外で検出します。手動登録との衝突は検査しません。

| 属性 | 登録内容 |
|---|---|
| `[DIPage<TView>]` | View/ViewModelをTransient登録し、`PageRegistration`（キャッシュ方式を含む）をSingleton登録する。ナビゲーション対象 |
| `[DIUserControl<TView>]` | View/ViewModelをTransient登録するだけ。ナビゲーション対象にならない |
| `[DIWindow<TWindow>]` / `[DIWindow<TInterface, TWindow>]` | ウィンドウをTransient登録する |
| `[DISingleton<TInterface>]` / `[DISingleton]` | Singleton登録する |

ページの寿命（DIスコープ）の扱いは [Navigation](Navigation.md) を参照してください。

## 起動と終了の流れ

起動方式は `Models/AppOptions.cs` の `AllowMultipleInstances` で切り替えます（既定は `false` の単一起動）。`true` にすると、以下の単一起動の制御（Mutex、パイプ、前面化補助）をすべて使わず、常に新しいプロセスを通常起動します。多重起動では複数のプロセスが同じ設定ファイルを読み書きし、各プロセスは終了時にメモリ上の設定全体を保存するため、後から終了したプロセスの内容が先のプロセスの変更を上書きします（排他制御はしません）。単一起動と多重起動のビルドが混在すると、単一起動のプロセスがあっても多重起動のビルドは起動します。

以下は単一起動（既定）の動作です。単一起動の判定は、Avaloniaの初期化より前の `Program.Main` で行います（`Utilities/SingleInstanceGuard.cs`）。名前付きMutexを取得できた最初のプロセスだけが起動を続けます。既に起動中の場合は、名前付きパイプで起動済みプロセスへ「ウィンドウを表示・アクティブ化する」要求を送り、UIを作らずに終了します。要求を受けたプロセスは、最小化されていれば元の状態（通常・最大化）へ復元し、`Window.Activate()` を呼びます。Windowsでは、要求の送信前に二重起動側が `AllowSetForegroundWindow` で先行プロセスへ前面化の権限を委譲します（`Utilities/Platform/WindowsForegroundActivation.cs`。先行プロセスのPIDは接続したパイプから取得します）。Windows以外のOSではこの補助は何もしません（`Utilities/ForegroundActivation.cs`）。権限委譲は前面化を保証するものではなく、失敗してもAvaloniaによる復元と `Window.Activate()` は行われます。OSの制約により、前面化できずタスクバーの点滅にとどまる場合があります。パイプは現在のユーザーだけが接続でき、Mutexは最初のプロセスが終了すると解放されます。

`App.OnStartup`（`App.axaml.cs`）の処理順は次のとおりです。

1. 内蔵リソースを `LocalizationManager` へ登録し、`Languages` フォルダの外部言語パックを読み込みます（詳細は[Localization](Localization.md)を参照してください）。
2. 初期言語を `en-US` に統一します。
3. 共通ダイアログの既定文言を `LocalizationManager` 経由に差し替えます。
4. ホストを構築し、メインウィンドウの生成前に設定を読み込みます。読み込めない場合は通常起動を中止します（詳細は[Settings](Settings.md)を参照してください）。
5. ホストを開始し、`ApplicationHostService` がメインウィンドウを表示します。設定の読み込み結果に通知すべき事象があればダイアログで知らせます。

通常の終了では `ShutdownCoordinator` が設定保存、ホストの停止、破棄を順に行います。OSなどからの直接終了では、設定保存と破棄を同期処理します。保存とエラー通知の詳細は設定資料にあります。 [Settings](Settings.md)

## 関連文書

- [Navigation](Navigation.md)：ページ遷移とページの寿命
- [Localization](Localization.md)：内蔵言語・外部言語パック・動的言語切り替え
- [Settings](Settings.md)：設定の保存、異常時の処理、バックアップ
