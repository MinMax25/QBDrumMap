using System.Runtime.CompilerServices;
using Avalonia.Controls;
using libQBAvalonia.Attributes;
using Microsoft.Extensions.DependencyInjection;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Contracts.ViewModels;
using QBDrumMap.Services;
using Xunit;

namespace UnitTest;

public class PageLifecycleTests
{
    #region Test Doubles

    private sealed class SharedService : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    private sealed class Tracker
    {
        public List<string> Log { get; } = [];

        public bool ThrowCachedTo { get; set; }

        public int Created(string name) => Log.Count(l => l == $"ctor:{name}");

        public int Disposed(string name) => Log.Count(l => l == $"dispose:{name}");

        public int Alive(string name) => Created(name) - Disposed(name);
    }

    private abstract class TrackedViewModel : INavigationAware, IDisposable
    {
        private readonly Tracker _tracker;

        protected Tracker Tracker => _tracker;

        protected TrackedViewModel(Tracker tracker, SharedService shared)
        {
            _tracker = tracker;
            Shared = shared;
            _tracker.Log.Add($"ctor:{GetType().Name}");
        }

        public SharedService Shared { get; }

        public virtual void OnNavigatedTo(object parameter) => _tracker.Log.Add($"to:{GetType().Name}");

        public void OnNavigatedFrom() => _tracker.Log.Add($"from:{GetType().Name}");

        public void Dispose() => _tracker.Log.Add($"dispose:{GetType().Name}");
    }

    private sealed class CachedViewModel(Tracker t, SharedService s) : TrackedViewModel(t, s);

    private sealed class TransientViewModel(Tracker t, SharedService s) : TrackedViewModel(t, s);

    private sealed class OtherTransientViewModel(Tracker t, SharedService s) : TrackedViewModel(t, s);

    private sealed class ThrowOnToViewModel(Tracker t, SharedService s) : TrackedViewModel(t, s)
    {
        public override void OnNavigatedTo(object parameter)
        {
            base.OnNavigatedTo(parameter);
            throw new InvalidOperationException("to failed");
        }
    }

    private sealed class ThrowOnToCachedViewModel(Tracker t, SharedService s) : TrackedViewModel(t, s)
    {
        public override void OnNavigatedTo(object parameter)
        {
            base.OnNavigatedTo(parameter);
            if (Tracker.ThrowCachedTo)
            {
                throw new InvalidOperationException("cached to failed");
            }
        }
    }

    private sealed class ThrowOnToCachedView : UserControl
    {
        public ThrowOnToCachedView(ThrowOnToCachedViewModel vm) => DataContext = vm;
    }

    private sealed class ThrowOnToView : UserControl
    {
        public ThrowOnToView(ThrowOnToViewModel vm) => DataContext = vm;
    }

    private sealed class BrokenViewModel : TrackedViewModel
    {
        public BrokenViewModel(Tracker t, SharedService s) : base(t, s)
        {
            throw new InvalidOperationException("broken");
        }
    }

    private sealed class CachedView : UserControl
    {
        public CachedView(CachedViewModel vm) => DataContext = vm;
    }

    private sealed class TransientView : UserControl
    {
        public TransientView(TransientViewModel vm) => DataContext = vm;
    }

    private sealed class OtherTransientView : UserControl
    {
        public OtherTransientView(OtherTransientViewModel vm) => DataContext = vm;
    }

    private sealed class BrokenView : UserControl
    {
        public BrokenView(BrokenViewModel vm) => DataContext = vm;
    }

    private static readonly string Cached = typeof(CachedViewModel).FullName!;
    private static readonly string Transient = typeof(TransientViewModel).FullName!;
    private static readonly string OtherTransient = typeof(OtherTransientViewModel).FullName!;
    private static readonly string ThrowOnTo = typeof(ThrowOnToViewModel).FullName!;
    private static readonly string ThrowOnToCached = typeof(ThrowOnToCachedViewModel).FullName!;
    private static readonly string Broken = typeof(BrokenViewModel).FullName!;

    private sealed class Fixture : IDisposable
    {
        public ServiceProvider Root { get; }

        public Tracker Tracker { get; } = new();

        public SharedService Shared { get; } = new();

        public IPageService Pages { get; }

        public INavigationService Navigation { get; }

        public Panel EnabledHost { get; } = new();

        public ContentControl DisabledHost { get; } = new();

        public Control? Shown => DisabledHost.Content as Control ?? EnabledHost.Children.FirstOrDefault(c => c.IsVisible);

        public Fixture()
        {
            var services = new ServiceCollection();
            services.AddSingleton(Tracker);
            services.AddSingleton(Shared);

            services.AddTransient<CachedViewModel>();
            services.AddTransient<CachedView>();
            services.AddSingleton(new PageRegistration(typeof(CachedViewModel), typeof(CachedView), PageCacheMode.Enabled));
            services.AddTransient<TransientViewModel>();
            services.AddTransient<TransientView>();
            services.AddSingleton(new PageRegistration(typeof(TransientViewModel), typeof(TransientView), PageCacheMode.Disabled));
            services.AddTransient<OtherTransientViewModel>();
            services.AddTransient<OtherTransientView>();
            services.AddSingleton(new PageRegistration(typeof(OtherTransientViewModel), typeof(OtherTransientView), PageCacheMode.Disabled));
            services.AddTransient<ThrowOnToViewModel>();
            services.AddTransient<ThrowOnToView>();
            services.AddSingleton(new PageRegistration(typeof(ThrowOnToViewModel), typeof(ThrowOnToView), PageCacheMode.Disabled));
            services.AddTransient<ThrowOnToCachedViewModel>();
            services.AddTransient<ThrowOnToCachedView>();
            services.AddSingleton(new PageRegistration(typeof(ThrowOnToCachedViewModel), typeof(ThrowOnToCachedView), PageCacheMode.Enabled));
            services.AddTransient<BrokenViewModel>();
            services.AddTransient<BrokenView>();
            services.AddSingleton(new PageRegistration(typeof(BrokenViewModel), typeof(BrokenView), PageCacheMode.Disabled));

            services.AddSingleton<IPageService, PageService>();
            services.AddSingleton<INavigationService, NavigationService>();

            Root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            Pages = Root.GetRequiredService<IPageService>();
            Navigation = Root.GetRequiredService<INavigationService>();
            Navigation.Initialize(EnabledHost, DisabledHost);
        }

        public void Dispose() => Root.Dispose();
    }

    #endregion

    [Fact]
    public void CachedPageIsCreatedOnlyOnce()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);
        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);
        f.Navigation.NavigateTo(Cached);

        Assert.Equal(1, f.Tracker.Created(nameof(CachedViewModel)));
    }

    [Fact]
    public void CachedPageReturnsTheSameInstance()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Cached);
        var first = f.Shown;
        f.Navigation.NavigateTo(Transient);
        f.Navigation.NavigateTo(Cached);

        Assert.Same(first, f.Shown);
        Assert.Same(first, f.Pages.GetPage(Cached));
    }

    [Fact]
    public void CachedPageIsNotDisposedOnSwitch()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);
        f.Navigation.NavigateTo(OtherTransient);

        Assert.Equal(0, f.Tracker.Disposed(nameof(CachedViewModel)));
    }

    [Fact]
    public void CachedPageIsDisposedWhenOwnerIsDisposed()
    {
        var f = new Fixture();
        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);

        f.Dispose();

        Assert.Equal(1, f.Tracker.Disposed(nameof(CachedViewModel)));
        Assert.Equal(1, f.Tracker.Disposed(nameof(TransientViewModel)));
    }

    [Fact]
    public void TransientPageIsRecreatedOnRevisit()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Transient);
        var first = f.Shown;
        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);

        Assert.NotSame(first, f.Shown);
        Assert.Equal(2, f.Tracker.Created(nameof(TransientViewModel)));
    }

    [Fact]
    public void TransientPageIsDisposedWhenLeft()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Transient);
        Assert.Equal(0, f.Tracker.Disposed(nameof(TransientViewModel)));

        f.Navigation.NavigateTo(Cached);

        Assert.Equal(1, f.Tracker.Disposed(nameof(TransientViewModel)));
    }

    [Fact]
    public void RepeatedSwitchingDoesNotAccumulateInstances()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Cached);

        var weak = new List<WeakReference>();
        for (var i = 0; i < 20; i++)
        {
            weak.Add(NavigateAndTrack(f, Transient));
            weak.Add(NavigateAndTrack(f, OtherTransient));
            f.Navigation.NavigateTo(Cached);
        }

        Assert.Equal(0, f.Tracker.Alive(nameof(TransientViewModel)));
        Assert.Equal(0, f.Tracker.Alive(nameof(OtherTransientViewModel)));
        Assert.Equal(1, f.Tracker.Alive(nameof(CachedViewModel)));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.All(weak, w => Assert.False(w.IsAlive, "離脱したページがGCで回収されていない(DIコンテナ等に保持されている)"));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference NavigateAndTrack(Fixture f, string key)
    {
        f.Navigation.NavigateTo(key);
        return new WeakReference(((Control)f.Shown!).DataContext);
    }

    [Fact]
    public void ReselectingTheSamePageDoesNotCreateAgain()
    {
        using var f = new Fixture();

        Assert.True(f.Navigation.NavigateTo(Transient));
        var first = f.Shown;

        Assert.False(f.Navigation.NavigateTo(Transient));

        Assert.Same(first, f.Shown);
        Assert.Equal(1, f.Tracker.Created(nameof(TransientViewModel)));
        Assert.Equal(0, f.Tracker.Disposed(nameof(TransientViewModel)));
    }

    [Fact]
    public void FailedNavigationKeepsDisplayedPageAndOwnership()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Transient);
        var shown = f.Shown;

        Assert.Throws<InvalidOperationException>(() => f.Navigation.NavigateTo(Broken));
        Assert.Throws<ArgumentException>(() => f.Navigation.NavigateTo("unknown"));

        Assert.Same(shown, f.Shown);
        Assert.Equal(0, f.Tracker.Disposed(nameof(TransientViewModel)));

        f.Navigation.NavigateTo(Cached);
        Assert.Equal(1, f.Tracker.Disposed(nameof(TransientViewModel)));
    }

    [Fact]
    public void SharedSingletonIsNotDisposedBySwitching()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Transient);
        f.Navigation.NavigateTo(OtherTransient);
        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);

        Assert.False(f.Shared.Disposed);
        Assert.Same(f.Shared, ((TrackedViewModel)((Control)f.Shown!).DataContext!).Shared);
    }

    [Fact]
    public void NavigationNotificationsFollowTheSpecification()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);
        f.Navigation.NavigateTo(Cached);

        var cachedEvents = f.Tracker.Log.Where(l => l.EndsWith(nameof(CachedViewModel))).ToList();
        Assert.Equal(
            ["ctor:" + nameof(CachedViewModel), "to:" + nameof(CachedViewModel), "from:" + nameof(CachedViewModel), "to:" + nameof(CachedViewModel)],
            cachedEvents);

        var transientEvents = f.Tracker.Log.Where(l => l.EndsWith(nameof(TransientViewModel))).ToList();
        Assert.Equal(
            ["ctor:" + nameof(TransientViewModel), "to:" + nameof(TransientViewModel), "from:" + nameof(TransientViewModel), "dispose:" + nameof(TransientViewModel)],
            transientEvents);
    }

    private static void AssertDisplayed<TViewModel>(Fixture f, Control expected)
    {
        Assert.Same(expected, f.Shown);
        Assert.IsType<TViewModel>(((Control)f.Shown!).DataContext);
    }

    [Fact]
    public void OnNavigatedToFailureRollsBackToThePreviousPage()
    {
        using var f = new Fixture();
        var notified = new List<string?>();
        f.Navigation.NavigateTo(Transient);
        var previous = (Control)f.Shown!;
        f.Navigation.Navigated += (_, key) => notified.Add(key);

        var ex = Assert.Throws<InvalidOperationException>(() => f.Navigation.NavigateTo(ThrowOnTo));

        Assert.Equal("to failed", ex.Message);
        AssertDisplayed<TransientViewModel>(f, previous);
        Assert.Equal(0, f.Tracker.Disposed(nameof(TransientViewModel)));
        Assert.Equal(1, f.Tracker.Created(nameof(ThrowOnToViewModel)));
        Assert.Equal(1, f.Tracker.Disposed(nameof(ThrowOnToViewModel)));
        Assert.Empty(notified);

        var events = f.Tracker.Log.Where(l => l.EndsWith(nameof(TransientViewModel))).ToList();
        Assert.Equal(
            ["ctor:" + nameof(TransientViewModel), "to:" + nameof(TransientViewModel), "from:" + nameof(TransientViewModel), "to:" + nameof(TransientViewModel)],
            events);

        Assert.True(f.Navigation.NavigateTo(OtherTransient));
        Assert.Equal(1, f.Tracker.Disposed(nameof(TransientViewModel)));
        Assert.Single(notified);
    }

    [Fact]
    public void OnNavigatedToFailureKeepsTheLastParameter()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Cached, "p1");

        Assert.Throws<InvalidOperationException>(() => f.Navigation.NavigateTo(ThrowOnTo, "p2"));

        Assert.False(f.Navigation.NavigateTo(Cached, "p1"));
        Assert.True(f.Navigation.NavigateTo(Cached, "p2"));
    }

    [Fact]
    public void OnNavigatedToFailureKeepsCachedOwnership()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Cached);
        var cached = (Control)f.Shown!;

        Assert.Throws<InvalidOperationException>(() => f.Navigation.NavigateTo(ThrowOnTo));
        AssertDisplayed<CachedViewModel>(f, cached);
        Assert.Equal(0, f.Tracker.Disposed(nameof(CachedViewModel)));

        f.Tracker.ThrowCachedTo = true;
        Assert.Throws<InvalidOperationException>(() => f.Navigation.NavigateTo(ThrowOnToCached));
        AssertDisplayed<CachedViewModel>(f, cached);
        Assert.Equal(0, f.Tracker.Disposed(nameof(ThrowOnToCachedViewModel)));

        f.Tracker.ThrowCachedTo = false;
        Assert.True(f.Navigation.NavigateTo(ThrowOnToCached));
        Assert.Equal(1, f.Tracker.Created(nameof(ThrowOnToCachedViewModel)));
        Assert.Equal(0, f.Tracker.Disposed(nameof(CachedViewModel)));

        f.Dispose();
        Assert.Equal(1, f.Tracker.Disposed(nameof(CachedViewModel)));
        Assert.Equal(1, f.Tracker.Disposed(nameof(ThrowOnToCachedViewModel)));
    }

    [Fact]
    public void RepeatedFailuresDoNotAccumulateInstances()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Transient);

        for (var i = 0; i < 10; i++)
        {
            Assert.Throws<InvalidOperationException>(() => f.Navigation.NavigateTo(ThrowOnTo));
            f.Navigation.NavigateTo(OtherTransient);
            f.Navigation.NavigateTo(Transient);
        }

        Assert.Equal(0, f.Tracker.Alive(nameof(ThrowOnToViewModel)));
        Assert.Equal(1, f.Tracker.Alive(nameof(TransientViewModel)));
        Assert.Equal(0, f.Tracker.Alive(nameof(OtherTransientViewModel)));
    }

    [Fact]
    public void SuccessfulNavigationFollowsTheSpecifiedOrder()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Transient);
        f.Navigation.Navigated += (_, _) => f.Tracker.Log.Add("navigated");
        f.Tracker.Log.Clear();

        f.Navigation.NavigateTo(OtherTransient);

        Assert.Equal(
            [
                "ctor:" + nameof(OtherTransientViewModel),
                "from:" + nameof(TransientViewModel),
                "to:" + nameof(OtherTransientViewModel),
                "dispose:" + nameof(TransientViewModel),
                "navigated",
            ],
            f.Tracker.Log);
    }

    #region 2リージョン構成

    [Fact]
    public void EnabledToEnabledKeepsBothPagesAndOnlyTogglesVisibility()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Cached);
        var first = f.Shown!;
        f.Navigation.NavigateTo(ThrowOnToCached);
        var second = f.Shown!;

        Assert.NotSame(first, second);
        Assert.Equal([first, second], f.EnabledHost.Children);
        Assert.False(first.IsVisible);
        Assert.True(second.IsVisible);

        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(ThrowOnToCached);

        Assert.Equal([first, second], f.EnabledHost.Children);
        Assert.Same(second, f.Shown);
        Assert.Equal(1, f.Tracker.Created(nameof(CachedViewModel)));
        Assert.Equal(1, f.Tracker.Created(nameof(ThrowOnToCachedViewModel)));
        Assert.Equal(0, f.Tracker.Disposed(nameof(CachedViewModel)));
    }

    [Fact]
    public void EnabledToDisabledAndBackHidesAndShowsWithoutDetaching()
    {
        using var f = new Fixture();

        f.Navigation.NavigateTo(Cached);
        var cached = f.Shown!;

        f.Navigation.NavigateTo(Transient);
        var transient = f.Shown!;
        Assert.Same(transient, f.DisabledHost.Content);
        Assert.Contains(cached, f.EnabledHost.Children);
        Assert.False(cached.IsVisible);

        f.Navigation.NavigateTo(Cached);
        Assert.Same(cached, f.Shown);
        Assert.Null(f.DisabledHost.Content);
        Assert.Single(f.EnabledHost.Children);
        Assert.Equal(1, f.Tracker.Disposed(nameof(TransientViewModel)));
        Assert.Equal(0, f.Tracker.Disposed(nameof(CachedViewModel)));
    }

    [Fact]
    public void DisabledToDisabledReplacesAndDisposesThePreviousPage()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Cached);
        f.Navigation.NavigateTo(Transient);

        f.Navigation.NavigateTo(OtherTransient);

        Assert.IsType<OtherTransientViewModel>(f.Shown!.DataContext);
        Assert.Equal(1, f.Tracker.Disposed(nameof(TransientViewModel)));
        Assert.Single(f.EnabledHost.Children);
    }

    [Fact]
    public void ReselectingTheSameEnabledPageDoesNothing()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Cached);
        var shown = f.Shown;
        f.Tracker.Log.Clear();

        Assert.False(f.Navigation.NavigateTo(Cached));

        Assert.Same(shown, f.Shown);
        Assert.Empty(f.Tracker.Log);
    }

    [Fact]
    public void HiddenEnabledPagesAreNotVisible()
    {
        using var f = new Fixture();
        f.Navigation.NavigateTo(Cached);
        var cached = f.Shown!;

        f.Navigation.NavigateTo(Transient);

        Assert.False(cached.IsVisible);
        Assert.False(cached.IsEffectivelyVisible);
    }

    #endregion
}
