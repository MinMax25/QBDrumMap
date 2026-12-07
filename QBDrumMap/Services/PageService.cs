using Avalonia.Controls;
using libQBAvalonia.Attributes;
using Microsoft.Extensions.DependencyInjection;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.Services;

public sealed class PageService : IPageService, IDisposable
{
    private readonly Dictionary<string, PageRegistration> _pages = [];
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly Dictionary<string, PageEntry> _cache = [];

    private readonly Dictionary<Control, IServiceScope> _transient = [];

    private readonly object _gate = new();
    private bool _disposed;

    private sealed record PageEntry(Control Page, IServiceScope Scope);

    public PageService(IServiceScopeFactory scopeFactory, IEnumerable<PageRegistration> registrations)
    {
        _scopeFactory = scopeFactory;

        foreach (var item in registrations)
        {
            _pages.Add(item.ViewModelType.FullName, item);
        }
    }

    public Type GetPageType(string key)
    {
        return GetRegistration(key).ViewType;
    }

    public PageCacheMode GetCacheMode(string key)
    {
        return GetRegistration(key).CacheMode;
    }

    public Control GetPage(string key)
    {
        var registration = GetRegistration(key);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (registration.CacheMode == PageCacheMode.Enabled)
            {
                if (_cache.TryGetValue(key, out var cached))
                {
                    return cached.Page;
                }

                var created = Create(registration);
                _cache.Add(key, created);
                return created.Page;
            }

            var entry = Create(registration);
            _transient.Add(entry.Page, entry.Scope);
            return entry.Page;
        }
    }

    public void Release(Control page)
    {
        if (page == null)
        {
            return;
        }

        IServiceScope scope;
        lock (_gate)
        {
            if (!_transient.Remove(page, out scope))
            {
                return;
            }
        }

        scope.Dispose();
    }

    public void Dispose()
    {
        List<IServiceScope> scopes;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            scopes = [.. _cache.Values.Select(e => e.Scope), .. _transient.Values];
            _cache.Clear();
            _transient.Clear();
        }

        foreach (var scope in scopes)
        {
            scope.Dispose();
        }
    }

    private PageRegistration GetRegistration(string key)
    {
        lock (_gate)
        {
            if (!_pages.TryGetValue(key, out var registration))
            {
                throw new ArgumentException($"Page not found: {key}. Did you forget to add the DIPage attribute?");
            }

            return registration;
        }
    }

    private PageEntry Create(PageRegistration registration)
    {
        var scope = _scopeFactory.CreateScope();
        try
        {
            var page = (Control)scope.ServiceProvider.GetRequiredService(registration.ViewType);
            return new PageEntry(page, scope);
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }
}
