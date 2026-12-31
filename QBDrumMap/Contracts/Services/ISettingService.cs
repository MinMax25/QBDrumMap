using System.Collections.ObjectModel;
using System.ComponentModel;
using libQBAvalonia.Enums;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Models;

namespace QBDrumMap.Contracts.Services;

public interface ISettingService : INotifyPropertyChanged, IDisposable
{
    #region Properties

    BaseTheme BaseTheme { get; set; }

    string ThemeColor { get; set; }

    string Language { get; set; }

    Pages StartUpPage { get; set; }

    bool UseArticulationPitchName { get; set; }

    bool UseArticulation { get; set; }

    bool IsOpenTheLastFileOpened { get; set; }

    bool IsPartScoreViewExtended { get; set; }

    bool IsPartComparisonPaneOpen { get; set; }

    double PartComparisonPaneWidth { get; set; }

    string LastOpenedFilePath { get; set; }

    string LastImportFilePath { get; set; }

    string LastConvertMidiFilePath { get; set; }

    string ExportStudioOneDefaultPath { get; set; }

    string ExportCubaseDefaultPath { get; set; }

    string ExportReaperDefaultPath { get; set; }

    string ExportTextDefaultPath { get; set; }

    string ExportCubaseBaseOnDefaultPath { get; set; }

    string ExportNoteMapperDefaultPath { get; set; }

    string ExportQBDrummerDefaultPath { get; set; }

    MIDIFormat ConvertMIDIFormat { get; set; }

    string CubaseInstallPath { get; set; }

    string MidiInDevice { get; set; }

    int MidiInFixedPitch { get; set; }

    string SearchArticulationFilter { get; set; }

    bool IsExtendedProgramChange { get; set; }

    ObservableCollection<PartNameAlias> PartNameDictionary { get; set; }

    #endregion

    #region Methods

    void ResetPartNameDictionary();

    SettingLoadReport Load();

    void Save();

    #endregion
}
