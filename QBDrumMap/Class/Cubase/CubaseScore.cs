using System.Collections.ObjectModel;
using System.IO;
using System.Xml.Serialization;
using InstrumentName = QBDrumMap.Cubase.Score.InstrumentName;
using Instruments = QBDrumMap.Cubase.Score.Instruments;
using NoteHeadSet = QBDrumMap.Cubase.Score.NoteHeadSet;
using Technique = QBDrumMap.Cubase.Score.Technique;

namespace QBDrumMap.Class.Cubase;

public static class CubaseScore
{
    public static ObservableCollection<KeyValuePair<string, string>> InstrumentsComboSource { get; } = new()
    {
        new KeyValuePair<string, string>(string.Empty, string.Empty)
    };

    public static ObservableCollection<KeyValuePair<int, string>> NoteHeadSetComboSource { get; } = new()
    {
        new KeyValuePair<int, string>(0, string.Empty)
    };

    public static ObservableCollection<KeyValuePair<string, string>> TechniqueComboSource { get; } = new()
    {
        new KeyValuePair<string, string>(string.Empty, string.Empty)
    };

    public static void Initialize(string cubaseRootPath = "", string language = "en-US")
    {
        cubaseRootPath ??= string.Empty;
        language ??= "en-US";

        InstrumentsComboSource.Clear();
        NoteHeadSetComboSource.Clear();
        TechniqueComboSource.Clear();

        InstrumentsComboSource.Add(new KeyValuePair<string, string>(string.Empty, string.Empty));
        NoteHeadSetComboSource.Add(new KeyValuePair<int, string>(0, string.Empty));
        TechniqueComboSource.Add(new KeyValuePair<string, string>(string.Empty, string.Empty));

        if (string.IsNullOrWhiteSpace(cubaseRootPath))
        {
            return;
        }

        string instpath = Path.Combine(cubaseRootPath, @"Components\ScoringEngine\instruments.xml");
        string nhpath = Path.Combine(cubaseRootPath, @"Components\ScoringEngine\scoreLibrary.xml");
        string namepath = Path.Combine(cubaseRootPath, @"Components\ScoringEngine\l10n\instrumentnames_ja.xml");
        string teqpath = Path.Combine(cubaseRootPath, @"Components\ScoringEngine\playingTechniqueDefinitions.xml");

        if (!File.Exists(instpath) || !File.Exists(nhpath) || !File.Exists(namepath) || !File.Exists(teqpath))
        {
            return;
        }

        var libinst = Deserialize<Instruments.kScoreLibrary>(instpath);
        var libnh = Deserialize<NoteHeadSet.kScoreLibrary>(nhpath);
        var libname = Deserialize<InstrumentName.kScoreLibrary>(namepath);
        var libteq = Deserialize<Technique.kScoreLibrary>(teqpath);

        if (libinst == null || libnh == null || libname == null || libteq == null)
        {
            return;
        }

        foreach (var item in libinst.instruments.entities.InstrumentEntityDefinition)
        {
            if (string.IsNullOrWhiteSpace(item.percussionInstrumentDataID))
            {
                continue;
            }

            if (language.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            {
                var jp = libname.instrumentNames.entities.InstrumentNameEntityDefinition.FirstOrDefault(x => x.entityID == item.nameID);
                InstrumentsComboSource.Add(new KeyValuePair<string, string>(item.entityID, $"{jp?.name}"));
            }
            else
            {
                InstrumentsComboSource.Add(new KeyValuePair<string, string>(item.entityID, $"{item.name} ({item.entityID})"));
            }
        }

        int nhcount = 1;
        foreach (var item in libnh.noteheadSetDefinitions.entities.NoteheadSetDefinition)
        {
            NoteHeadSetComboSource.Add(new KeyValuePair<int, string>(nhcount, $"({nhcount}) {item.name}"));
            nhcount++;
        }

        foreach (var item in libteq.playingTechniques.entities.PlayingTechniqueDefinition)
        {
            if (item.groupType != "kTechniques")
            {
                continue;
            }

            TechniqueComboSource.Add(new KeyValuePair<string, string>(item.entityID, item.name));
        }
    }

    public static void EnsureContains(string instrumentEntityID, int noteHeadSet, string techniqueEntityID)
    {
        if (!string.IsNullOrWhiteSpace(instrumentEntityID)
            && !InstrumentsComboSource.Any(x => x.Key == instrumentEntityID))
        {
            InstrumentsComboSource.Add(new KeyValuePair<string, string>(instrumentEntityID, instrumentEntityID));
        }

        if (noteHeadSet != 0
            && !NoteHeadSetComboSource.Any(x => x.Key == noteHeadSet))
        {
            NoteHeadSetComboSource.Add(new KeyValuePair<int, string>(noteHeadSet, $"({noteHeadSet})"));
        }

        if (!string.IsNullOrWhiteSpace(techniqueEntityID)
            && !TechniqueComboSource.Any(x => x.Key == techniqueEntityID))
        {
            TechniqueComboSource.Add(new KeyValuePair<string, string>(techniqueEntityID, techniqueEntityID));
        }
    }

    private static T Deserialize<T>(string path)
    {
        if (!File.Exists(path))
        {
            return default;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
            var serializer = new XmlSerializer(typeof(T));
            return (T)serializer.Deserialize(stream);
        }
        catch
        {
            return default;
        }
    }
}
