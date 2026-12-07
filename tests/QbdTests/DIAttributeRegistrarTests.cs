using Avalonia.Controls;
using libQBAvalonia.Attributes;
using Microsoft.Extensions.DependencyInjection;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Services;
using Xunit;

namespace UnitTest;

public class DIAttributeRegistrarTests
{
    #region Test Doubles

    public interface IContract;

    public interface IOther;

    public class ViewA : UserControl;

    public class ViewB : UserControl;

    public class WinA : Window, IContract;

    public class WinB : Window;

    public abstract class AbstractView : UserControl;

    public class UnknownAttribute : DIAttribute;

    // DIPageAttribute<T> 以外のDIPageAttribute派生は未対応として扱う
    public class DerivedPageAttribute : DIPageAttribute
    {
        public DerivedPageAttribute() : base(typeof(ViewA))
        {
        }
    }

    [DIPage<ViewA>(CacheMode = PageCacheMode.Enabled)]
    public class PageVmCached;

    [DIPage<ViewB>]
    public class PageVmPlain;

    [DIPage<ViewA>]
    public class PageVmSharedView;

    [DIPage<AbstractView>]
    public class PageVmAbstractView;

    [DIUserControl<ViewA>]
    public class UserControlVm;

    [DIWindow<WinB>]
    public class WindowVm;

    [DIWindow<IContract, WinA>]
    public class WindowIfVm;

    [DIWindow<IOther, WinA>]
    public class WindowBadContractVm;

    [DISingleton]
    public class PlainSingleton;

    [DISingleton<IContract>]
    public class SingletonImpl : IContract;

    [DISingleton<IContract>]
    public class SingletonImpl2 : IContract;

    [DISingleton<IOther>]
    public class SingletonNotImpl;

    [DISingleton<IContract>]
    public abstract class AbstractSingleton : IContract;

    [Unknown]
    public class UnknownAttrTarget;

    [DerivedPage]
    public class DerivedPageTarget;

    #endregion

    private static ServiceCollection Register(params Type[] targets)
    {
        var services = new ServiceCollection();
        DIAttributeRegistrar.Register(services, targets);
        return services;
    }

    private static ServiceDescriptor Single(ServiceCollection services, Type service)
    {
        return Assert.Single(services, d => d.ServiceType == service);
    }

    #region 正常系

    [Fact]
    public void WindowWithInterface_RegistersViewModelAndWindowAsTransient()
    {
        var services = Register(typeof(WindowIfVm));

        var vm = Single(services, typeof(WindowIfVm));
        Assert.Equal(typeof(WindowIfVm), vm.ImplementationType);
        Assert.Equal(ServiceLifetime.Transient, vm.Lifetime);

        var window = Single(services, typeof(IContract));
        Assert.Equal(typeof(WinA), window.ImplementationType);
        Assert.Equal(ServiceLifetime.Transient, window.Lifetime);
    }

    [Fact]
    public void Window_RegistersViewModelAndWindowAsTransient()
    {
        var services = Register(typeof(WindowVm));

        Assert.Equal(ServiceLifetime.Transient, Single(services, typeof(WindowVm)).Lifetime);
        var window = Single(services, typeof(WinB));
        Assert.Equal(typeof(WinB), window.ImplementationType);
        Assert.Equal(ServiceLifetime.Transient, window.Lifetime);
    }

    [Fact]
    public void Page_RegistersTransientsAndPageRegistration()
    {
        var services = Register(typeof(PageVmCached), typeof(PageVmPlain));

        Assert.Equal(ServiceLifetime.Transient, Single(services, typeof(PageVmCached)).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, Single(services, typeof(ViewB)).Lifetime);

        var descriptors = services.Where(d => d.ServiceType == typeof(PageRegistration)).ToList();
        Assert.All(descriptors, d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));
        var registrations = descriptors.Select(d => Assert.IsType<PageRegistration>(d.ImplementationInstance)).ToList();

        var cached = Assert.Single(registrations, r => r.ViewModelType == typeof(PageVmCached));
        Assert.Equal(typeof(ViewA), cached.ViewType);
        Assert.Equal(PageCacheMode.Enabled, cached.CacheMode);

        var plain = Assert.Single(registrations, r => r.ViewModelType == typeof(PageVmPlain));
        Assert.Equal(typeof(ViewB), plain.ViewType);
        Assert.Equal(PageCacheMode.Disabled, plain.CacheMode);
    }

    [Fact]
    public void UserControl_RegistersViewModelAndViewAsTransient()
    {
        var services = Register(typeof(UserControlVm));

        Assert.Equal(ServiceLifetime.Transient, Single(services, typeof(UserControlVm)).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, Single(services, typeof(ViewA)).Lifetime);
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(PageRegistration));
    }

    [Fact]
    public void Singletons_RegisterWithExpectedServiceAndImplementation()
    {
        var services = Register(typeof(PlainSingleton), typeof(SingletonImpl));

        var plain = Single(services, typeof(PlainSingleton));
        Assert.Equal(typeof(PlainSingleton), plain.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, plain.Lifetime);

        var generic = Single(services, typeof(IContract));
        Assert.Equal(typeof(SingletonImpl), generic.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, generic.Lifetime);
    }

    [Fact]
    public void PagesSharingSameView_AreAllowed()
    {
        var services = Register(typeof(PageVmCached), typeof(PageVmSharedView));

        Assert.Single(services, d => d.ServiceType == typeof(ViewA));
        Assert.Equal(2, services.Count(d => d.ServiceType == typeof(PageRegistration)));
    }

    [Fact]
    public void ManualAndEnumerableRegistrations_AreNotRejected()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IContract, SingletonImpl>();
        services.AddSingleton<IContract, SingletonImpl2>();

        DIAttributeRegistrar.Register(services, [typeof(PlainSingleton)]);

        Assert.Equal(2, services.Count(d => d.ServiceType == typeof(IContract)));
    }

    [Fact]
    public void AppAssembly_RegistersWithoutError()
    {
        var services = new ServiceCollection();

        DIAttributeRegistrar.Register(services, typeof(DIAttributeRegistrar).Assembly);

        Assert.Equal(6, services.Count(d => d.ServiceType == typeof(PageRegistration)));
        Assert.Equal(typeof(SettingService), Single(services, typeof(ISettingService)).ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, Single(services, typeof(IThemeSelectorService)).Lifetime);
    }

    #endregion

    #region 異常系

    [Fact]
    public void UnknownAttribute_ThrowsWithTargetAndAttributeNames()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Register(typeof(UnknownAttrTarget)));

        Assert.Contains(nameof(UnknownAttrTarget), ex.Message);
        Assert.Contains(nameof(UnknownAttribute), ex.Message);
    }

    [Fact]
    public void DerivedPageAttribute_IsNotSupported()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Register(typeof(DerivedPageTarget)));

        Assert.Contains(nameof(DerivedPageTarget), ex.Message);
        Assert.Contains(nameof(DerivedPageAttribute), ex.Message);
    }

    [Fact]
    public void AbstractView_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Register(typeof(PageVmAbstractView)));

        Assert.Contains(nameof(AbstractView), ex.Message);
    }

    [Fact]
    public void AbstractTarget_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Register(typeof(AbstractSingleton)));
    }

    [Fact]
    public void SingletonNotAssignable_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Register(typeof(SingletonNotImpl)));

        Assert.Contains(nameof(IOther), ex.Message);
    }

    [Fact]
    public void WindowNotAssignableToInterface_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Register(typeof(WindowBadContractVm)));

        Assert.Contains(nameof(IOther), ex.Message);
    }

    #endregion

    #region 重複

    [Fact]
    public void SameServiceWithDifferentImplementations_ThrowsWithBothTypes()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Register(typeof(SingletonImpl), typeof(SingletonImpl2)));

        Assert.Contains(nameof(IContract), ex.Message);
        Assert.Contains(nameof(SingletonImpl), ex.Message);
        Assert.Contains(nameof(SingletonImpl2), ex.Message);
    }

    [Fact]
    public void WindowInterfaceConflictingWithSingleton_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Register(typeof(WindowIfVm), typeof(SingletonImpl)));
    }

    #endregion
}
