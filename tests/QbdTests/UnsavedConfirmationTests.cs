using System.Reflection;
using Avalonia.Controls;
using libQBAvalonia.DialogServices;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.ViewModels;
using Xunit;

namespace UnitTest;

public class UnsavedConfirmationTests
{
    [Theory]
    [InlineData("en-US", "Save", "Don't Save", "Cancel")]
    [InlineData("ja-JP", "保存", "保存しない", "キャンセル")]
    public void SaveChoiceLabelsAreLocalized(string cultureName, string save, string discard, string cancel)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(cultureName);
        Assert.Equal(save, QBDrumMap.Resources.ResourceManager.GetString("Button_Save", culture));
        Assert.Equal(discard, QBDrumMap.Resources.ResourceManager.GetString("Button_DontSave", culture));
        Assert.Equal(cancel, QBDrumMap.Resources.ResourceManager.GetString("Button_UnsavedCancel", culture));
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Open")]
    [InlineData("Close")]
    public async Task UnmodifiedDocumentDoesNotPrompt(string operation)
    {
        var f = new Fixture();
        Assert.True(await f.Run(operation));
        Assert.Equal(0, f.Dialog.ConfirmationCalls);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Open")]
    [InlineData("Close")]
    public async Task CancelStopsEachOperation(string operation)
    {
        var f = new Fixture(); f.MakeDirty(); f.Dialog.Result = ThreeButtonDialogResult.Third;
        Assert.False(await f.Run(operation));
        Assert.Equal(1, f.Dialog.ConfirmationCalls); Assert.Equal(0, f.Dialog.SaveCalls); Assert.Equal(0, f.Dialog.OpenCalls);
        Assert.Single(f.Map.Parts);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Open")]
    [InlineData("Close")]
    public async Task DontSaveContinuesWithoutSaving(string operation)
    {
        var f = new Fixture(); f.MakeDirty(); f.Dialog.Result = ThreeButtonDialogResult.Second;
        Assert.True(await f.Run(operation));
        Assert.Equal(1, f.Dialog.ConfirmationCalls); Assert.Equal(0, f.Dialog.SaveCalls);
        Assert.Equal(operation == "Open" ? 1 : 0, f.Dialog.OpenCalls);
        Assert.Equal(operation == "New" ? 0 : 1, f.Map.Parts.Count);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Open")]
    [InlineData("Close")]
    public async Task CancelledSaveStopsEachOperation(string operation)
    {
        var f = new Fixture(); f.MakeDirty(); f.Dialog.Result = ThreeButtonDialogResult.First;
        Assert.False(await f.Run(operation));
        Assert.Equal(1, f.Dialog.SaveCalls); Assert.Equal(0, f.Dialog.OpenCalls); Assert.Single(f.Map.Parts);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Open")]
    [InlineData("Close")]
    public async Task FailedSaveStopsEachOperation(string operation)
    {
        var f = new Fixture(); f.MakeDirty(); f.Dialog.Result = ThreeButtonDialogResult.First;
        f.Dialog.SavePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing", "file.qbd");
        Assert.False(await f.Run(operation));
        Assert.Equal(1, f.Dialog.SaveCalls); Assert.Equal(1, f.Dialog.ErrorCalls); Assert.Equal(0, f.Dialog.OpenCalls); Assert.Single(f.Map.Parts);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Open")]
    [InlineData("Close")]
    public async Task SuccessfulSaveContinuesEachOperation(string operation)
    {
        var f = new Fixture(); f.MakeDirty(); f.Dialog.Result = ThreeButtonDialogResult.First;
        var file = Path.Combine(Path.GetTempPath(), $"qbd-three-button-{Guid.NewGuid():N}.qbd");
        try
        {
            f.Dialog.SavePath = file;
            Assert.True(await f.Run(operation));
            Assert.True(File.Exists(file)); Assert.Equal(1, f.Dialog.SaveCalls);
            Assert.Equal(operation == "Open" ? 1 : 0, f.Dialog.OpenCalls);
            Assert.Equal(operation == "New" ? 0 : 1, f.Map.Parts.Count);
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenLoadsTheSelectedFileAfterDiscardOrSuccessfulSave(bool saveFirst)
    {
        var f = new Fixture(); f.MakeDirty();
        f.Dialog.Result = saveFirst ? ThreeButtonDialogResult.First : ThreeButtonDialogResult.Second;
        var openPath = Path.Combine(Path.GetTempPath(), $"qbd-open-{Guid.NewGuid():N}.qbd");
        var savePath = Path.Combine(Path.GetTempPath(), $"qbd-save-{Guid.NewGuid():N}.qbd");
        try
        {
            var incoming = new MapData(); incoming.Parts.Add(new Part { Name = "Incoming" });
            Assert.True(await incoming.SaveAsync(openPath));
            f.Dialog.OpenPath = openPath; f.Dialog.SavePath = savePath;
            Assert.True(await f.Run("Open"));
            Assert.Equal("Incoming", Assert.Single(f.Map.Parts).Name);
            Assert.Equal(saveFirst ? 1 : 0, f.Dialog.SaveCalls);
            Assert.Equal(saveFirst, File.Exists(savePath));
        }
        finally
        {
            if (File.Exists(openPath)) File.Delete(openPath);
            if (File.Exists(savePath)) File.Delete(savePath);
        }
    }

    private sealed class Fixture
    {
        public MapData Map { get; } = new();
        public FakeDialog Dialog { get; } = new();
        public ShellViewModel Shell { get; }
        public Fixture()
        {
            Shell = new ShellViewModel(DispatchProxy.Create<INavigationService, DefaultProxy>(), Dialog, null!,
                DispatchProxy.Create<ISettingService, DefaultProxy>(), Map, DispatchProxy.Create<IUndoManager, DefaultProxy>());
        }
        public void MakeDirty() { Map.Parts.Add(new Part { Name = "Test Part" }); Assert.True(Map.IsModified()); }
        public Task<bool> Run(string operation) => HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            if (operation == "Close") return await Shell.ConfirmCloseAsync();
            if (operation == "New") { await Shell.NewFileCommand.ExecuteAsync(null); return Map.Parts.Count == 0; }
            await Shell.OpenFileCommand.ExecuteAsync(null); return Dialog.OpenCalls > 0;
        }, TestContext.Current.CancellationToken);
    }

    public class DefaultProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var type = method!.ReturnType;
            return type != typeof(void) && type.IsValueType ? Activator.CreateInstance(type) : null;
        }
    }

    private sealed class FakeDialog : IDialogService
    {
        public ThreeButtonDialogResult Result { get; set; } = ThreeButtonDialogResult.Third;
        public string? SavePath { get; set; }
        public string? OpenPath { get; set; }
        public int ConfirmationCalls { get; private set; }
        public int SaveCalls { get; private set; }
        public int OpenCalls { get; private set; }
        public int ErrorCalls { get; private set; }
        public Task<ThreeButtonDialogResult> ShowThreeButtonDialogAsync(ThreeButtonDialogOptions options)
        {
            ConfirmationCalls++;
            Assert.True(options.ShowThirdButton);
            Assert.Equal(ThreeButtonDialogResult.First, options.DefaultButton);
            Assert.False(string.IsNullOrWhiteSpace(options.FirstButtonText));
            Assert.False(string.IsNullOrWhiteSpace(options.SecondButtonText));
            Assert.False(string.IsNullOrWhiteSpace(options.ThirdButtonText));
            return Task.FromResult(Result);
        }
        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") { OpenCalls++; return Task.FromResult<string?>(OpenPath); }
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") { SaveCalls++; return Task.FromResult<string?>(SavePath); }
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(null);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => throw new InvalidOperationException("Unexpected legacy dialog");
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null) { ErrorCalls++; return Task.CompletedTask; }
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => throw new InvalidOperationException("Unexpected legacy dialog");
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => throw new InvalidOperationException("Unexpected legacy dialog");
    }
}
