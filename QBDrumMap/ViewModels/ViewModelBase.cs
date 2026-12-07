using CommunityToolkit.Mvvm.ComponentModel;
using QBDrumMap.Contracts.ViewModels;

namespace QBDrumMap.ViewModels;

public abstract partial class ViewModelBase : ObservableObject, INavigationAware, IDisposable
{
    #region Fields

    private bool disposedValue;

    [ObservableProperty]
    private bool isCommandEnabled = true;

    [ObservableProperty]
    private bool isEditing;

    #endregion

    #region ctor

    public ViewModelBase()
    {
    }

    #endregion

    #region Methods

    #region General

    public virtual void OnNavigatedFrom()
    {
    }

    public virtual void OnNavigatedTo(object parameter)
    {
    }

    #endregion

    #region Dispose

    protected virtual void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
            }

            disposedValue = true;
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    #endregion

    #endregion
}
