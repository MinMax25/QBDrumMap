using System.Globalization;
using System.IO;
using System.Text.Json;
using libQBAvalonia.Localization;
using QBDrumMap.Class.MapModels;

namespace UnitTest;

internal static class TestSupport
{
    public static string SampleQbd => Path.Combine(AppContext.BaseDirectory, "DrumMap.qbd");

    public static async Task<MapData> LoadSampleAsync()
    {
        var map = new MapData();
        Assert.True(await map.LoadAsync(SampleQbd), "サンプルQBDの読込に失敗した");
        return map;
    }

    public static string Dump(MapData map)
    {
        return JsonSerializer.Serialize(map.Clone(), new JsonSerializerOptions { WriteIndented = true });
    }

    public static void MarkSaved(MapData map)
    {
        using var dir = new TempDir();
        Assert.True(Task.Run(() => map.SaveAsync(dir.File("baseline.qbd"))).GetAwaiter().GetResult());
    }
}

// 言語を変更するテストの後処理。カルチャは開始前の値へ戻す。
// LocalizationManager の言語と言語パックは公開APIで取得できないため、
// 「言語パックなし・開始時のUIカルチャ」の基準状態を適用する
internal sealed class LocalizationScope : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
    private readonly CultureInfo? _resourcesCulture = QBDrumMap.Resources.Culture;
    private readonly CultureInfo? _nameCulture = QBDrumMap.Name.Culture;

    public void Dispose()
    {
        // 存在しないフォルダーを指定すると組込み言語だけになる
        LocalizationManager.Instance.Initialize(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "QBNoLanguagePack_" + Guid.NewGuid().ToString("N")));
        LocalizationManager.Instance.SetCulture(_uiCulture.Name);
        QBDrumMap.Resources.Culture = _resourcesCulture;
        QBDrumMap.Name.Culture = _nameCulture;
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }
}

internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "QBDrumMapTest_" + Guid.NewGuid().ToString("N"));

    public TempDir()
    {
        Directory.CreateDirectory(Path);
    }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            foreach (var f in Directory.GetFiles(Path))
            {
                System.IO.File.SetAttributes(f, FileAttributes.Normal);
            }
            Directory.Delete(Path, true);
        }
        catch
        {
        }
    }
}
