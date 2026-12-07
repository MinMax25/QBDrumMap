using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libQBAvalonia.Attributes;
using libQBAvalonia.Controls;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.Settings;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using Microsoft.Extensions.DependencyInjection;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Models;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views;
using Xunit;

namespace UnitTest;

public sealed class SettingsValidationAndShellTests : IDisposable
{
    private readonly LocalizationScope _localization = new();

    public SettingsValidationAndShellTests()
    {
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Name", QBDrumMap.Name.ResourceManager);
        LocalizationManager.Instance.SetCulture("en-US");
        QBDrumMap.Resources.Culture = new CultureInfo("en-US");
    }

    public void Dispose()
    {
        _localization.Dispose();
    }

    #region RT-01 & RT-02: Shell Sidebar, All 6 Pages Navigation, About Info, Title & Save .qbd Extension

    [Fact]
    public async Task Rt01_2_And_3_ShellWindow_SidebarToggleAndAllSixPagesNavigateWithoutBindingErrors()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var bindingErrors = new List<string>();
            var originalSink = Logger.Sink;
            Logger.Sink = new BindingErrorCaptureSink(originalSink, bindingErrors);

            var services = new ServiceCollection();
            DIAttributeRegistrar.Register(services, typeof(QBDrumMap.App).Assembly);

            var map = new MapData();
            map.Plugins.Add(new Plugin { ID = 1, Name = "P1", DisplayOrder = 1 });
            map.Parts.Add(new Part { ID = 1, Name = "Kick", DisplayOrder = 1 });

            var dialog = new RecordingDialog();
            var settings = new SettingService(null!, null!);
            var undo = new UndoManager();
            var midi = new StubMidiService();
            var windowService = CreateNoOp<IWindowService>();

            services.AddSingleton(map);
            services.AddSingleton<IDialogService>(dialog);
            services.AddSingleton<ISettingService>(settings);
            services.AddSingleton<IUndoManager>(undo);
            services.AddSingleton<IMidiService>(midi);
            services.AddSingleton(windowService);
            services.AddSingleton<IPageService, PageService>();
            services.AddSingleton<INavigationService, NavigationService>();

            using var provider = services.BuildServiceProvider();
            var nav = provider.GetRequiredService<INavigationService>();
            var shellVm = provider.GetRequiredService<ShellViewModel>();
            var window = new ShellWindow(shellVm);
            window.Show();
            try
            {
                var enabledHost = window.FindControl<Panel>("EnabledPageHost")!;
                var disabledHost = window.FindControl<ContentControl>("DisabledPageHost")!;
                nav.Initialize(enabledHost, disabledHost);

                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                // RT-01.2: Sidebar SplitView toggle
                var splitView = Assert.Single(window.GetVisualDescendants().OfType<SplitView>());
                bool initialOpen = splitView.IsPaneOpen;
                shellVm.TogglePaneCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(!initialOpen, splitView.IsPaneOpen);
                shellVm.TogglePaneCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(initialOpen, splitView.IsPaneOpen);

                // RT-01.3: Navigate through all 6 pages
                var allPageTypes = new[]
                {
                    typeof(PluginViewModel),
                    typeof(PartsViewModel),
                    typeof(ArticulationsViewModel),
                    typeof(ExportViewModel),
                    typeof(ConvertMidiViewModel),
                    typeof(SettingViewModel)
                };

                foreach (var pageVmType in allPageTypes)
                {
                    Assert.True(nav.NavigateTo(pageVmType.FullName!));
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                Assert.Empty(bindingErrors);
            }
            finally
            {
                Logger.Sink = originalSink;
                nav.UnsubscribeNavigation();
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt01_4a_AboutWindow_DisplaysAppNameVersionAndCopyright()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var vm = new AboutViewModel();
            var window = new About { DataContext = vm };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                Assert.False(string.IsNullOrWhiteSpace(vm.ApplicationName));
                Assert.False(string.IsNullOrWhiteSpace(vm.Version));
                Assert.False(string.IsNullOrWhiteSpace(vm.Copyright));
                Assert.Contains("QBDrumMap", vm.ApplicationName);

                var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
                Assert.Contains(texts, t => t == vm.ApplicationName || (t != null && t.Contains("QBDrumMap")));
                Assert.Contains(texts, t => t != null && t.Contains(vm.Version));
            }
            finally
            {
                window.DataContext = null;
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt02_1_And_7_ShellViewModel_UpdatesTitleOnOpenAndAutoAppendsQbdOnSave()
    {
        var tempDir = CreateTempDir();
        try
        {
            var workCopy = Path.Combine(tempDir, "WorkCopy.qbd");
            var seedMap = new MapData();
            seedMap.Plugins.Add(new Plugin { ID = 1, Name = "P1", DisplayOrder = 1 });
            Assert.True(await seedMap.SaveAsync(workCopy));

            var map = new MapData();
            var dialog = new RecordingDialog
            {
                OpenFileResult = workCopy,
                SaveFileResult = Path.Combine(tempDir, "SavedWithoutExtension")
            };
            var settings = new SettingService(null!, null!);
            using var shellVm = new ShellViewModel(new StubNavigationService(), dialog, CreateNoOp<IWindowService>(), settings, map, new UndoManager());

            // RT-02.1: Open updates Title with file stem
            await shellVm.OpenFileCommand.ExecuteAsync(null);
            Assert.Contains("(WorkCopy)", shellVm.Title);
            Assert.Single(map.Plugins);

            // RT-02.7: Save without extension appends ".qbd"
            await shellVm.SaveFileCommand.ExecuteAsync(null);
            var expectedSavedPath = Path.Combine(tempDir, "SavedWithoutExtension.qbd");
            Assert.True(File.Exists(expectedSavedPath));
            Assert.Contains("(SavedWithoutExtension)", shellVm.Title);
            Assert.Equal(expectedSavedPath, settings.LastOpenedFilePath);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    #endregion

    #region RT-08: SettingPage UI Bindings, Language Switch, Part Name Dictionary, Startup Auto-Open

    [Fact]
    public async Task Rt08_1_3_4_SettingPage_BindsStartupSettingsAndUpdatesLabelsOnLanguageSwitch()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var settings = new SettingService(null!, null!)
            {
                StartUpPage = Pages.PluginPage,
                IsOpenTheLastFileOpened = true
            };
            var dialog = new RecordingDialog();
            using var vm = new SettingViewModel(settings, dialog);
            var page = new SettingPage(vm);
            var host = new Window { Width = 1000, Height = 800, Content = page };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                // RT-08.4: StartupPage ComboBox and IsOpenTheLastFileOpened CheckBox UI bindings
                var startupCombo = Assert.Single(
                    page.GetVisualDescendants().OfType<ComboBox>(),
                    c => ReferenceEquals(c.ItemsSource, vm.StartUpPageChoices));
                Assert.Equal(Pages.PluginPage, startupCombo.SelectedItem);

                startupCombo.SelectedItem = Pages.ExportPage;
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(Pages.ExportPage, settings.StartUpPage);

                var autoOpenCheck = Assert.Single(page.GetVisualDescendants().OfType<CheckBox>());
                Assert.True(autoOpenCheck.IsChecked);

                autoOpenCheck.IsChecked = false;
                Dispatcher.UIThread.RunJobs();
                Assert.False(settings.IsOpenTheLastFileOpened);

                // RT-08.3: Language switch updates {loc:Loc} page title immediately
                var titleBlock = Assert.Single(
                    page.GetVisualDescendants().OfType<TextBlock>(),
                    t => t.Classes.Contains("PageTitle"));
                string englishTitle = titleBlock.Text ?? string.Empty;

                SettingService.ApplyLanguage("ja-JP");
                Dispatcher.UIThread.RunJobs();
                string japaneseTitle = titleBlock.Text ?? string.Empty;

                Assert.NotEqual(englishTitle, japaneseTitle);
                Assert.Equal(QBDrumMap.Resources.ResourceManager.GetString("Setting_PageTitle", new CultureInfo("ja-JP")), japaneseTitle);
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt08_5_And_10_SettingPage_PartNameDictionary_AddMultiSelectDeleteAndReset()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var settings = new SettingService(null!, null!);
            int initialCount = settings.PartNameDictionary.Count;
            Assert.True(initialCount > 0);

            var dialog = new RecordingDialog { ConfirmResult = false };
            using var vm = new SettingViewModel(settings, dialog);
            var page = new SettingPage(vm);
            var host = new Window { Width = 1000, Height = 800, Content = page };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                var grid = Assert.Single(page.GetVisualDescendants().OfType<DataGrid>());

                // Add 2 custom entries
                vm.AddPartNameDictionaryEntryCommand.Execute(null);
                var entry1 = vm.SelectedPartNameDictionaryEntry;
                entry1.CanonicalName = "CustomPart1";
                entry1.Aliases = "cp1,custom1";

                vm.AddPartNameDictionaryEntryCommand.Execute(null);
                var entry2 = vm.SelectedPartNameDictionaryEntry;
                entry2.CanonicalName = "CustomPart2";
                entry2.Aliases = "cp2,custom2";

                Assert.Equal(initialCount + 2, settings.PartNameDictionary.Count);

                // Multi-select both entries in real DataGrid
                grid.SelectedItems.Clear();
                grid.SelectedItems.Add(entry1);
                grid.SelectedItems.Add(entry2);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(2, vm.SelectedPartNameDictionaryEntries.Count);

                // Delete cancelled -> kept
                await vm.DeleteSelectedPartNameDictionaryEntriesCommand.ExecuteAsync(null);
                Assert.Equal(initialCount + 2, settings.PartNameDictionary.Count);

                // Delete confirmed -> both removed
                dialog.ConfirmResult = true;
                await vm.DeleteSelectedPartNameDictionaryEntriesCommand.ExecuteAsync(null);
                Assert.Equal(initialCount, settings.PartNameDictionary.Count);
                Assert.DoesNotContain(settings.PartNameDictionary, e => e.CanonicalName == "CustomPart1");

                // Modify dictionary, then test Reset (RT-08.10)
                settings.PartNameDictionary.Clear();
                Assert.Empty(settings.PartNameDictionary);

                dialog.ConfirmResult = false;
                await vm.ResetPartNameDictionaryCommand.ExecuteAsync(null);
                Assert.Empty(settings.PartNameDictionary);

                dialog.ConfirmResult = true;
                await vm.ResetPartNameDictionaryCommand.ExecuteAsync(null);
                Assert.Equal(PartNameAlias.DefaultEntries.Count, settings.PartNameDictionary.Count);
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt08_11_ShellViewModel_AutoLoadsLastFileOnlyWhenSettingIsEnabled()
    {
        var tempDir = CreateTempDir();
        try
        {
            var qbdPath = Path.Combine(tempDir, "LastOpened.qbd");
            var seedMap = new MapData();
            seedMap.Plugins.Add(new Plugin { ID = 1, Name = "AutoLoadedPlugin", DisplayOrder = 1 });
            Assert.True(await seedMap.SaveAsync(qbdPath));

            // Case 1: IsOpenTheLastFileOpened = true -> auto-loads QBD
            var settingsOn = new SettingService(null!, null!)
            {
                IsOpenTheLastFileOpened = true,
                LastOpenedFilePath = qbdPath
            };
            var mapOn = new MapData();
            using (var shellOn = new ShellViewModel(new StubNavigationService(), new RecordingDialog(), CreateNoOp<IWindowService>(), settingsOn, mapOn, new UndoManager()))
            {
                Assert.Equal("AutoLoadedPlugin", Assert.Single(mapOn.Plugins).Name);
                Assert.Contains("(LastOpened)", shellOn.Title);
            }

            // Case 2: IsOpenTheLastFileOpened = false -> starts empty and clears LastOpenedFilePath
            var settingsOff = new SettingService(null!, null!)
            {
                IsOpenTheLastFileOpened = false,
                LastOpenedFilePath = qbdPath
            };
            var mapOff = new MapData();
            using (var shellOff = new ShellViewModel(new StubNavigationService(), new RecordingDialog(), CreateNoOp<IWindowService>(), settingsOff, mapOff, new UndoManager()))
            {
                Assert.Empty(mapOff.Plugins);
                Assert.Equal(string.Empty, settingsOff.LastOpenedFilePath);
                Assert.DoesNotContain("(LastOpened)", shellOff.Title);
            }
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    #endregion

    #region RT-09: Input Validation & Abnormal/Error Scenarios

    [Fact]
    public async Task Rt09_1_ValidationAllFiveModels_DetectsEmptyLengthDuplicateAndRejectsSave()
    {
        var map = new MapData();
        map.Initialize();

        var p1 = new Plugin { ID = 1, Name = "PluginA", DisplayOrder = 1 };
        var p2 = new Plugin { ID = 2, Name = "PluginB", DisplayOrder = 2 };
        var k1 = new Kit { ID = 1, Name = "KitA", DisplayOrder = 1 };
        var k2 = new Kit { ID = 2, Name = "KitB", DisplayOrder = 2 };
        var kp = new KitPitch { Pitch = 36, Name = "Kick", DisplayOrder = 1 };
        k1.Pitches.Add(kp);
        p1.Kits.Add(k1);
        p1.Kits.Add(k2);
        map.Plugins.Add(p1);
        map.Plugins.Add(p2);

        var part1 = new Part { ID = 1, Name = "PartA", DisplayOrder = 1 };
        var part2 = new Part { ID = 2, Name = "PartB", DisplayOrder = 2 };
        var a1 = new Articulation { ID = 1, Name = "ArticA", DisplayOrder = 1 };
        var a2 = new Articulation { ID = 2, Name = "ArticB", DisplayOrder = 2 };
        part1.Articulations.Add(a1);
        part1.Articulations.Add(a2);
        map.Parts.Add(part1);
        map.Parts.Add(part2);

        string valid64 = new string('X', 64);
        string invalid65 = new string('X', 65);

        Assert.False(map.HasError());

        // 1. Plugin: empty, 65 chars, duplicate
        p2.Name = "";
        Assert.True(p2.HasErrors);
        p2.Name = invalid65;
        Assert.True(p2.HasErrors);
        p2.Name = "PluginA";
        Assert.True(p2.HasErrors);
        p2.Name = valid64;
        Assert.False(p2.HasErrors);

        // 2. Kit: empty, 65 chars, duplicate
        k2.Name = "";
        Assert.True(k2.HasErrors);
        k2.Name = invalid65;
        Assert.True(k2.HasErrors);
        k2.Name = "KitA";
        Assert.True(k2.HasErrors);
        k2.Name = valid64;
        Assert.False(k2.HasErrors);

        // 3. KitPitch: 65 chars (empty is allowed for unused pitch)
        kp.Name = invalid65;
        Assert.True(kp.HasErrors);
        kp.Name = valid64;
        Assert.False(kp.HasErrors);

        // 4. Part: empty, 65 chars, duplicate
        part2.Name = "";
        Assert.True(part2.HasErrors);
        part2.Name = invalid65;
        Assert.True(part2.HasErrors);
        part2.Name = "PartA";
        Assert.True(part2.HasErrors);
        part2.Name = valid64;
        Assert.False(part2.HasErrors);

        // 5. Articulation: empty, 65 chars, duplicate
        a2.Name = "";
        Assert.True(a2.HasErrors);
        a2.Name = invalid65;
        Assert.True(a2.HasErrors);
        a2.Name = "ArticA";
        Assert.True(a2.HasErrors);
        Assert.True(map.HasError());

        // ShellViewModel SaveFileCommand MUST reject save with alert when HasError() is true
        var dialog = new RecordingDialog { SaveFileResult = Path.Combine(Path.GetTempPath(), "should_not_exist.qbd") };
        using var shellVm = new ShellViewModel(new StubNavigationService(), dialog, CreateNoOp<IWindowService>(), new SettingService(null!, null!), map, new UndoManager());
        await shellVm.SaveFileCommand.ExecuteAsync(null);

        Assert.Single(dialog.Alerts);
        Assert.Equal(0, dialog.SaveDialogCalls);
    }

    [Fact]
    public async Task Rt09_2_BrokenQbdFile_ShowsErrorAndPreservesExistingData()
    {
        var tempDir = CreateTempDir();
        try
        {
            var brokenPath = Path.Combine(tempDir, "Broken.qbd");
            File.WriteAllText(brokenPath, "{ \"Plugins\": [ invalid json ");

            var seedPath = Path.Combine(tempDir, "Seed.qbd");
            var map = new MapData();
            map.Plugins.Add(new Plugin { ID = 1, Name = "ExistingPlugin", DisplayOrder = 1 });
            Assert.True(await map.SaveAsync(seedPath));

            var dialog = new RecordingDialog { OpenFileResult = brokenPath };
            using var shellVm = new ShellViewModel(new StubNavigationService(), dialog, CreateNoOp<IWindowService>(), new SettingService(null!, null!), map, new UndoManager());

            await shellVm.OpenFileCommand.ExecuteAsync(null);

            Assert.Single(dialog.Errors);
            Assert.Equal("ExistingPlugin", Assert.Single(map.Plugins).Name);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task Rt09_3_InvalidTsvImport_ShowsErrorAndPreservesExistingKit()
    {
        var tempDir = CreateTempDir();
        try
        {
            var invalidTsv = Path.Combine(tempDir, "InvalidHeader.tsv");
            File.WriteAllLines(invalidTsv, ["Wrong\tHeader\tColumns", "36\tC1\tKick"]);

            var map = new MapData();
            var kit = new Kit { ID = 1, Name = "OriginalKit", DisplayOrder = 1 };
            kit.Pitches.Add(new KitPitch { Pitch = 36, Name = "OriginalKick", DisplayOrder = 1 });
            map.Plugins.Add(new Plugin { ID = 1, Name = "P1", DisplayOrder = 1, Kits = { kit } });

            var dialog = new RecordingDialog { OpenFileResult = invalidTsv };
            using var panelVm = new KitPitchesPanelViewModel(
                map, dialog, CreateNoOp<IWindowService>(), new UndoManager(), new SettingService(null!, null!), new StubMidiService(), kit, sameKit: false);

            await panelVm.ImportCommand.ExecuteAsync(null);

            Assert.Single(dialog.Errors);
            Assert.Equal("OriginalKick", kit.Pitches.Single(p => p.Pitch == 36).Name);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task Rt09_4_MissingMidiFile_ShowsAlertAndClearsPath()
    {
        var map = new MapData();
        var kit = new Kit { ID = 1, Name = "GM", DisplayOrder = 1 };
        map.Plugins.Add(new Plugin { ID = 1, Name = "GM", DisplayOrder = 1, Kits = { kit } });

        var missingPath = Path.Combine(Path.GetTempPath(), $"nonexistent-{Guid.NewGuid():N}.mid");
        var dialog = new RecordingDialog();
        using var vm = new ConvertMidiViewModel(map, dialog, new SettingService(null!, null!))
        {
            BaseOn = kit,
            LastConvertMIDIFilePath = missingPath
        };
        vm.SelectAllCommand.Execute(null);

        await vm.ConvertCommand.ExecuteAsync(null);

        Assert.Single(dialog.Alerts);
        Assert.Equal(string.Empty, vm.LastConvertMIDIFilePath);
    }

    [Fact]
    public async Task Rt09_5_BrokenMidiFile_ShowsErrorWithoutCrashing()
    {
        var tempDir = CreateTempDir();
        try
        {
            var brokenMid = Path.Combine(tempDir, "Broken.mid");
            File.WriteAllText(brokenMid, "NOT A VALID MIDI BINARY FILE");

            var map = new MapData();
            var kit = new Kit { ID = 1, Name = "GM", DisplayOrder = 1 };
            map.Plugins.Add(new Plugin { ID = 1, Name = "GM", DisplayOrder = 1, Kits = { kit } });

            var dialog = new RecordingDialog();
            using var vm = new ConvertMidiViewModel(map, dialog, new SettingService(null!, null!))
            {
                BaseOn = kit,
                LastConvertMIDIFilePath = brokenMid
            };
            vm.SelectAllCommand.Execute(null);

            await vm.ConvertCommand.ExecuteAsync(null);

            Assert.Single(dialog.Errors);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    #endregion

    #region Helpers

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"qbdrummap-rt08-09-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteTempDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static T CreateNoOp<T>() where T : class => DispatchProxy.Create<T, NoOpProxy>();

    private class NoOpProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var returnType = targetMethod?.ReturnType;
            if (returnType == null || returnType == typeof(void))
            {
                return null;
            }

            if (returnType == typeof(Task))
            {
                return Task.CompletedTask;
            }

            if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var resultType = returnType.GetGenericArguments()[0];
                var defaultValue = resultType.IsValueType ? Activator.CreateInstance(resultType) : null;
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType).Invoke(null, [defaultValue]);
            }

            return returnType.IsValueType ? Activator.CreateInstance(returnType) : null;
        }
    }

    private sealed class BindingErrorCaptureSink(ILogSink? inner, List<string> errors) : ILogSink
    {
        public bool IsEnabled(LogEventLevel level, string area)
            => area == LogArea.Binding || (inner?.IsEnabled(level, area) ?? false);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
        {
            if (area == LogArea.Binding && level >= LogEventLevel.Warning)
            {
                errors.Add(messageTemplate);
            }

            inner?.Log(level, area, source, messageTemplate);
        }

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (area == LogArea.Binding && level >= LogEventLevel.Warning)
            {
                errors.Add(string.Format(messageTemplate, propertyValues));
            }

            inner?.Log(level, area, source, messageTemplate, propertyValues);
        }
    }

    private sealed class RecordingDialog : IDialogService
    {
        public string? OpenFileResult { get; set; }
        public string? SaveFileResult { get; set; }
        public bool ConfirmResult { get; set; } = true;
        public int SaveDialogCalls { get; private set; }
        public List<string> Errors { get; } = [];
        public List<string> Alerts { get; } = [];

        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult(OpenFileResult);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "")
        {
            SaveDialogCalls++;
            return Task.FromResult(SaveFileResult);
        }
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(null);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null)
        {
            Alerts.Add(message);
            return Task.CompletedTask;
        }
        public Task ShowErrorAsync(string message, string? title = null)
        {
            Errors.Add(message);
            return Task.CompletedTask;
        }
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(ConfirmResult);
    }

    private sealed class StubNavigationService : INavigationService
    {
        public event EventHandler<string>? Navigated { add { } remove { } }
        public void Initialize(Panel enabledHost, ContentControl disabledHost) { }
        public void UnsubscribeNavigation() { }
        public bool NavigateTo(string pageKey, object? parameter = null) => true;
    }

    private sealed class StubMidiService : IMidiService
    {
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public ObservableCollection<string> MidiInDevices { get; } = [];
        public ObservableCollection<string> MidiOutDevices { get; } = [];
        public string MidiInDevice { get; set; } = string.Empty;
        public string MidiOutDevice { get; set; } = string.Empty;
        public int MidiOutChannel { get; set; } = 10;
        public string MidiInDevState => string.Empty;
        public string MidiOutDevState => string.Empty;
        public int SoundCheckVelocity { get; set; } = 100;
        public int MidiInFixedPitch { get; set; }
        public bool FixedPitchEnabled { get; set; }
        public bool MidiThruEnabled { get; set; }
        public void SendNoteOn(int pitch, bool fixedPitch = false) { }
        public void SendNoteOff(int pitch, bool fixedPitch = false) { }
        public void SendProgramChange(Plugin plugin, Kit kit) { }
        public void SetSoundCheckPitch(int pitch) { }
        public void Dispose() { }
    }

    #endregion
}
