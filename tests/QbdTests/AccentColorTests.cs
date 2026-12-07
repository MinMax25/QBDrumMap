using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Settings;
using Microsoft.Extensions.DependencyInjection;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Models;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.Views;

namespace UnitTest;

// アクセント色がWPF版の23色と一致し、設定画面を経由しても値が失われないことを確認する
public sealed class AccentColorTests : IDisposable
{
    // WPF版（MahApps.Metro 2.4.11）の表示順の名称と色
    private static readonly (string Name, string Color)[] WpfColors =
    [
        ("Amber", "#F0A30A"), ("Blue", "#0078D7"), ("Brown", "#825A2C"), ("Cobalt", "#0050EF"),
        ("Crimson", "#A20025"), ("Cyan", "#1BA1E2"), ("Emerald", "#008A00"), ("Green", "#60A917"),
        ("Indigo", "#6A00FF"), ("Lime", "#A4C400"), ("Magenta", "#D80073"), ("Mauve", "#76608A"),
        ("Olive", "#6D8764"), ("Orange", "#FA6800"), ("Pink", "#F472D0"), ("Purple", "#6459DF"),
        ("Red", "#E51400"), ("Sienna", "#A0522D"), ("Steel", "#647687"), ("Taupe", "#87794E"),
        ("Teal", "#00ABA9"), ("Violet", "#AA00FF"), ("Yellow", "#FEDE06")
    ];

    private readonly LocalizationScope _localization = new();

    public static TheoryData<string> ColorNames => new(WpfColors.Select(x => x.Name));

    public void Dispose()
    {
        _localization.Dispose();
    }

    private static SettingService CreateService(string path) => new(new TomlSettingStore<AppSettings>(path), null!);

    [Fact]
    public void AccentColors_MatchWpfNamesColorsAndOrder()
    {
        using var vm = new SettingViewModel(new SettingService(null!, null!), null!);

        Assert.Equal(
            WpfColors.Select(x => (x.Name, Color.Parse(x.Color))),
            vm.AccentColors.Select(x => (x.Key, ((SolidColorBrush)x.Value).Color)));
    }

    [Theory]
    [MemberData(nameof(ColorNames))]
    public void SupportedColor_IsKeptThroughLoadSaveAndReload(string color)
    {
        using var dir = new TempDir();
        var path = dir.File("Setting.toml");
        File.WriteAllText(path, $"ThemeColor = \"{color}\"\n");
        var service = CreateService(path);

        service.Load();
        service.Save();
        var reloaded = CreateService(path);
        reloaded.Load();

        Assert.Equal(color, reloaded.ThemeColor);
    }

    [Theory]
    [InlineData("ThemeColor = \"NoSuchColor\"\n")]
    [InlineData("ThemeColor = \"steel \"\n")]
    [InlineData("ThemeColor = \"\"\n")]
    [InlineData("Language = \"en-US\"\n")]
    public void InvalidOrMissingColor_FallsBackToSteel(string toml)
    {
        using var dir = new TempDir();
        var path = dir.File("Setting.toml");
        File.WriteAllText(path, toml);
        var service = CreateService(path);

        service.Load();
        service.Save();

        Assert.Equal("Steel", service.ThemeColor);
        Assert.Equal("Steel", new TomlSettingStore<AppSettings>(path).Load().Settings.ThemeColor);
    }

    [Fact]
    public void NullColor_FallsBackToSteel()
    {
        // TOMLはnullを表現できないため、保存先を介さず値を渡す
        var service = new SettingService(new FixedStore(new AppSettings { ThemeColor = null! }), null!);

        service.Load();

        Assert.Equal("Steel", service.ThemeColor);
        Assert.Equal("Steel", ThemeSelectorService.NormalizeAccentColor(null!));
    }

    [Fact]
    public async Task SettingPage_OpenSelectAndReopen_DoesNotLoseTheColor()
    {
        using var dir = new TempDir();
        var path = dir.File("Setting.toml");

        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            foreach (var (name, _) in WpfColors.Append(("NoSuchColor", string.Empty)))
            {
                File.WriteAllText(path, $"ThemeColor = \"{name}\"\n");
                var service = CreateService(path);
                service.Load();
                var expected = ThemeSelectorService.NormalizeAccentColor(name);
                var changes = new List<string>();
                service.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(service.ThemeColor))
                    {
                        changes.Add(service.ThemeColor);
                    }
                };

                using var vm = new SettingViewModel(service, null!);
                var page = new SettingPage(vm);
                var window = new Window { Content = page, Width = 1000, Height = 800 };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var combo = Assert.Single(
                        page.GetVisualDescendants().OfType<ComboBox>(),
                        x => ReferenceEquals(x.ItemsSource, vm.AccentColors));

                    Assert.Equal(expected, combo.SelectedValue);
                    Assert.Empty(changes);

                    // 画面を一度外して戻しても書き戻しが起きないこと
                    window.Content = null;
                    Dispatcher.UIThread.RunJobs();
                    window.Content = page;
                    Dispatcher.UIThread.RunJobs();
                    Assert.Empty(changes);
                    Assert.Equal(expected, service.ThemeColor);
                    Assert.Equal(expected, combo.SelectedValue);

                    combo.SelectedValue =expected == "Violet" ? "Amber" : "Violet";
                    Dispatcher.UIThread.RunJobs();
                    var selected = (string)combo.SelectedValue!;
                    Assert.Equal(selected, service.ThemeColor);

                    service.Save();
                    Assert.Equal(selected, new TomlSettingStore<AppSettings>(path).Load().Settings.ThemeColor);
                }
                finally
                {
                    window.Close();
                }
            }
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData("Cobalt")]
    [InlineData("Steel")]
    public async Task LeavingSettingPageThroughNavigation_KeepsAllSettings(string color)
    {
        using var dir = new TempDir();
        var path = dir.File("Setting.toml");
        File.WriteAllText(path, $"ThemeColor = \"{color}\"\n");

        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var service = CreateService(path);
            service.Load();
            var services = new ServiceCollection();
            DIAttributeRegistrar.Register(services, typeof(QBDrumMap.App).Assembly);
            services.AddSingleton<ISettingService>(service);
            services.AddSingleton<IDialogService>(_ => null!);
            services.AddSingleton<IPageService, PageService>();
            services.AddSingleton<INavigationService, NavigationService>();
            using var provider = services.BuildServiceProvider();
            var navigation = provider.GetRequiredService<INavigationService>();
            var enabledHost = new Panel();
            var disabledHost = new ContentControl();
            var window = new Window { Content = new Grid { Children = { enabledHost, disabledHost } }, Width = 1000, Height = 800 };
            var changes = new List<string>();
            service.PropertyChanged += (_, e) => changes.Add(e.PropertyName!);
            window.Show();
            try
            {
                navigation.Initialize(enabledHost, disabledHost);
                // 2回目は作り直されたページで確認する
                for (var i = 0; i < 2; i++)
                {
                    navigation.NavigateTo(typeof(SettingViewModel).FullName!);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    navigation.UnsubscribeNavigation();
                    Dispatcher.UIThread.RunJobs();
                    navigation.Initialize(enabledHost, disabledHost);
                }

                Assert.Empty(changes);
                Assert.Equal(color, service.ThemeColor);
                service.Save();
                Assert.Equal(color, new TomlSettingStore<AppSettings>(path).Load().Settings.ThemeColor);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private sealed class FixedStore(AppSettings settings) : ISettingStore<AppSettings>
    {
        public SettingLoadResult<AppSettings> Load() => new(SettingLoadStatus.Loaded, settings);

        public void Save(AppSettings value)
        {
        }
    }
}
