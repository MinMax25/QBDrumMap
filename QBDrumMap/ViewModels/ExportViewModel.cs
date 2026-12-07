using System.Diagnostics;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Extensions;
using QBDrumMap.Utilities;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIPage<ExportPage>(CacheMode = PageCacheMode.Enabled)]
public partial class ExportViewModel : KitListViewModelBase
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly ISettingService _settingService;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportStudioOneCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCubaseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportReaperCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCubaseBaseOnCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportNoteMapperCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportTextCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportQBDrummerCommand))]
    private Kit _baseOn;

    public ISettingService Setting => _settingService;

    public IEnumerable<Kit> BaseOnComboSource =>
        _mapData.Plugins
            .OrderBy(x => x.DisplayOrder)
            .SelectMany(x => x.Kits.OrderBy(k => k.DisplayOrder))
            .ToArray();

    public bool CanExport => CheckedKitsCount > 0;

    private bool CanExportBaseOn => BaseOn != null && CanExport;

    public ExportViewModel(
        MapData mapData,
        IDialogService dialog,
        ISettingService settingService)
    {
        _mapData = mapData;
        _dialog = dialog;
        _settingService = settingService;

        InitializeData();

        _mapData.Loaded += OnMapDataLoaded;
        _mapData.Saved += OnMapDataSaved;
    }

    protected override void OnCheckedKitsChanged()
    {
        OnPropertyChanged(nameof(CanExport));
        ExportStudioOneCommand.NotifyCanExecuteChanged();
        ExportCubaseCommand.NotifyCanExecuteChanged();
        ExportReaperCommand.NotifyCanExecuteChanged();
        ExportCubaseBaseOnCommand.NotifyCanExecuteChanged();
        ExportNoteMapperCommand.NotifyCanExecuteChanged();
        ExportTextCommand.NotifyCanExecuteChanged();
        ExportQBDrummerCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportStudioOneAsync()
    {
        string title = "Studio One .Pitchlist";

        var path = await SelectFolderAsync(
            title,
            () => Setting.ExportStudioOneDefaultPath,
            p => Setting.ExportStudioOneDefaultPath = p);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await TryIOFunctionAsync(title, () =>
        {
            ExportCheckedKits(path, ".pitchlist", (kit, batch, outDir) =>
            {
                var pitchList = _mapData.GetStudioOnePitchList(kit.KitName, Setting.UseArticulationPitchName, Setting.UseArticulation);
                string filePath = batch.ResolveFile(outDir, pitchList.Title, ".pitchlist");
                pitchList.Save(filePath);
            });
        });
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportCubaseAsync()
    {
        string title = "Cubase .drm";

        var path = await SelectFolderAsync(
            title,
            () => Setting.ExportCubaseDefaultPath,
            p => Setting.ExportCubaseDefaultPath = p);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await TryIOFunctionAsync(title, () =>
        {
            ExportCheckedKits(path, ".drm", (kit, batch, outDir) =>
            {
                var cubase = _mapData.GetCubaseDrumMap(kit.KitName, null, Setting.UseArticulationPitchName, Setting.UseArticulation);
                string filePath = batch.ResolveFile(outDir, kit.KitName, ".drm");
                cubase.Save(filePath);
            });
        });
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportReaperAsync()
    {
        string title = "REAPER .lua";

        var path = await SelectFolderAsync(
            title,
            GetReaperDefaultPath,
            p => Setting.ExportReaperDefaultPath = p);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await TryIOFunctionAsync(title, () =>
        {
            ExportCheckedKits(path, ".lua", (kit, batch, outDir) =>
            {
                var script = _mapData.GetReaperLuaScript(kit.KitName, Setting.UseArticulationPitchName, Setting.UseArticulation);
                string filePath = batch.ResolveFile(outDir, kit.KitName, ".lua");
                File.WriteAllText(filePath, script, Encoding.UTF8);
            });
        });
    }

    private string GetReaperDefaultPath()
    {
        if (!string.IsNullOrWhiteSpace(Setting.ExportReaperDefaultPath))
        {
            return Setting.ExportReaperDefaultPath;
        }

        var reaperScriptsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "REAPER", "Scripts");
        if (Directory.Exists(reaperScriptsPath))
        {
            return reaperScriptsPath;
        }

        var reaperNotesPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "REAPER", "MIDINoteNames");
        if (Directory.Exists(reaperNotesPath))
        {
            return reaperNotesPath;
        }

        return string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportTextAsync()
    {
        string title = Text("Title_ExportText", "Text .tsv");

        var path = await SelectFolderAsync(
            title,
            () => Setting.ExportTextDefaultPath,
            p => Setting.ExportTextDefaultPath = p);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await TryIOFunctionAsync(title, () =>
        {
            ExportCheckedKits(path, ".tsv", (kit, batch, outDir) =>
            {
                var sb = _mapData.GetText(kit.KitName);
                string filePath = batch.ResolveFile(outDir, kit.KitName, ".tsv");
                File.WriteAllText(filePath, sb.ToString());
            });
        });
    }

    [RelayCommand(CanExecute = nameof(CanExportBaseOn))]
    private async Task ExportCubaseBaseOnAsync()
    {
        string title = string.Format(Text("Title_ExportCubaseBaseOn", "Cubase .drm Base On '{0}'"), BaseOn?.Name);

        var path = await SelectFolderAsync(
            title,
            () => Setting.ExportCubaseBaseOnDefaultPath,
            p => Setting.ExportCubaseBaseOnDefaultPath = p);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await TryIOFunctionAsync(title, () =>
        {
            ExportCheckedKits(path, ".drm", (kit, batch, outDir) =>
            {
                var cubase = _mapData.GetCubaseDrumMap(kit.KitName, BaseOn.Name, Setting.UseArticulationPitchName, Setting.UseArticulation);
                string filePath = batch.ResolveFile(outDir, kit.KitName, ".drm");
                cubase.Save(filePath);
            });
        });
    }

    [RelayCommand(CanExecute = nameof(CanExportBaseOn))]
    private async Task ExportNoteMapperAsync()
    {
        string title = string.Format(Text("Title_ExportNoteMapperBaseOn", "NoteMapper Template Base On '{0}'"), BaseOn?.Name);

        var path = await SelectFolderAsync(
            title,
            () => Setting.ExportNoteMapperDefaultPath,
            p => Setting.ExportNoteMapperDefaultPath = p);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await TryIOFunctionAsync(title, () =>
        {
            var sb = new StringBuilder();
            sb.AppendLine(">Forward Conversion");

            foreach (var kit in GetCheckedKits())
            {
                var articMap = ArticulationMap.GetArticulationMap(_mapData, kit.KitName);
                if (articMap == null)
                {
                    throw new InvalidOperationException("Articulation map not found.");
                }

                sb.Append($"{BaseOn.Name} To {kit.KitName};0,127;");

                var pairs = BaseOn.Pitches
                    .Where(x => x.ArticulationID > 0)
                    .OrderBy(x => x.Pitch)
                    .Select(a =>
                    {
                        var target = articMap.Items.FirstOrDefault(x => x.ID == a.ArticulationID);
                        return new
                        {
                            From = a.Pitch,
                            To = target?.Pitches.FirstOrDefault()
                        };
                    })
                    .Where(x => x.To.HasValue)
                    .Select(x => $"{x.From}>{x.To.Value}");

                sb.AppendLine(string.Join(",", pairs));
            }

            sb.AppendLine(">Reverse Conversion");

            var baseOnMap = ArticulationMap.GetArticulationMap(_mapData, BaseOn.Name);
            if (baseOnMap == null)
            {
                throw new InvalidOperationException("Base articulation map not found.");
            }

            foreach (var kit in GetCheckedKits())
            {
                sb.Append($"{kit.KitName} To {BaseOn.Name};0,127;");

                var targetKit = _mapData.Plugins
                    .SelectMany(x => x.Kits)
                    .FirstOrDefault(x => x.ID == kit.KitID);

                if (targetKit == null)
                {
                    throw new InvalidOperationException("Kit not found.");
                }

                var pairs = targetKit.Pitches
                    .Where(x => x.ArticulationID > 0)
                    .OrderBy(x => x.Pitch)
                    .Select(a =>
                    {
                        var target = baseOnMap.Items.FirstOrDefault(x => x.ID == a.ArticulationID);
                        return new
                        {
                            From = a.Pitch,
                            To = target?.Pitches.FirstOrDefault()
                        };
                    })
                    .Where(x => x.To.HasValue)
                    .Select(x => $"{x.From}>{x.To.Value}");

                sb.AppendLine(string.Join(",", pairs));
            }

            string outFile = SafeOutputPath.ResolveFile(path, "Templates", ".txt");
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
        });
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportQBDrummerAsync()
    {
        string title = Text("Title_ExportQBDrummer", "QB Drummer Preset .csv");

        var path = await SelectFolderAsync(
            title,
            () => Setting.ExportQBDrummerDefaultPath,
            p => Setting.ExportQBDrummerDefaultPath = p);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await TryIOFunctionAsync(title, () =>
        {
            ExportCheckedKits(path, ".csv", (kit, batch, outDir) =>
            {
                var csv = ArticulationMap.ToQBDrummerCsv(_mapData, kit.KitName);
                string filePath = batch.ResolveFile(outDir, kit.KitName, ".csv");
                File.WriteAllText(filePath, csv);
            });
        });
    }

    private void ExportCheckedKits(string baseDir, string extension, Action<KitListItem, SafeOutputBatch, string> exportAction)
    {
        var kits = GetCheckedKits().ToArray();
        var batch = new SafeOutputBatch(baseDir);

        // Pre-register all plugins and kits in MapData in stable order so separate partial export batches
        // deterministically resolve colliding sanitized names without overwriting each other.
        var orderedPlugins = _mapData.Plugins
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.ID)
            .ToArray();

        batch.ReserveExactPluginNames(orderedPlugins.Select(p => p.Name).Concat(kits.Select(k => k.PluginName)));
        foreach (var plugin in orderedPlugins)
        {
            string pluginDir = batch.ResolvePluginDirectory(plugin.Name, checkFileSystem: false);
            var orderedKits = plugin.Kits
                .OrderBy(k => k.DisplayOrder)
                .ThenBy(k => k.ID)
                .ToArray();
            batch.ReserveExactFileNames(pluginDir, orderedKits.Select(k => k.Name), extension);
            foreach (var modelKit in orderedKits)
            {
                batch.ResolveFile(pluginDir, modelKit.Name, extension, checkFileSystem: false);
            }
        }

        foreach (var kit in kits)
        {
            string outDir = batch.ResolvePluginDirectory(kit.PluginName, checkFileSystem: true);
            SafeOutputPath.EnsureDirectoryCreated(baseDir, outDir);
            exportAction(kit, batch, outDir);
        }
    }

    private void OnMapDataLoaded(object sender, DrumMapIOEventArgs e)
    {
        InitializeData();
    }

    private void OnMapDataSaved(object sender, DrumMapIOEventArgs e)
    {
        InitializeData();
    }

    public void InitializeData()
    {
        RebuildKits(_mapData);
        OnPropertyChanged(nameof(BaseOnComboSource));
    }

    private async Task<string> SelectFolderAsync(string title, Func<string> getDefaultPath, Action<string> setDefaultPath)
    {
        var path = await _dialog.ShowSelectFolderDialog(title, getDefaultPath());
        if (!string.IsNullOrWhiteSpace(path))
        {
            setDefaultPath(path);
        }
        return path;
    }

    protected async Task TryIOFunctionAsync(string title, Action action, string successMessage = null)
    {
        try
        {
            action.Invoke();
            await _dialog.ShowInformationAsync(successMessage ?? Text("Message_ProcessComplete", "Process completed."), title);
        }
        catch (Exception ex)
        {
            Trace.TraceError($"[ExportViewModel] {title}: {ex}");
            Debug.WriteLine($"[ExportViewModel] {title}: {ex}");
            string userMessage = ex is SafeOutputPathException
                ? Text("Error_InvalidOutputPath", "The output path is invalid or cannot be accessed safely.")
                : Text("Error_ExportFailed", "Export failed.");
            await _dialog.ShowErrorAsync(userMessage, title);
        }
    }

    private static string Text(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _mapData.Loaded -= OnMapDataLoaded;
            _mapData.Saved -= OnMapDataSaved;
        }

        base.Dispose(disposing);
    }
}
