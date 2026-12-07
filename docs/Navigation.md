# ページ遷移とDI属性

サイドバーによるページ切り替え、ページの寿命（キャッシュ）、Visual Treeの扱いを説明します。全体構成は [Architecture](Architecture.md) を参照してください。

## ページ(ナビゲーション)とDI属性

サイドバーはTabControlに近い「作業ページの切り替え」として使います。戻る履歴は持ちません。DI属性はViewModelに付けます。

| 属性 | 用途 |
|---|---|
| `[DIPage<TView>]` | ナビゲーション対象のページ。View/ViewModelをDI登録し、サイドバー等から `INavigationService.NavigateTo(typeof(XxxViewModel).FullName)` で表示できる |
| `[DIUserControl<TView>]` | 通常のUserControlとViewModelのDI登録だけ。ナビゲーション対象にならず、キャッシュ機能もない |
| `[DIWindow<...>]` / `[DISingleton<...>]` | ウィンドウ登録 / Singleton登録 |

属性の定義は共通ライブラリの `Attributes/DIAttributes.cs`、属性を走査して登録する処理はQBDrumMapの `Services/DIAttributeRegistrar.cs`（`App.ConfigureServices` から呼び出し）にあります。

### PageCacheMode

`DIPage` の `CacheMode` で、ページの寿命を宣言します。既定は **`Disabled`** です。

```csharp
// 状態を保持する作業ページ(入力値・選択状態を、他ページへ移動しても維持する)
[DIPage<PluginPage>(CacheMode = PageCacheMode.Enabled)]
public partial class PluginViewModel : ViewModelBase { }

// 表示のたびに新規生成するページ(既定)
[DIPage<SettingPage>]
public partial class SettingViewModel : ViewModelBase { }
```

| | Enabled(Cached) | Disabled(Transient・既定) |
|---|---|---|
| 生成 | 初回表示時に1回 | 表示のたび |
| 再表示 | 同じインスタンスを再利用 | 新しいインスタンス |
| 離脱時 | 破棄しない(状態を保持) | 破棄する |
| 破棄 | アプリ終了時 | 離脱時 |

ページ型ごとにキャッシュできるインスタンスは1つで、同じページ型の複数インスタンスは扱いません。

### 表示領域(2リージョン構成)

`ShellWindow.axaml` に、同じ領域を共有する2つの表示領域があります。`NavigationService` が、ページのキャッシュ方式に応じて表示方法だけを切り替えます。遷移の手順、通知、失敗時のロールバックは共通です。

- `EnabledPageHost`(Panel):Enabledのページを保持します。初回表示時に追加し、以降は**Visual Treeから外さず**`IsVisible`で表示・非表示を切り替えます。再表示でView(DataGridのグループ開閉・選択・スクロール等のUI状態を含む)は再生成・再初期化されません。
- `DisabledPageHost`(ContentControl):Disabledのページを `Content` の差し替えで表示します。離脱後、遷移の成功が確定した時点で旧ページとDIスコープを破棄します。

Enabledのページは、ContentControlで差し替えるとVisual Treeへの着脱が発生し、DataGridのようにコントロールの内部状態が着脱に弱いものが再表示で例外になることがあります。そのため、キャッシュするページは取り外しません。

### 寿命の仕組み

`PageService` がページごとにDIスコープ(`IServiceScope`)を作り、View/ViewModelをそのスコープから解決します。ViewModel(`IDisposable`)の破棄はスコープが行うため、ページ側で手動Disposeしません。ルートから直接解決すると、破棄可能なTransientがアプリ終了まで保持されるため、この方式にしています。Singleton(各種サービス)はルートが所有し、ページの破棄では破棄されません。

### OnNavigatedTo / OnNavigatedFrom

- `OnNavigatedFrom()`:ページが非表示になる通知。キャッシュ有効のページでも呼ばれます。ここでDisposeしません。
- `OnNavigatedTo(parameter)`:ページが表示対象になる通知。キャッシュ有効のページは再表示のたびに呼ばれます。
- `Dispose()`:ページ寿命の終了時の後始末。Cachedはアプリ終了時、Transientは離脱時です。

これらは `INavigationAware` インターフェースで定義されます。

## 遷移の手順と失敗時の扱い

`NavigationService.NavigateTo` は次の順に処理します。

1. 新しいページを `PageService` から取得します。未登録のキーは、状態を変える前に例外になります。取得に失敗しても、表示中のページには触れません。
2. 旧ページへ `OnNavigatedFrom` を通知します。
3. 表示を新しいページへ切り替えます。
4. 新しいページへ `OnNavigatedTo` を通知します。
5. 成功が確定してから、現在のページを記録し、離れたページを手放す。Disabledは破棄し、Enabledは破棄しません。
6. 旧ページの解放処理を抜ける際に `Navigated` イベントで購読者へ通知します。

手順2〜4で例外が発生した場合は、遷移全体の失敗として旧ページの表示へ戻し、新しいページを手放し、離脱を通知済みなら旧ページへ復帰を通知します。そのうえで元の例外を呼び出し元へ伝えます。復旧自体に失敗した場合は、元の例外と復旧の失敗を `AggregateException` にまとめて伝えます。

同じページキーへの再遷移は、パラメータが同じ（または未指定）なら何もせず `false` を返します。

## 実装例とテスト

- プラグイン、パーツ、アーティキュレーション、エクスポート、MIDI変換の各ページは `Enabled`、設定ページは `Disabled` です。設定値自体はページの寿命と独立して `ISettingService` が保持します。
- 回帰テストは `tests/QbdTests/PageLifecycleTests.cs` と `tests/QbdTests/PartsPageRevisitTests.cs` です。
