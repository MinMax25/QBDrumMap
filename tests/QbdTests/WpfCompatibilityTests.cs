using System.Globalization;
using libQBAvalonia.Settings;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Models;
using QBDrumMap.Services;

namespace UnitTest;

// WPF版のデータを引き継いだときに欠落や意図しない変換がないことを確認する
public sealed class WpfCompatibilityTests : IDisposable
{
    // WPF版v2.1.0が書き出す形式。ExportReaperDefaultPathはまだ存在しない
    private const string WpfV210Setting = """
        BaseTheme = "Light"
        ThemeColor = "Cobalt"
        Language = "en-US"
        StartUpPage = "ExportPage"
        UseArticulationPitchName = false
        UseArticulation = false
        IsOpenTheLastFileOpened = false
        IsPartScoreViewExtended = true
        LastOpenedFilePath = "D:\\data\\My Map.qbd"
        LastImportFilePath = "D:\\data\\in.mid"
        ExportStudioOneDefaultPath = "D:\\out\\s1"
        ExportCubaseDefaultPath = "D:\\out\\cubase"
        ExportTextDefaultPath = "D:\\out\\text"
        ExportCubaseBaseOnDefaultPath = "D:\\out\\base.drm"
        ExportNoteMapperDefaultPath = "D:\\out\\mapper"
        ExportQBDrummerDefaultPath = "D:\\out\\drummer"
        ConvertMIDIFormat = "Format0"
        CubaseInstallPath = "D:\\Cubase"
        MidiInDevice = "未接続の入力機器"
        MidiInFixedPitch = 38
        [[PartNameDictionary]]
        CanonicalName = "Kick"
        Aliases = "変更した別名,BD2"

        [[PartNameDictionary]]
        CanonicalName = "利用者追加 \"引用\""
        Aliases = ""
        """;

    private readonly LocalizationScope _localization = new();

    public void Dispose()
    {
        _localization.Dispose();
    }

    [Fact]
    public async Task QbdWithAllFields_SavedByWpfV210_IsUnchangedAfterLoadAndSave()
    {
        using var dir = new TempDir();
        string source = Path.Combine(AppContext.BaseDirectory, "WpfV210AllFields.qbd");
        var map = new MapData();

        Assert.True(await map.LoadAsync(source));
        Assert.Equal("1.0.0", map.ModelVersion);
        Assert.True(await map.SaveAsync(dir.File("a.qbd")));

        Assert.Equal(File.ReadAllText(source), File.ReadAllText(dir.File("a.qbd")));
    }

    [Fact]
    public void WpfV210Setting_LoadThenSave_KeepsValuesAndDictionary()
    {
        using var dir = new TempDir();
        var path = dir.File("Setting.toml");
        File.WriteAllText(path, WpfV210Setting);
        var expected = new TomlSettingStore<AppSettings>(path).Load().Settings;
        var settings = new SettingService(new TomlSettingStore<AppSettings>(path), null!);

        var report = settings.Load();
        settings.Save();
        var actual = new TomlSettingStore<AppSettings>(path).Load().Settings;

        Assert.False(report.IsFileInvalid);
        Assert.Equal("Cobalt", actual.ThemeColor);
        Assert.Equal(Pages.ExportPage, actual.StartUpPage);
        Assert.Equal("未接続の入力機器", actual.MidiInDevice);
        Assert.Equal(string.Empty, actual.ExportReaperDefaultPath);
        Assert.Equal(2, actual.PartNameDictionary.Count);
        Assert.Equal("利用者追加 \"引用\"", actual.PartNameDictionary[1].CanonicalName);
        // 全項目を比較する
        Assert.Equal(
            System.Text.Json.JsonSerializer.Serialize(expected),
            System.Text.Json.JsonSerializer.Serialize(actual));
    }
}
