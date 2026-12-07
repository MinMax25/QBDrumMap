using Avalonia.Threading;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.Settings;
using Xunit;
using QBDrumMap.Models;
using QBDrumMap.Services;

namespace UnitTest;

public sealed class StartupNoticeTests : IDisposable
{
    private const string FilePath = @"C:\Users\test\AppData\Roaming\QBDrumMap\Setting.toml";

    private readonly LocalizationScope _localization = new();

    public StartupNoticeTests()
    {
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.SetCulture("en-US");
    }

    public void Dispose() => _localization.Dispose();

    [Fact]
    public void FromReport_ReturnsNullWhenThereIsNothingToTell()
    {
        Assert.Null(StartupNotice.FromReport(FilePath, new SettingLoadReport(null, null)));
    }

    [Fact]
    public void FromReport_InvalidFile_MentionsDefaultsAndTheBackupPath()
    {
        var backup = FilePath + ".20261121-153012.bak";

        var message = StartupNotice.FromReport(FilePath, new SettingLoadReport(backup, null));

        Assert.Contains(FilePath, message);
        Assert.Contains(backup, message);
        Assert.Contains("invalid", message);
        Assert.Contains("default settings", message);
    }

    [Fact]
    public void FromReport_InvalidLanguage_MentionsTheCodeAndFallback()
    {
        var message = StartupNotice.FromReport(FilePath, new SettingLoadReport(null, "xx-broken"));

        Assert.Contains("xx-broken", message);
        Assert.Contains("en-US", message);
    }

    [Fact]
    public void HostFailure_UsesGeneralMessageInsteadOfSettingFileMessage()
    {
        var message = StartupNotice.HostFailure(new InvalidOperationException("host broke"));

        Assert.Contains("unexpected error", message);
        Assert.Contains("host broke", message);
        Assert.DoesNotContain("Settings file", message);
    }

    [Fact]
    public void StartupFailure_DistinguishesReadFailureFromBackupFailure()
    {
        var io = new IOException("sharing violation");

        var read = StartupNotice.StartupFailure(new SettingReadException(FilePath, io), FilePath);
        var backup = StartupNotice.StartupFailure(new SettingBackupException(FilePath, io), FilePath);

        Assert.Contains("could not be read", read);
        Assert.Contains("could not be backed up", backup);
        foreach (var message in new[] { read, backup })
        {
            Assert.Contains(FilePath, message);
            Assert.Contains("sharing violation", message);
            Assert.Contains("cannot start", message);
        }
    }

    [Fact]
    public void StartupFailure_UnexpectedException_IsReportedAsUnreadableWithTheDefaultPath()
    {
        var message = StartupNotice.StartupFailure(new InvalidOperationException("boom"), FilePath);

        Assert.Contains("could not be read", message);
        Assert.Contains(FilePath, message);
        Assert.Contains("boom", message);
    }

    [Fact]
    public void SaveFailure_MentionsTheFileAndTheReason()
    {
        var message = StartupNotice.SaveFailure(new SettingSaveException(FilePath, new IOException("disk full")));

        Assert.Contains(FilePath, message);
        Assert.Contains("disk full", message);
        Assert.Contains("could not be saved", message);
    }

    [Fact]
    public void Messages_AreLocalized()
    {
        LocalizationManager.Instance.SetCulture("ja-JP");

        var message = StartupNotice.SaveFailure(new SettingSaveException(FilePath, new IOException("x")));

        Assert.Contains("保存できませんでした", message);
    }

    [Fact]
    public async Task Dialog_ShowsWithoutOwnerAndClosesWhenConfirmed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await HeadlessTestSession.Instance.Value.Dispatch(
            async () =>
            {
                var dialog = StartupNotice.CreateDialog("QBDrumMap", "message body", DialogType.Error);
                var vm = (GenericDialogViewModel)dialog.DataContext!;
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                dialog.Closed += (_, _) => closed.SetResult();

                dialog.Show();
                try
                {
                    Assert.True(dialog.IsVisible);
                    Assert.Equal("message body", vm.Message);
                    Assert.False(vm.ShowCancel);

                    vm.OkCommand.Execute(null);
                    await closed.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

                    Assert.False(dialog.IsVisible);
                }
                finally
                {
                    if (dialog.IsVisible)
                    {
                        dialog.Close();
                    }
                }

                return true;
            },
            cancellationToken);
    }

    [Fact]
    public async Task TryShowAndWait_DialogThatCannotBeShown_ReturnsFalseInsteadOfBlockingOrThrowing()
    {
        var result = true;

        await HeadlessTestSession.Instance.Value.Dispatch(
            () =>
            {
                var dialog = StartupNotice.CreateDialog("QBDrumMap", "save failed", DialogType.Error);
                dialog.Show();
                dialog.Close();

                result = StartupNotice.TryShowAndWait(dialog);
            },
            CancellationToken.None);

        Assert.False(result);
    }

    [Fact]
    public async Task TryShowAndWait_ShowableDialog_WaitsUntilClosedAndReturnsTrue()
    {
        var result = false;

        await HeadlessTestSession.Instance.Value.Dispatch(
            () =>
            {
                var dialog = StartupNotice.CreateDialog("QBDrumMap", "save failed", DialogType.Error);
                var vm = (GenericDialogViewModel)dialog.DataContext!;
                Dispatcher.UIThread.Post(() => vm.OkCommand.Execute(null));

                result = StartupNotice.TryShowAndWait(dialog);
            },
            CancellationToken.None);

        Assert.True(result);
    }

    [Fact]
    public async Task ShowAndWait_ReturnsOnlyAfterTheDialogIsClosed()
    {
        var returned = false;

        await HeadlessTestSession.Instance.Value.Dispatch(
            () =>
            {
                var dialog = StartupNotice.CreateDialog("QBDrumMap", "save failed", DialogType.Error);
                var vm = (GenericDialogViewModel)dialog.DataContext!;

                Dispatcher.UIThread.Post(() =>
                {
                    Assert.False(returned);
                    vm.OkCommand.Execute(null);
                });

                StartupNotice.ShowAndWait(dialog);
                returned = true;

                Assert.False(dialog.IsVisible);
            },
            CancellationToken.None);

        Assert.True(returned);
    }
}
