#nullable disable
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Contracts.ViewModels;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;

namespace UnitTest;

// MIDI ThruはPlugin画面だけで有効にする
public sealed class MidiThruScopeTests
{
    private sealed class Driver : IMidiOutDriver, IMidiOutPort
    {
        public List<string> Log { get; } = new();

        public IMidiOutPort Open(string deviceName) => this;

        public bool SendShort(uint message)
        {
            Log.Add(message.ToString("X6"));
            return true;
        }

        public Task<bool> SendSysExAsync(byte[] data) => Task.FromResult(true);

        public void Reset()
        {
        }

        public void Dispose()
        {
        }
    }

    public class NavigationProxy : DispatchProxy
    {
        public Func<string, bool> Navigate { get; set; }

        protected override object Invoke(MethodInfo targetMethod, object[] args)
            => targetMethod.Name == nameof(INavigationService.NavigateTo) ? Navigate((string)args[0]) : null;
    }

    private sealed class App : IDisposable
    {
        private readonly ServiceProvider _provider;
        private INavigationAware _current;

        public Driver Driver { get; } = new();

        public MapData Map { get; }

        public IMidiService Midi { get; }

        public PluginViewModel Page { get; }

        public ShellViewModel Shell { get; }

        public Plugin Plugin { get; } = new() { ID = 1, Name = "Plugin", MidiOutDevice = "Port A" };

        public Kit Kit { get; } = new() { ID = 1, Name = "Kit" };

        public Kit OtherKit { get; } = new() { ID = 2, Name = "Other" };

        public App()
        {
            var services = new ServiceCollection();
            var context = new HostBuilderContext(new Dictionary<object, object>())
            {
                Configuration = new ConfigurationBuilder().Build(),
            };
            var app = RuntimeHelpers.GetUninitializedObject(typeof(QBDrumMap.App));
            typeof(QBDrumMap.App)
                .GetMethod("ConfigureServices", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(app, [context, services]);
            var navigation = DispatchProxy.Create<INavigationService, NavigationProxy>();
            services.Replace(ServiceDescriptor.Singleton(navigation));
            services.Replace(ServiceDescriptor.Singleton<IMidiOutDriver>(Driver));
            _provider = services.BuildServiceProvider();

            foreach (var kit in new[] { Kit, OtherKit })
            {
                kit.Pitches.Add(new KitPitch { Pitch = 38, Name = "Snare" });
                Plugin.Kits.Add(kit);
            }

            Map = _provider.GetRequiredService<MapData>();
            Map.Plugins.Add(Plugin);
            Midi = _provider.GetRequiredService<IMidiService>();
            Page = _provider.GetRequiredService<PluginViewModel>();
            Shell = _provider.GetRequiredService<ShellViewModel>();

            var other = DispatchProxy.Create<INavigationAware, IgnoreProxy>();
            ((NavigationProxy)(object)navigation).Navigate = key =>
            {
                var next = key == typeof(PluginViewModel).FullName ? (INavigationAware)Page : other;
                if (next == _current)
                {
                    return false;
                }

                _current?.OnNavigatedFrom();
                _current = next;
                next.OnNavigatedTo(null);
                return true;
            };
        }

        public void Go<TPage>() => Shell.SelectedMenuItem = Shell.MenuItems.First(x => x.TargetPageType == typeof(TPage));

        public void SelectKit()
        {
            Go<PluginViewModel>();
            Page.SelectedPlugin = Plugin;
            Page.ContentViewModel.SelectedKit = Kit;
        }

        public bool SendsManualNote()
        {
            Driver.Log.Clear();
            Midi.SendNoteOn(38);
            return Driver.Log.Count > 0;
        }

        // MIDI入力のコールバックを直接呼ぶ(MIM_DATA、ch1のNote On)
        public bool ForwardsExternalNote()
        {
            Driver.Log.Clear();
            typeof(MidiService)
                .GetMethod("OnMidiInMessage", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(Midi, [IntPtr.Zero, 0x3C3, IntPtr.Zero, (IntPtr)0x642690, IntPtr.Zero]);
            return Driver.Log.Count > 0;
        }

        public void Dispose() => _provider.Dispose();
    }

    public class IgnoreProxy : DispatchProxy
    {
        protected override object Invoke(MethodInfo targetMethod, object[] args) => null;
    }

    private static Task Run(Action<App> test)
        => HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var app = new App();
            test(app);
        }, CancellationToken.None);

    private static void AssertThru(App app, bool enabled)
    {
        Assert.Equal(enabled, app.Midi.MidiThruEnabled);
        Assert.Equal(enabled, app.SendsManualNote());
        Assert.Equal(enabled, app.ForwardsExternalNote());
    }

    [Fact]
    public Task SelectedKit_IsEnabled_DisabledElsewhere_AndEnabledAgainOnReturn() => Run(app =>
    {
        app.SelectKit();
        AssertThru(app, true);

        app.Go<PartsViewModel>();
        AssertThru(app, false);

        app.Go<PluginViewModel>();
        AssertThru(app, true);
    });

    [Fact]
    public Task WithoutKit_StaysDisabled() => Run(app =>
    {
        app.Go<PluginViewModel>();
        app.Page.SelectedPlugin = app.Plugin;
        app.Go<PartsViewModel>();
        app.Go<PluginViewModel>();

        AssertThru(app, false);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task RemovedKit_IsDisabled(bool whileAway) => Run(app =>
    {
        app.SelectKit();
        if (whileAway) app.Go<PartsViewModel>();
        app.Plugin.Kits.Remove(app.Kit);
        if (!whileAway) app.Page.ContentViewModel.SelectedKit = null;
        if (whileAway) app.Go<PluginViewModel>();

        AssertThru(app, false);
    });

    // 他の画面を表示中に、キャッシュされたPlugin画面の選択が変わっても有効にしない
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task SelectionChangeWhileAway_StaysDisabled(bool changePlugin) => Run(app =>
    {
        app.SelectKit();
        app.Go<PartsViewModel>();

        // 一時的な有効化でも入力は別スレッドから転送されるため、途中の状態も確認する
        var leaked = new List<bool>();
        app.Midi.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IMidiService.MidiThruEnabled) && app.Midi.MidiThruEnabled)
            {
                leaked.Add(app.ForwardsExternalNote());
            }
        };

        if (changePlugin)
        {
            app.Page.SelectedPlugin = null;
            app.Page.SelectedPlugin = app.Plugin;
        }

        app.Page.ContentViewModel.SelectedKit = app.OtherKit;
        Assert.Empty(leaked);
        AssertThru(app, false);

        app.Go<PluginViewModel>();
        AssertThru(app, true);
    });

    [Fact]
    public Task ReselectingTheCurrentPage_KeepsTheState() => Run(app =>
    {
        app.SelectKit();
        app.Shell.SelectedMenuItem = null;
        app.Go<PluginViewModel>();

        AssertThru(app, true);
    });
}
