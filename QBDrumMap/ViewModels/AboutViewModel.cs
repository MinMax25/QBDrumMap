using System.Diagnostics;
using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.Attributes;
using libQBAvalonia.Localization;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIWindow<About>]
public partial class AboutViewModel : ViewModelBase
{
    #region Fields

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _license;

    [ObservableProperty]
    private string _applicationName;

    [ObservableProperty]
    private string _version;

    [ObservableProperty]
    private string _copyright = "Copyright (c) 2025-2026 Min Max";

    #endregion

    #region ctor

    public AboutViewModel()
    {
        ApplicationName = typeof(App).Assembly.GetName().Name;

        string fullName = typeof(App).Assembly.Location;
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(fullName);

        Title = string.Format(LocalizationManager.Instance["QBDrumMap.Resources.MenuHelpAboutCaption"] ?? "About {0}", ApplicationName);
        Version = string.Format(LocalizationManager.Instance["QBDrumMap.Resources.About_Version"] ?? "Version {0}", info.FileVersion);

        string assemblyLocation = Assembly.GetExecutingAssembly().Location;
        string directory = Path.GetDirectoryName(assemblyLocation);

        if (directory != null)
        {
            string path = Path.Combine(directory, @"Resources\license.txt");

            if (File.Exists(path))
            {
                License = File.ReadAllText(path);
            }
        }
    }

    #endregion
}
