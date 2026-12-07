using libQBAvalonia.Settings;
using QBDrumMap.Services;
using Xunit;

namespace UnitTest;

public sealed class ShutdownCoordinatorTests
{
    private const string SettingFile = @"C:\Users\test\AppData\Roaming\QBDrumMap\Setting.toml";

    // 呼び出し順と回数を記録する。StopAsync の完了は呼び出し側が制御する
    private sealed class ShutdownSpy
    {
        public List<string> Calls { get; } = new();

        public List<string> Logs { get; } = new();

        public List<Exception> ReportedSaveFailures { get; } = new();

        public TaskCompletionSource StopStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource StopCompletion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Exception? SaveException { get; set; }

        public Exception? StopException { get; set; }

        public Exception? DisposeException { get; set; }

        public Exception? RequestException { get; set; }

        public bool RequestResult { get; set; } = true;

        public ShutdownCoordinator Create()
        {
            return new ShutdownCoordinator(
                saveSettings: () =>
                {
                    Calls.Add("save");
                    if (SaveException != null)
                    {
                        throw SaveException;
                    }
                },
                stopHostAsync: async () =>
                {
                    Calls.Add("stop");
                    StopStarted.SetResult();
                    await StopCompletion.Task;
                    if (StopException != null)
                    {
                        throw StopException;
                    }
                },
                disposeHost: () =>
                {
                    Calls.Add("dispose");
                    if (DisposeException != null)
                    {
                        throw DisposeException;
                    }
                },
                reportSaveFailure: exception => ReportedSaveFailures.Add(exception),
                requestShutdown: () =>
                {
                    Calls.Add("request");
                    if (RequestException != null)
                    {
                        throw RequestException;
                    }

                    return RequestResult;
                },
                logError: (message, _) => Logs.Add(message));
        }
    }

    private static Exception SaveFailure() => new SettingSaveException(SettingFile, new IOException("disk full"));

    [Fact]
    public async Task NormalShutdown_SavesStopsDisposesThenRequestsOnce()
    {
        var spy = new ShutdownSpy();
        var coordinator = spy.Create();

        Assert.True(coordinator.TryBeginShutdown());
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopping, coordinator.State);

        // StopAsync の完了前は Dispose も終了要求も行われない
        await spy.StopStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "save", "stop" }, spy.Calls);

        spy.StopCompletion.SetResult();
        await coordinator.ShutdownTask;

        Assert.Equal(new[] { "save", "stop", "dispose", "request" }, spy.Calls);
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopped, coordinator.State);
        Assert.Empty(spy.ReportedSaveFailures);
    }

    [Fact]
    public async Task ReentrantShutdownRequests_RunTheSequenceOnlyOnce()
    {
        var spy = new ShutdownSpy();
        var coordinator = spy.Create();

        Assert.True(coordinator.TryBeginShutdown());
        var firstTask = coordinator.ShutdownTask;

        Assert.False(coordinator.TryBeginShutdown());
        Assert.False(coordinator.TryBeginShutdown());

        spy.StopCompletion.SetResult();
        await firstTask;

        Assert.False(coordinator.TryBeginShutdown());
        Assert.Equal(new[] { "save", "stop", "dispose", "request" }, spy.Calls);
    }

    [Fact]
    public async Task ConcurrentShutdownRequests_StartOnlyOnce()
    {
        var spy = new ShutdownSpy();
        var coordinator = spy.Create();

        var results = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(coordinator.TryBeginShutdown)));

        Assert.Equal(1, results.Count(started => started));
        spy.StopCompletion.SetResult();
        await coordinator.ShutdownTask;
        Assert.Equal(1, spy.Calls.Count(call => call == "dispose"));
        Assert.Equal(1, spy.Calls.Count(call => call == "request"));
    }

    [Fact]
    public async Task SaveFailure_StillStopsDisposesReportsAndRequestsShutdown()
    {
        var spy = new ShutdownSpy { SaveException = SaveFailure() };
        var coordinator = spy.Create();

        coordinator.TryBeginShutdown();
        spy.StopCompletion.SetResult();
        await coordinator.ShutdownTask;

        Assert.Equal(new[] { "save", "stop", "dispose", "request" }, spy.Calls);
        Assert.Single(spy.ReportedSaveFailures);
        Assert.IsType<SettingSaveException>(spy.ReportedSaveFailures[0]);
    }

    [Fact]
    public async Task StopFailure_StillDisposesAfterStopCompletesAndRequestsShutdown()
    {
        var spy = new ShutdownSpy { StopException = new InvalidOperationException("stop failed") };
        var coordinator = spy.Create();

        coordinator.TryBeginShutdown();
        await spy.StopStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "save", "stop" }, spy.Calls);

        spy.StopCompletion.SetResult();
        await coordinator.ShutdownTask;

        Assert.Equal(new[] { "save", "stop", "dispose", "request" }, spy.Calls);
        Assert.Contains(spy.Logs, message => message.Contains("ホストの停止に失敗"));
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopped, coordinator.State);
    }

    [Fact]
    public async Task DisposeFailure_StillRequestsShutdown()
    {
        var spy = new ShutdownSpy { DisposeException = new InvalidOperationException("dispose failed") };
        var coordinator = spy.Create();

        coordinator.TryBeginShutdown();
        spy.StopCompletion.SetResult();
        await coordinator.ShutdownTask;

        Assert.Equal(new[] { "save", "stop", "dispose", "request" }, spy.Calls);
        Assert.Contains(spy.Logs, message => message.Contains("ホストの破棄に失敗"));
    }

    [Fact]
    public async Task RequestFailure_IsLoggedAndTaskCompletesWithoutFault()
    {
        var spy = new ShutdownSpy { RequestException = new InvalidOperationException("request failed") };
        var coordinator = spy.Create();

        coordinator.TryBeginShutdown();
        spy.StopCompletion.SetResult();

        await coordinator.ShutdownTask;

        Assert.True(coordinator.ShutdownTask.IsCompletedSuccessfully);
        Assert.Contains(spy.Logs, message => message.Contains("終了要求に失敗"));
    }

    [Fact]
    public async Task AllStepsFailing_ShutdownTaskNeverFaults()
    {
        var spy = new ShutdownSpy
        {
            SaveException = SaveFailure(),
            StopException = new InvalidOperationException("stop failed"),
            DisposeException = new InvalidOperationException("dispose failed"),
            RequestResult = false,
        };
        var coordinator = spy.Create();

        coordinator.TryBeginShutdown();
        spy.StopCompletion.SetResult();

        await coordinator.ShutdownTask;

        Assert.True(coordinator.ShutdownTask.IsCompletedSuccessfully);
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopped, coordinator.State);
    }

    [Fact]
    public async Task ExitDuringStopping_DoesNotDisposeWhileStopIsRunning()
    {
        var spy = new ShutdownSpy();
        var coordinator = spy.Create();

        coordinator.TryBeginShutdown();
        await spy.StopStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        coordinator.RunSynchronousShutdown("Exit");

        Assert.Equal(new[] { "save", "stop" }, spy.Calls);
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopping, coordinator.State);
        Assert.Contains(spy.Logs, message => message.Contains("終了処理の実行中"));

        spy.StopCompletion.SetResult();
        await coordinator.ShutdownTask;

        Assert.Equal(new[] { "save", "stop", "dispose", "request" }, spy.Calls);
    }

    [Fact]
    public void SynchronousShutdownWhileRunning_SavesAndDisposesOnce_WithoutStopOrRequest()
    {
        var spy = new ShutdownSpy();
        var coordinator = spy.Create();

        coordinator.RunSynchronousShutdown("Exit");
        coordinator.RunSynchronousShutdown("Exit");

        Assert.Equal(new[] { "save", "dispose" }, spy.Calls);
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopped, coordinator.State);
        Assert.False(coordinator.TryBeginShutdown());
    }

    [Fact]
    public void SynchronousShutdown_SavesAndDisposesWithoutWaitingForStop()
    {
        var spy = new ShutdownSpy();
        var coordinator = spy.Create();

        coordinator.RunSynchronousShutdown("OSShutdown");

        Assert.DoesNotContain("stop", spy.Calls);
        Assert.Equal(new[] { "save", "dispose" }, spy.Calls);
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopped, coordinator.State);
    }

    [Fact]
    public void SynchronousShutdown_SaveAndDisposeFailures_AreLoggedAndDisposeStillRuns()
    {
        var spy = new ShutdownSpy
        {
            SaveException = SaveFailure(),
            DisposeException = new InvalidOperationException("dispose failed"),
        };
        var coordinator = spy.Create();

        coordinator.RunSynchronousShutdown("OSShutdown");

        Assert.Equal(new[] { "save", "dispose" }, spy.Calls);
        Assert.Equal(2, spy.Logs.Count);
        Assert.Equal(ShutdownCoordinator.ShutdownState.Stopped, coordinator.State);
    }
}
