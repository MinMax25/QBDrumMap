using libQBAvalonia.DialogServices;
using libQBAvalonia.Settings;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Models;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;

namespace UnitTest;

public sealed class ConvertMidiPathTests
{
    [Fact]
    public async Task RememberedPathIsOnlyADialogHintAndTracksSelectionAndDrop()
    {
        using var directory = new TempDir();
        string settingsFile = directory.File("Setting.toml");
        string first = directory.File("first.mid");
        string second = directory.File("second.mid");
        File.WriteAllBytes(first, [1]);
        File.WriteAllBytes(second, [2]);
        File.WriteAllText(settingsFile, "Language = \"en-US\"\n");
        var settings = new SettingService(new TomlSettingStore<AppSettings>(settingsFile), null!);
        settings.Load();
        Assert.Equal(string.Empty, settings.LastConvertMidiFilePath);
        var dialog = new PathDialog { Result = first };
        using (var vm = new ConvertMidiViewModel(new MapData(), dialog, settings))
        {
            Assert.Equal(string.Empty, vm.LastConvertMIDIFilePath);
            Assert.False(vm.CanDragMidi);
            Assert.False(vm.ConvertCommand.CanExecute(null));
            await vm.OpenFileCommand.ExecuteAsync(null);
            Assert.Equal(first, settings.LastConvertMidiFilePath);
            dialog.Result = null;
            await vm.OpenFileCommand.ExecuteAsync(null);
            Assert.Equal(first, dialog.InitialPath);
            Assert.Equal(first, vm.LastConvertMIDIFilePath);
            Assert.Equal(first, settings.LastConvertMidiFilePath);
            vm.DropFileCommand.Execute(second);
            Assert.Equal(second, settings.LastConvertMidiFilePath);
            vm.DropFileCommand.Execute(directory.File("missing.mid"));
            vm.DropFileCommand.Execute(settingsFile);
            Assert.Equal(second, settings.LastConvertMidiFilePath);
        }
        settings.Save();
        var restored = new SettingService(new TomlSettingStore<AppSettings>(settingsFile), null!);
        restored.Load();
        Assert.Equal(second, restored.LastConvertMidiFilePath);
        using var restarted = new ConvertMidiViewModel(new MapData(), dialog, restored);
        Assert.Equal(string.Empty, restarted.LastConvertMIDIFilePath);
        Assert.False(restarted.CanDragMidi);
        await restarted.OpenFileCommand.ExecuteAsync(null);
        Assert.Equal(second, dialog.InitialPath);
        File.Delete(second);
        await restarted.OpenFileCommand.ExecuteAsync(null);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), dialog.InitialPath);
        Assert.Equal(second, restored.LastConvertMidiFilePath);
    }

    private sealed class PathDialog : IDialogService
    {
        public string? Result { get; set; }
        public string? InitialPath { get; private set; }
        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") { InitialPath = path; return Task.FromResult(Result); }
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(null);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null) => Task.CompletedTask;
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
    }
}
