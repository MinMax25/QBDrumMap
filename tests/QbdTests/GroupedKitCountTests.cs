using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Controls;
using libQBAvalonia.DialogServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Controls;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.Views;
using Xunit;

namespace UnitTest;

public sealed class GroupedKitCountTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GroupCommandsKeepTheKitCountsAndExistingSelectionInSync(bool export)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var first = new Plugin { ID = 1, Name = "First" };
            first.Kits.Add(new Kit { ID = 1, Name = "A" });
            first.Kits.Add(new Kit { ID = 2, Name = "B" });
            var second = new Plugin { ID = 2, Name = "Second" };
            second.Kits.Add(new Kit { ID = 3, Name = "C" });
            map.Plugins.Add(first);
            map.Plugins.Add(second);
            var settings = new SettingService(null!, null!);
            using var convert = new ConvertMidiViewModel(map, null!, settings);
            using var exporter = new ExportViewModel(map, null!, settings);
            UserControl page = export ? new ExportPage(exporter) : new ConvertMidiPage(convert);
            IRelayCommand collapse = export ? exporter.ShrinkAllCommand : convert.ShrinkAllCommand;
            IRelayCommand expand = export ? exporter.ExpandAllCommand : convert.ExpandAllCommand;
            var view = export ? exporter.KitListView : convert.KitListView;
            var window = new Window { Content = page, Width = 1000, Height = 700 };
            window.Show();
            try
            {
                window.UpdateLayout();
                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                var bar = Assert.Single(page.GetVisualDescendants().OfType<CheckedGridStatusBar>());
                Assert.Same(view, grid.CollectionView);

                var items = view.Cast<KitListItem>().ToArray();
                items[0].IsChecked = true;
                VerifyState(true);

                collapse.Execute(null);
                VerifyState(false);
                expand.Execute(null);
                VerifyState(true);

                void VerifyState(bool expanded)
                {
                    window.UpdateLayout();
                    var headers = grid.GetVisualDescendants().OfType<DataGridRowGroupHeader>().ToArray();
                    Assert.Equal(2, headers.Length);
                    Assert.All(headers, header => Assert.Equal(expanded, header.Classes.Contains(":expanded")));
                    Assert.All(headers, header => Assert.True(header.IsItemCountVisible));
                    var headerTexts = headers.SelectMany(header => header.GetVisualDescendants().OfType<TextBlock>())
                        .Select(text => text.Text).ToArray();
                    Assert.Contains("(2)", headerTexts);
                    Assert.Contains("(1)", headerTexts);
                    Assert.Matches(@"^(Rows|行数): 3$", bar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "RowsText").Text);
                    Assert.Matches(@"^(Checked|チェック): 1$", bar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "CheckedText").Text);
                    Assert.True(items[0].IsChecked);
                    Assert.False(items[1].IsChecked);
                    Assert.False(items[2].IsChecked);
                    if (export)
                    {
                        Assert.True(exporter.CanExport);
                        Assert.Equal(1, exporter.CheckedKitsCount);
                    }
                    else
                    {
                        Assert.Equal(1, convert.CheckedKitsCount);
                    }
                }
            }
            finally
            {
                page.DataContext = null;
                window.Content = null;
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GroupedKitMultiSelectionWithCtrlAndShiftMaintainsSelectionAndCommands(bool export)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var first = new Plugin { ID = 1, Name = "First", DisplayOrder = 1 };
            var kitA = new Kit { ID = 1, Name = "A", DisplayOrder = 1 };
            var kitB = new Kit { ID = 2, Name = "B", DisplayOrder = 2 };
            first.Kits.Add(kitA);
            first.Kits.Add(kitB);
            var second = new Plugin { ID = 2, Name = "Second", DisplayOrder = 2 };
            var kitC = new Kit { ID = 3, Name = "C", DisplayOrder = 1 };
            var kitD = new Kit { ID = 4, Name = "D", DisplayOrder = 2 };
            second.Kits.Add(kitC);
            second.Kits.Add(kitD);
            map.Plugins.Add(first);
            map.Plugins.Add(second);

            var settings = new SettingService(null!, null!);
            using var convert = new ConvertMidiViewModel(map, null!, settings);
            using var exporter = new ExportViewModel(map, null!, settings);
            convert.BaseOn = kitA;
            convert.LastConvertMIDIFilePath = "dummy.mid";
            exporter.BaseOn = kitA;

            UserControl page = export ? new ExportPage(exporter) : new ConvertMidiPage(convert);
            KitListViewModelBase vm = export ? exporter : convert;
            IRelayCommand collapse = vm.ShrinkAllCommand;
            IRelayCommand expand = vm.ExpandAllCommand;
            var view = vm.KitListView;
            var window = new Window { Content = page, Width = 1000, Height = 700 };
            var bindingLogs = new List<string>();
            var originalSink = Logger.Sink;
            Logger.Sink = new BindingLogCaptureSink(originalSink, bindingLogs);
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                var bar = Assert.Single(page.GetVisualDescendants().OfType<CheckedGridStatusBar>());
                var items = view.Cast<KitListItem>().ToArray();
                Assert.Equal(4, items.Length);

                void ClickRow(KitListItem item, RawInputModifiers modifiers = RawInputModifiers.None)
                {
                    var row = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, item));
                    var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left, modifiers);
                    window.MouseUp(point, MouseButton.Left, modifiers);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                void ClickCheckBox(KitListItem item)
                {
                    var row = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, item));
                    var cb = Assert.Single(row.GetVisualDescendants().OfType<CheckBox>());
                    var point = cb.TranslatePoint(new Point(cb.Bounds.Width / 2, cb.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                    window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                void AssertChecked(params KitListItem[] expected)
                {
                    var actualChecked = items.Where(x => x.IsChecked).OrderBy(x => x.KitID).ToArray();
                    var expectedSorted = expected.OrderBy(x => x.KitID).ToArray();

                    Assert.Equal(expectedSorted, actualChecked);
                    Assert.Equal(expected.Length, vm.CheckedKitsCount);
                    Assert.Matches($@"^(Checked|チェック): {expected.Length}$", bar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "CheckedText").Text);

                    if (export)
                    {
                        Assert.Equal(expected.Length > 0, exporter.CanExport);
                        Assert.Equal(expected.Length > 0, exporter.ExportStudioOneCommand.CanExecute(null));
                        Assert.Equal(expected.Length > 0, exporter.ExportCubaseBaseOnCommand.CanExecute(null));
                    }
                    else
                    {
                        Assert.Equal(expected.Length > 0, convert.ConvertCommand.CanExecute(null));
                    }
                }

                // 1. 通常の行クリック・Ctrl・Shiftではチェック状態が変化しない
                ClickRow(items[0]);
                ClickRow(items[2], RawInputModifiers.Control);
                AssertChecked();

                // 2. チェックボックスの1クリックで複数グループにまたがるチェック
                ClickCheckBox(items[0]);
                ClickCheckBox(items[2]);
                AssertChecked(items[0], items[2]);

                // 3. 1クリックで個別解除
                ClickCheckBox(items[0]);
                AssertChecked(items[2]);

                ClickCheckBox(items[2]);
                AssertChecked();

                // 4. グループをまたぐ範囲選択
                ClickCheckBox(items[0]);
                ClickCheckBox(items[3]);
                vm.SelectRangeCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                AssertChecked(items[0], items[1], items[2], items[3]);

                // 5. グループ折り畳み・展開を行ってもチェック状態が維持されること
                collapse.Execute(null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var headers = grid.GetVisualDescendants().OfType<DataGridRowGroupHeader>().ToArray();
                Assert.Equal(2, headers.Length);
                Assert.All(headers, header => Assert.DoesNotContain(":expanded", header.Classes));
                AssertChecked(items[0], items[1], items[2], items[3]);

                expand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                headers = grid.GetVisualDescendants().OfType<DataGridRowGroupHeader>().ToArray();
                Assert.Equal(2, headers.Length);
                Assert.All(headers, header => Assert.Contains(":expanded", header.Classes));
                AssertChecked(items[0], items[1], items[2], items[3]);

                Assert.Empty(bindingLogs);
            }
            finally
            {
                page.DataContext = null;
                window.Content = null;
                window.Close();
                Logger.Sink = originalSink;
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ExportPageMultiSelectedKitsAreAllExported()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"qbdrummap-export-multi-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            await HeadlessTestSession.Instance.Value.Dispatch(async () =>
            {
                var map = new MapData();
                var first = new Plugin { ID = 1, Name = "First", DisplayOrder = 1 };
                first.Kits.Add(new Kit { ID = 1, Name = "A", DisplayOrder = 1 });
                first.Kits.Add(new Kit { ID = 2, Name = "B", DisplayOrder = 2 });
                var second = new Plugin { ID = 2, Name = "Second", DisplayOrder = 2 };
                second.Kits.Add(new Kit { ID = 3, Name = "C", DisplayOrder = 1 });
                map.Plugins.Add(first);
                map.Plugins.Add(second);

                var settings = new SettingService(null!, null!);
                var dialog = new FolderReturnDialog(tempDir);
                using var exporter = new ExportViewModel(map, dialog, settings);
                var page = new ExportPage(exporter);
                var window = new Window { Content = page, Width = 1000, Height = 700 };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                    var items = exporter.KitListView.Cast<KitListItem>().ToArray();

                    grid.SelectedItems.Clear();
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();

                    void ClickCheckBox(KitListItem item)
                    {
                        var row = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, item));
                        var cb = Assert.Single(row.GetVisualDescendants().OfType<CheckBox>());
                        var point = cb.TranslatePoint(new Point(cb.Bounds.Width / 2, cb.Bounds.Height / 2), window)!.Value;
                        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                        Dispatcher.UIThread.RunJobs();
                        window.UpdateLayout();
                    }

                    ClickCheckBox(items[0]);
                    ClickCheckBox(items[2]);
                    Assert.Equal(2, exporter.CheckedKitsCount);
                    Assert.True(exporter.ExportTextCommand.CanExecute(null));

                    await exporter.ExportTextCommand.ExecuteAsync(null);
                    Assert.True(File.Exists(Path.Combine(tempDir, "First", "A.tsv")));
                    Assert.False(File.Exists(Path.Combine(tempDir, "First", "B.tsv")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "Second", "C.tsv")));
                }
                finally
                {
                    page.DataContext = null;
                    window.Content = null;
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    private sealed class FolderReturnDialog(string folderPath) : IDialogService
    {
        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(folderPath);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null) => Task.CompletedTask;
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
    }

    private sealed class BindingLogCaptureSink(ILogSink? inner, List<string> bindingLogs) : ILogSink
    {
        public bool IsEnabled(LogEventLevel level, string area)
            => area == LogArea.Binding || (inner?.IsEnabled(level, area) ?? false);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
        {
            if (area == LogArea.Binding)
            {
                bindingLogs.Add($"[{level}] {messageTemplate}");
            }

            inner?.Log(level, area, source, messageTemplate);
        }

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (area == LogArea.Binding)
            {
                bindingLogs.Add($"[{level}] {messageTemplate} ({string.Join(", ", propertyValues)})");
            }

            inner?.Log(level, area, source, messageTemplate, propertyValues);
        }
    }

    [Fact]
    public async Task SettingPagePartNameDictionarySupportsMultiSelectAndAddSelection()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var settings = new SettingService(null!, null!);
            settings.PartNameDictionary.Clear();
            var entry1 = new PartNameAlias { CanonicalName = "Kick", Aliases = "BD" };
            var entry2 = new PartNameAlias { CanonicalName = "Snare", Aliases = "SD" };
            var entry3 = new PartNameAlias { CanonicalName = "Hi-Hat", Aliases = "HH" };
            settings.PartNameDictionary.Add(entry1);
            settings.PartNameDictionary.Add(entry2);
            settings.PartNameDictionary.Add(entry3);

            using var vm = new SettingViewModel(settings, null!);
            var page = new SettingPage(vm);
            var window = new Window { Content = page, Width = 1000, Height = 800 };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                var bar = Assert.Single(page.GetVisualDescendants().OfType<DataGridStatusBar>());
                var counts = Assert.IsAssignableFrom<libQBAvalonia.Behaviors.DataGridExtendBehavior>(bar.Counts);

                grid.SelectedItems.Clear();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                void ClickRow(PartNameAlias entry, RawInputModifiers modifiers = RawInputModifiers.None)
                {
                    var row = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, entry));
                    var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left, modifiers);
                    window.MouseUp(point, MouseButton.Left, modifiers);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                // 単一選択 → Ctrl+クリックで複数選択
                ClickRow(entry1);
                Assert.Equal(new[] { entry1 }, grid.SelectedItems.Cast<PartNameAlias>().ToArray());
                Assert.Same(entry1, vm.SelectedPartNameDictionaryEntry);
                Assert.Equal(1, counts.SelectedCount);

                ClickRow(entry3, RawInputModifiers.Control);
                Assert.Equal(new[] { entry1, entry3 }, grid.SelectedItems.Cast<PartNameAlias>().ToArray());
                Assert.Equal(new[] { entry1, entry3 }, vm.SelectedPartNameDictionaryEntries.ToArray());
                Assert.Null(vm.SelectedPartNameDictionaryEntry);
                Assert.Equal(2, counts.SelectedCount);

                // 追加コマンドで新規行が選択されること
                vm.AddPartNameDictionaryEntryCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var added = settings.PartNameDictionary[^1];
                Assert.Same(added, vm.SelectedPartNameDictionaryEntry);
                Assert.Same(added, grid.SelectedItem);
                Assert.Equal(new[] { added }, vm.SelectedPartNameDictionaryEntries.ToArray());
                Assert.Equal(1, counts.SelectedCount);
            }
            finally
            {
                page.DataContext = null;
                window.Content = null;
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GroupedKitExpanderClickPreservesSelectionAndCommands(bool export)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var first = new Plugin { ID = 1, Name = "First", DisplayOrder = 1 };
            var kitA = new Kit { ID = 1, Name = "A", DisplayOrder = 1 };
            var kitB = new Kit { ID = 2, Name = "B", DisplayOrder = 2 };
            first.Kits.Add(kitA);
            first.Kits.Add(kitB);
            var second = new Plugin { ID = 2, Name = "Second", DisplayOrder = 2 };
            var kitC = new Kit { ID = 3, Name = "C", DisplayOrder = 1 };
            second.Kits.Add(kitC);
            var third = new Plugin { ID = 3, Name = "Third", DisplayOrder = 3 };
            var kitD = new Kit { ID = 4, Name = "D", DisplayOrder = 1 };
            third.Kits.Add(kitD);
            map.Plugins.Add(first);
            map.Plugins.Add(second);
            map.Plugins.Add(third);

            var settings = new SettingService(null!, null!);
            using var convert = new ConvertMidiViewModel(map, null!, settings);
            using var exporter = new ExportViewModel(map, null!, settings);
            convert.BaseOn = kitA;
            convert.LastConvertMIDIFilePath = "dummy.mid";
            exporter.BaseOn = kitA;

            UserControl page = export ? new ExportPage(exporter) : new ConvertMidiPage(convert);
            KitListViewModelBase vm = export ? exporter : convert;
            var view = vm.KitListView;
            var window = new Window { Content = page, Width = 1000, Height = 700 };
            var bindingLogs = new List<string>();
            var originalSink = Logger.Sink;
            Logger.Sink = new BindingLogCaptureSink(originalSink, bindingLogs);
            window.Show();
            window.Activate();

            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                var bar = Assert.Single(page.GetVisualDescendants().OfType<CheckedGridStatusBar>());
                var items = view.Cast<KitListItem>().ToArray();
                Assert.Equal(4, items.Length);

                void MouseClick(Control target, RawInputModifiers modifiers = RawInputModifiers.None)
                {
                    var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left, modifiers);
                    window.MouseUp(point, MouseButton.Left, modifiers);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                void ClickCheckBox(KitListItem item)
                {
                    var row = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, item));
                    var cb = Assert.Single(row.GetVisualDescendants().OfType<CheckBox>());
                    MouseClick(cb);
                }

                DataGridRowGroupHeader GetHeader(string pluginName)
                {
                    return Assert.Single(
                        grid.GetVisualDescendants().OfType<DataGridRowGroupHeader>(),
                        h => h.DataContext is Avalonia.Collections.DataGridCollectionViewGroup g && Equals(g.Key, pluginName));
                }

                Avalonia.Controls.Primitives.ToggleButton GetExpander(string pluginName)
                {
                    return Assert.Single(GetHeader(pluginName).GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>(), b => b.Name == "PART_ExpanderButton");
                }

                void AssertChecked(params KitListItem[] expected)
                {
                    var expectedSorted = expected.OrderBy(x => x.KitID).ToArray();
                    Assert.Equal(expectedSorted, items.Where(x => x.IsChecked).OrderBy(x => x.KitID).ToArray());
                    Assert.Equal(expected.Length, vm.CheckedKitsCount);
                    Assert.Matches(@"^(Rows|行数): 4$", bar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "RowsText").Text);
                    Assert.Matches($@"^(Checked|チェック): {expected.Length}$", bar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "CheckedText").Text);
                    if (export)
                    {
                        Assert.Equal(expected.Length > 0, exporter.CanExport);
                    }
                    else
                    {
                        Assert.Equal(expected.Length > 0, convert.ConvertCommand.CanExecute(null));
                    }
                }

                // 1. 複数グループにまたがるチェック (First: kitA, Second: kitC)
                ClickCheckBox(items[0]);
                ClickCheckBox(items[2]);
                AssertChecked(items[0], items[2]);

                // 2. 無関係グループ (Third) の Expander クリックで折りたたみ・再展開
                MouseClick(GetExpander("Third"));
                Assert.Equal(false, GetExpander("Third").IsChecked);
                AssertChecked(items[0], items[2]);

                MouseClick(GetExpander("Third"));
                Assert.Equal(true, GetExpander("Third").IsChecked);
                AssertChecked(items[0], items[2]);

                // 3. チェック済み行を含むグループ (First) の Expander クリックで折りたたみ・再展開
                MouseClick(GetExpander("First"));
                Assert.Equal(false, GetExpander("First").IsChecked);
                AssertChecked(items[0], items[2]);

                MouseClick(GetExpander("First"));
                Assert.Equal(true, GetExpander("First").IsChecked);
                AssertChecked(items[0], items[2]);

                // 4. グループヘッダー文字列部分・余白部分クリックおよびダブルクリックでもチェック状態が維持されること
                var firstHeader = GetHeader("First");
                var textBlock = firstHeader.GetVisualDescendants().OfType<TextBlock>().First();
                MouseClick(textBlock);
                AssertChecked(items[0], items[2]);

                var rightMarginPoint = firstHeader.TranslatePoint(new Point(firstHeader.Bounds.Width - 10, firstHeader.Bounds.Height / 2), window)!.Value;
                window.MouseDown(rightMarginPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(rightMarginPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseDown(rightMarginPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(rightMarginPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                AssertChecked(items[0], items[2]);

                // 5. 再展開後の個別解除（ダブルクリックで折りたたまれた場合は再展開してからクリック）
                if (GetExpander("First").IsChecked == false)
                {
                    MouseClick(GetExpander("First"));
                }
                ClickCheckBox(items[0]);
                AssertChecked(items[2]);

                Assert.Empty(bindingLogs);
            }
            finally
            {
                Logger.Sink = originalSink;
                page.DataContext = null;
                window.Content = null;
                window.Close();
            }
        }, CancellationToken.None);
    }
}
