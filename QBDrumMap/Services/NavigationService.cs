using Avalonia.Controls;
using libQBAvalonia.Attributes;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Contracts.ViewModels;

namespace QBDrumMap.Services;

public class NavigationService
    : INavigationService
{
    private readonly IPageService _pageService;
    private Panel _enabledHost;
    private ContentControl _disabledHost;

    private Control _current;
    private PageCacheMode _currentMode;
    private string _currentKey;
    private object _lastParameterUsed;

    public event EventHandler<string> Navigated;

    public NavigationService(IPageService pageService)
    {
        _pageService = pageService;
    }

    public void Initialize(Panel enabledHost, ContentControl disabledHost)
    {
        _enabledHost ??= enabledHost;
        _disabledHost ??= disabledHost;
    }

    public void UnsubscribeNavigation()
    {
        var current = _current;
        if (current != null)
        {
            if (current.DataContext is INavigationAware leaving)
            {
                leaving.OnNavigatedFrom();
            }

            Display(null, default);
            _current = null;
            _currentKey = null;
            _pageService.Release(current);
        }

        _enabledHost = null;
        _disabledHost = null;
    }

    public bool NavigateTo(string pageKey, object parameter = null)
    {
        var mode = _pageService.GetCacheMode(pageKey);

        if (_currentKey == pageKey && (parameter == null || parameter.Equals(_lastParameterUsed)))
        {
            return false;
        }

        var page = _pageService.GetPage(pageKey);
        var current = _current;
        var currentMode = _currentMode;
        var leftCurrent = false;

        try
        {
            if (current?.DataContext is INavigationAware leaving)
            {
                leaving.OnNavigatedFrom();
                leftCurrent = true;
            }

            Display(page, mode);

            if (page.DataContext is INavigationAware arriving)
            {
                arriving.OnNavigatedTo(parameter);
            }
        }
        catch (Exception ex)
        {
            var rollbackErrors = Rollback(current, currentMode, page, mode, leftCurrent);
            if (rollbackErrors.Count == 0)
            {
                throw;
            }

            var detail = $"Navigation to '{pageKey}' failed and rollback was incomplete. "
                + $"Displayed: {DescribeDisplayed()}, "
                + $"restored previous page: {(current == null ? IsEmpty() : IsDisplayed(current, currentMode))}.";
            System.Diagnostics.Trace.TraceError(detail + Environment.NewLine + ex);
            throw new AggregateException(detail, [ex, .. rollbackErrors]);
        }

        _current = page;
        _currentMode = mode;
        _currentKey = pageKey;
        _lastParameterUsed = parameter;

        try
        {
            if (current != null && !ReferenceEquals(current, page))
            {
                _pageService.Release(current);
            }
        }
        finally
        {
            Navigated?.Invoke(this, page.DataContext?.GetType().FullName);
        }

        return true;
    }

    #region Display

    private void Display(Control page, PageCacheMode mode)
    {
        if (page != null && mode == PageCacheMode.Enabled && !_enabledHost.Children.Contains(page))
        {
            page.IsVisible = false;
            _enabledHost.Children.Add(page);
        }

        foreach (var child in _enabledHost.Children)
        {
            child.IsVisible = page != null && mode == PageCacheMode.Enabled && ReferenceEquals(child, page);
        }

        var disabledContent = page != null && mode == PageCacheMode.Disabled ? page : null;
        if (!ReferenceEquals(_disabledHost.Content, disabledContent))
        {
            _disabledHost.Content = disabledContent;
        }
    }

    private bool IsDisplayed(Control page, PageCacheMode mode)
    {
        return mode == PageCacheMode.Enabled
            ? _enabledHost.Children.Contains(page) && page.IsVisible
                && _enabledHost.Children.Count(c => c.IsVisible) == 1 && _disabledHost.Content == null
            : ReferenceEquals(_disabledHost.Content, page) && !_enabledHost.Children.Any(c => c.IsVisible);
    }

    private bool IsEmpty()
    {
        return _disabledHost.Content == null && !_enabledHost.Children.Any(c => c.IsVisible);
    }

    private string DescribeDisplayed()
    {
        var shown = _disabledHost.Content as Control ?? _enabledHost.Children.FirstOrDefault(c => c.IsVisible);
        return shown?.GetType().FullName ?? "(none)";
    }

    #endregion

    private List<Exception> Rollback(Control current, PageCacheMode currentMode, Control page, PageCacheMode mode, bool leftCurrent)
    {
        var errors = new List<Exception>();

        var restored = current == null ? IsEmpty() : IsDisplayed(current, currentMode);
        if (!restored)
        {
            try
            {
                Display(current, currentMode);
                restored = current == null ? IsEmpty() : IsDisplayed(current, currentMode);
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }

        if (!ReferenceEquals(current, page) && !IsDisplayed(page, mode))
        {
            try
            {
                _pageService.Release(page);
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }

        if (restored && leftCurrent && current.DataContext is INavigationAware aware)
        {
            try
            {
                aware.OnNavigatedTo(_lastParameterUsed);
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }

        return errors;
    }
}
