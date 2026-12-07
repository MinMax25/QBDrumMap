using System.ComponentModel;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libMidi.Messages;
using libMidi.SMF;
using libQBAvalonia.DialogServices;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Controls;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.Views;
using Xunit;

namespace UnitTest;

public sealed class CheckedKitSelectionTests
{
    private static MapData CreateSampleMap(int pluginsCount = 2, int kitsPerPlugin = 3)
    {
        var map = new MapData();
        int kitId = 1;
        for (int p = 1; p <= pluginsCount; p++)
        {
            var plugin = new Plugin { ID = p, Name = $"Plugin{p}", DisplayOrder = p };
            for (int k = 1; k <= kitsPerPlugin; k++)
            {
                plugin.Kits.Add(new Kit { ID = kitId, Name = $"Kit_{p}_{k}", DisplayOrder = k });
                kitId++;
            }
            map.Plugins.Add(plugin);
        }
        return map;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ButtonsAndContextMenuShareIdenticalCommands(bool export)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateSampleMap();
            var settings = new SettingService(null!, null!);
            using var convert = new ConvertMidiViewModel(map, null!, settings);
            using var exporter = new ExportViewModel(map, null!, settings);
            UserControl page = export ? new ExportPage(exporter) : new ConvertMidiPage(convert);
            KitListViewModelBase vm = export ? exporter : convert;
            var window = new Window { Content = page, Width = 1000, Height = 700 };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var selectAllBtn = page.FindControl<Button>("SelectAllButton")!;
                var clearAllBtn = page.FindControl<Button>("ClearAllButton")!;
                var selectRangeBtn = page.FindControl<Button>("SelectRangeButton")!;
                var expandAllBtn = page.FindControl<Button>("ExpandAllButton")!;
                var shrinkAllBtn = page.FindControl<Button>("ShrinkAllButton")!;

                Assert.Same(vm.SelectAllCommand, selectAllBtn.Command);
                Assert.Same(vm.ClearAllCommand, clearAllBtn.Command);
                Assert.Same(vm.SelectRangeCommand, selectRangeBtn.Command);
                Assert.Same(vm.ExpandAllCommand, expandAllBtn.Command);
                Assert.Same(vm.ShrinkAllCommand, shrinkAllBtn.Command);

                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                grid.ContextMenu!.Open(grid);
                Dispatcher.UIThread.RunJobs();
                var menuItems = grid.ContextMenu.Items.OfType<MenuItem>().ToArray();
                Assert.Equal(5, menuItems.Length);
                Assert.Same(vm.SelectAllCommand, menuItems[0].Command);
                Assert.Same(vm.ClearAllCommand, menuItems[1].Command);
                Assert.Same(vm.SelectRangeCommand, menuItems[2].Command);
                Assert.Same(vm.ExpandAllCommand, menuItems[3].Command);
                Assert.Same(vm.ShrinkAllCommand, menuItems[4].Command);
                grid.ContextMenu.Close();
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
    public async Task SelectAllClearAllAndSelectRangeWorkAcrossCollapsedGroupsAndSortOrder(bool export)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateSampleMap(2, 3);
            var settings = new SettingService(null!, null!);
            using var convert = new ConvertMidiViewModel(map, null!, settings);
            using var exporter = new ExportViewModel(map, null!, settings);
            KitListViewModelBase vm = export ? exporter : convert;
            var items = vm.KitListView.Cast<KitListItem>().ToArray();

            // 0件・1件ではSelectRange不可
            Assert.False(vm.SelectRangeCommand.CanExecute(null));
            items[1].IsChecked = true;
            Assert.Equal(1, vm.CheckedKitsCount);
            Assert.False(vm.SelectRangeCommand.CanExecute(null));

            // 同一グループ内範囲選択 (items[0]..items[2], items[0]とitems[2]をチェック -> items[1]もチェック)
            items[1].IsChecked = false;
            items[0].IsChecked = true;
            items[2].IsChecked = true;
            Assert.True(vm.SelectRangeCommand.CanExecute(null));
            vm.SelectRangeCommand.Execute(null);
            Assert.True(items[0].IsChecked && items[1].IsChecked && items[2].IsChecked);
            Assert.False(items[3].IsChecked);
            Assert.Equal(3, vm.CheckedKitsCount);

            // 全解除
            vm.ClearAllCommand.Execute(null);
            Assert.Equal(0, vm.CheckedKitsCount);
            Assert.All(items, x => Assert.False(x.IsChecked));

            // 複数グループ間範囲選択 (items[1] と items[4])
            items[1].IsChecked = true;
            items[4].IsChecked = true;
            vm.SelectRangeCommand.Execute(null);
            Assert.False(items[0].IsChecked);
            Assert.True(items[1].IsChecked);
            Assert.True(items[2].IsChecked);
            Assert.True(items[3].IsChecked);
            Assert.True(items[4].IsChecked);
            Assert.False(items[5].IsChecked);
            Assert.Equal(4, vm.CheckedKitsCount);

            // ソート順を反映した範囲選択 (KitName 降順)
            vm.ClearAllCommand.Execute(null);
            vm.KitListView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(KitListItem.KitName), ListSortDirection.Descending));
            // 降順: Plugin2(2_3, 2_2, 2_1), Plugin1(1_3, 1_2, 1_1)
            // 2_2 と 1_3 をチェック -> 2_2, 2_1, 1_3 がチェックされ、2_3 と 1_2, 1_1 は未チェック
            items[4].IsChecked = true; // Kit_2_2
            items[2].IsChecked = true; // Kit_1_3
            vm.SelectRangeCommand.Execute(null);
            Assert.False(items[5].IsChecked); // 2_3
            Assert.True(items[4].IsChecked);  // 2_2
            Assert.True(items[3].IsChecked);  // 2_1
            Assert.True(items[2].IsChecked);  // 1_3
            Assert.False(items[1].IsChecked); // 1_2
            Assert.False(items[0].IsChecked); // 1_1
            Assert.Equal(3, vm.CheckedKitsCount);

            // 全選択
            vm.ClearAllCommand.Execute(null);
            vm.SelectAllCommand.Execute(null);
            Assert.Equal(6, vm.CheckedKitsCount);
            Assert.All(items, x => Assert.True(x.IsChecked));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task FilterPreservesHiddenCheckedItemsAndAppliesSelectAllAndSelectRangeToVisibleItems()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateSampleMap(2, 3);
            var settings = new SettingService(null!, null!);
            using var exporter = new ExportViewModel(map, null!, settings);
            var items = exporter.KitListView.Cast<KitListItem>().ToArray();

            // 非表示となる Kit_1_1 を先にチェック
            items[0].IsChecked = true;
            Assert.Equal(1, exporter.CheckedKitsCount);

            // Plugin2 のみにフィルター
            exporter.KitListView.Filter = obj => obj is KitListItem k && k.PluginName == "Plugin2";
            Assert.Equal(1, exporter.CheckedKitsCount); // 非表示チェックも維持
            Assert.False(exporter.SelectRangeCommand.CanExecute(null)); // 表示中のチェック済みは0件なので実行不可

            // フィルター状態で範囲選択 (Kit_2_1 と Kit_2_3)
            items[3].IsChecked = true;
            items[5].IsChecked = true;
            Assert.True(exporter.SelectRangeCommand.CanExecute(null));
            exporter.SelectRangeCommand.Execute(null);
            Assert.True(items[4].IsChecked); // Kit_2_2 もチェックされる
            Assert.True(items[0].IsChecked); // 非表示も維持
            Assert.Equal(4, exporter.CheckedKitsCount);

            // フィルター状態で全選択
            exporter.ClearAllCommand.Execute(null);
            Assert.Equal(0, exporter.CheckedKitsCount);
            exporter.SelectAllCommand.Execute(null);
            Assert.False(items[0].IsChecked);
            Assert.False(items[1].IsChecked);
            Assert.False(items[2].IsChecked);
            Assert.True(items[3].IsChecked);
            Assert.True(items[4].IsChecked);
            Assert.True(items[5].IsChecked);
            Assert.Equal(3, exporter.CheckedKitsCount);

            // フィルター状態で全解除（非表示分もすべて解除）
            exporter.KitListView.Filter = null;
            items[0].IsChecked = true;
            exporter.KitListView.Filter = obj => obj is KitListItem k && k.PluginName == "Plugin2";
            exporter.ClearAllCommand.Execute(null);
            Assert.Equal(0, exporter.CheckedKitsCount);
            Assert.All(items, x => Assert.False(x.IsChecked));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task VirtualizedOffscreenRowsPreserveCheckedStateAndExportIgnoresUncheckedSelectedRow()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"qbdrummap-export-checked-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            await HeadlessTestSession.Instance.Value.Dispatch(async () =>
            {
                var map = CreateSampleMap(4, 10); // 40 kits to ensure virtualization
                var settings = new SettingService(null!, null!);
                var dialog = new FolderReturnDialog(tempDir);
                using var exporter = new ExportViewModel(map, dialog, settings);
                var page = new ExportPage(exporter);
                var window = new Window { Content = page, Width = 900, Height = 360 };
                var bindingLogs = new List<string>();
                var originalSink = Logger.Sink;
                Logger.Sink = new BindingLogCaptureSink(originalSink, bindingLogs);
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                    var items = exporter.KitListView.Cast<KitListItem>().ToArray();
                    Assert.Equal(40, items.Length);

                    // 最初と最後の行をチェックし、中間行は選択だけする
                    items[0].IsChecked = true;
                    items[39].IsChecked = true;
                    grid.SelectedItem = items[5];

                    // スクロールして仮想化を発生させる
                    grid.ScrollIntoView(items[39], null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();

                    grid.ScrollIntoView(items[0], null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();

                    Assert.True(items[0].IsChecked);
                    Assert.True(items[39].IsChecked);
                    Assert.False(items[5].IsChecked);
                    Assert.Equal(2, exporter.CheckedKitsCount);

                    // グループ折りたたみ状態でもチェック済みキットのみエクスポートされる
                    exporter.ShrinkAllCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();

                    await exporter.ExportTextCommand.ExecuteAsync(null);
                    Assert.True(File.Exists(Path.Combine(tempDir, "Plugin1", "Kit_1_1.tsv")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "Plugin4", "Kit_4_10.tsv")));
                    Assert.False(File.Exists(Path.Combine(tempDir, "Plugin1", "Kit_1_6.tsv")));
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
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ExportAndConvertMidiPagesHaveIndependentCheckedStateAndClearInvalidKitsOnReload()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateSampleMap(2, 2);
            var settings = new SettingService(null!, null!);
            using var exporter = new ExportViewModel(map, null!, settings);
            using var convert = new ConvertMidiViewModel(map, null!, settings);

            var exportItems = exporter.KitListView.Cast<KitListItem>().ToArray();
            var convertItems = convert.KitListView.Cast<KitListItem>().ToArray();

            exportItems[0].IsChecked = true;
            exportItems[1].IsChecked = true;
            Assert.Equal(2, exporter.CheckedKitsCount);
            Assert.Equal(0, convert.CheckedKitsCount);

            convertItems[2].IsChecked = true;
            Assert.Equal(2, exporter.CheckedKitsCount);
            Assert.Equal(1, convert.CheckedKitsCount);

            // キット削除して再読み込みしたとき、削除済みキットが残らずチェック状態もリセットされる
            map.Plugins[0].Kits.RemoveAt(0);
            exporter.InitializeData();
            convert.InitializeData();
            Assert.Equal(0, exporter.CheckedKitsCount);
            Assert.Equal(0, convert.CheckedKitsCount);
            Assert.Equal(3, exporter.KitListView.Cast<KitListItem>().Count());
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ConvertMidiConvertsOnlyCheckedKitsIncludingCollapsedGroupsAndIgnoresUncheckedSelectedRow()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"qbdrummap-convert-checked-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var inputMidiPath = Path.Combine(tempDir, "sample.mid");
            var srcMidi = new MidiData(480);
            var track = new Track(srcMidi);
            track.EventAdd(new MidiEvent(track) { AbsoluteTick = 0, Message = new NoteOn(10, 36, 100) });
            track.EventAdd(new MidiEvent(track) { AbsoluteTick = 120, Message = new NoteOff(10, 36, 0) });
            srcMidi.AddTrack(track);
            srcMidi.Organize();
            srcMidi.FilePath = inputMidiPath;
            SMFConverter.SaveMidiData(srcMidi, filter: false);

            await HeadlessTestSession.Instance.Value.Dispatch(async () =>
            {
                var map = new MapData();
                var part = new Part { ID = 1, Name = "Kick" };
                part.Articulations.Add(new Articulation { ID = 1, Name = "Kick" });
                map.Parts.Add(part);

                var kitBase = new Kit { ID = 1, Name = "BaseKit", DisplayOrder = 1 };
                kitBase.Pitches.Add(new KitPitch { Pitch = 36, ArticulationID = 1 });
                var kitUnchecked = new Kit { ID = 2, Name = "UncheckedSelectedKit", DisplayOrder = 2 };
                kitUnchecked.Pitches.Add(new KitPitch { Pitch = 36, ArticulationID = 1 });
                var plugin1 = new Plugin { ID = 1, Name = "Plugin1", DisplayOrder = 1 };
                plugin1.Kits.Add(kitBase);
                plugin1.Kits.Add(kitUnchecked);

                var kitChecked = new Kit { ID = 3, Name = "CheckedCollapsedKit", DisplayOrder = 1 };
                kitChecked.Pitches.Add(new KitPitch { Pitch = 38, ArticulationID = 1 });
                var plugin2 = new Plugin { ID = 2, Name = "Plugin2", DisplayOrder = 2 };
                plugin2.Kits.Add(kitChecked);

                map.Plugins.Add(plugin1);
                map.Plugins.Add(plugin2);

                var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format0 };
                var dialog = new FolderReturnDialog(tempDir);
                using var convert = new ConvertMidiViewModel(map, dialog, settings)
                {
                    BaseOn = kitBase,
                    LastConvertMIDIFilePath = inputMidiPath
                };
                var page = new ConvertMidiPage(convert);
                var window = new Window { Content = page, Width = 1000, Height = 700 };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                    var items = convert.KitListView.Cast<KitListItem>().ToArray();

                    // 未チェックの行をDataGrid上で選択し、別グループの行をチェックして全折りたたみ
                    grid.SelectedItem = items[1]; // UncheckedSelectedKit
                    items[2].IsChecked = true;    // CheckedCollapsedKit
                    convert.ShrinkAllCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();

                    Assert.True(convert.ConvertCommand.CanExecute(null));
                    await convert.ConvertCommand.ExecuteAsync(null);

                    var outDir = Path.Combine(tempDir, "sample Converted");
                    Assert.True(File.Exists(Path.Combine(outDir, "CheckedCollapsedKit.mid")));
                    Assert.False(File.Exists(Path.Combine(outDir, "UncheckedSelectedKit.mid")));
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
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckedRowHighlightReplacesSelectionHighlightAcrossThemesAndCommands(bool export)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateSampleMap(2, 2);
            var settings = new SettingService(null!, null!);
            using var convert = new ConvertMidiViewModel(map, null!, settings);
            using var exporter = new ExportViewModel(map, null!, settings);
            UserControl page = export ? new ExportPage(exporter) : new ConvertMidiPage(convert);
            KitListViewModelBase vm = export ? exporter : convert;
            var window = new Window { Content = page, Width = 1000, Height = 700, RequestedThemeVariant = ThemeVariant.Dark };
            var bindingLogs = new List<string>();
            var originalSink = Logger.Sink;
            Logger.Sink = new BindingLogCaptureSink(originalSink, bindingLogs);
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                var items = vm.KitListView.Cast<KitListItem>().ToArray();

                DataGridRow GetRow(KitListItem item) =>
                    Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, item));

                Avalonia.Controls.Shapes.Rectangle GetBgRect(DataGridRow row) =>
                    Assert.Single(row.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>(), r => r.Name == "BackgroundRectangle" && Equals(r.TemplatedParent, row));

                void AssertRowVisual(KitListItem item, bool expectedChecked, bool expectedSelected)
                {
                    var row = GetRow(item);
                    var rect = GetBgRect(row);
                    Assert.Equal(expectedSelected, row.Classes.Contains(":selected"));

                    if (expectedChecked)
                    {
                        Assert.NotNull(row.Background);
                        Assert.NotEqual(Brushes.Transparent, row.Background);
                    }
                    else
                    {
                        Assert.True(row.Background == null || Equals(row.Background, Brushes.Transparent));
                    }

                    // 選択ハイライトは無効化されていること
                    if (expectedSelected)
                    {
                        Assert.True(rect.Opacity == 0 || Equals(rect.Fill, Brushes.Transparent));
                    }
                }

                // 4パターン検証 (Dark / Light 両テーマ)
                foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                {
                    window.RequestedThemeVariant = theme;
                    vm.ClearAllCommand.Execute(null);
                    grid.SelectedItems.Clear();

                    // OFF + 未選択, OFF + 選択
                    grid.SelectedItems.Add(items[0]);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    AssertRowVisual(items[0], expectedChecked: false, expectedSelected: true);
                    AssertRowVisual(items[1], expectedChecked: false, expectedSelected: false);

                    // ON + 選択, ON + 未選択
                    items[0].IsChecked = true;
                    items[2].IsChecked = true;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    AssertRowVisual(items[0], expectedChecked: true, expectedSelected: true);
                    AssertRowVisual(items[2], expectedChecked: true, expectedSelected: false);

                    // 全選択・範囲選択・全解除・グループ開閉
                    vm.SelectRangeCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    AssertRowVisual(items[1], expectedChecked: true, expectedSelected: false);

                    vm.ShrinkAllCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    vm.ExpandAllCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    AssertRowVisual(items[0], expectedChecked: true, expectedSelected: grid.SelectedItems.Contains(items[0]));
                    AssertRowVisual(items[2], expectedChecked: true, expectedSelected: false);

                    vm.ClearAllCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    AssertRowVisual(items[0], expectedChecked: false, expectedSelected: grid.SelectedItems.Contains(items[0]));
                    AssertRowVisual(items[2], expectedChecked: false, expectedSelected: false);
                }

                // 対象外の通常DataGrid (Classes="Standard") の選択ハイライトが維持されていること
                var normalGrid = new DataGrid
                {
                    Classes = { "Standard" },
                    ItemsSource = items,
                    Columns = { new DataGridTextColumn { Header = "Kit", Binding = new Avalonia.Data.Binding(nameof(KitListItem.KitName)) } }
                };
                window.Content = normalGrid;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                normalGrid.SelectedIndex = 0;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var normalRow = Assert.Single(normalGrid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, items[0]));
                var normalRect = GetBgRect(normalRow);
                Assert.Contains(":selected", normalRow.Classes);
                Assert.True(normalRect.Opacity > 0 && normalRect.Fill != null && !Equals(normalRect.Fill, Brushes.Transparent));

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

    [Fact]
    public async Task VirtualizedRowRecyclingUpdatesCheckedHighlightCorrectly()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateSampleMap(4, 10);
            var settings = new SettingService(null!, null!);
            using var exporter = new ExportViewModel(map, null!, settings);
            var page = new ExportPage(exporter);
            var window = new Window { Content = page, Width = 900, Height = 360 };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());
                var items = exporter.KitListView.Cast<KitListItem>().ToArray();

                items[0].IsChecked = true;
                items[39].IsChecked = false;
                grid.ScrollIntoView(items[39], null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var lastRow = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, items[39]));
                Assert.True(lastRow.Background == null || Equals(lastRow.Background, Brushes.Transparent));

                grid.ScrollIntoView(items[0], null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var firstRow = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => ReferenceEquals(r.DataContext, items[0]));
                Assert.NotNull(firstRow.Background);
                Assert.NotEqual(Brushes.Transparent, firstRow.Background);
            }
            finally
            {
                page.DataContext = null;
                window.Content = null;
                window.Close();
            }
        }, CancellationToken.None);
    }

    private sealed class FolderReturnDialog(string folder) : IDialogService
    {
        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(folder);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null) => Task.CompletedTask;
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
    }

    private sealed class BindingLogCaptureSink(ILogSink? inner, List<string> messages) : ILogSink
    {
        public bool IsEnabled(LogEventLevel level, string area) =>
            area == LogArea.Binding || inner?.IsEnabled(level, area) == true;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
        {
            if (area == LogArea.Binding && level >= LogEventLevel.Warning)
            {
                messages.Add(messageTemplate);
            }

            inner?.Log(level, area, source, messageTemplate);
        }

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (area == LogArea.Binding && level >= LogEventLevel.Warning)
            {
                messages.Add(string.Format(messageTemplate, propertyValues));
            }

            inner?.Log(level, area, source, messageTemplate, propertyValues);
        }
    }
}
