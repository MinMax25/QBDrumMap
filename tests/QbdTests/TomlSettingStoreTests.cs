using libQBAvalonia.Enums;
using libQBAvalonia.Settings;
using Xunit;
using QBDrumMap.Models;

namespace UnitTest;

public class TomlSettingStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "QBSettingTests", Guid.NewGuid().ToString("N"));



    public TomlSettingStoreTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string SettingPath => Path.Combine(_directory, "Setting.toml");

    private TomlSettingStore<AppSettings> CreateStore(string? path = null)
        => new(path ?? SettingPath);

    private string[] BackupFiles() => Directory.GetFiles(_directory, "*.bak");

    [Fact]
    public void Load_FileMissing_ReturnsDefaultsWithoutError()
    {
        var result = CreateStore().Load();

        Assert.Equal(SettingLoadStatus.FileNotFound, result.Status);
        Assert.Null(result.BackupPath);
        Assert.Equal("Steel", result.Settings.ThemeColor);
        Assert.Equal(Pages.PluginPage, result.Settings.StartUpPage);
        Assert.False(File.Exists(SettingPath));
    }

    [Fact]
    public void Load_ValidFile_ReturnsItsValues()
    {
        File.WriteAllText(SettingPath, "BaseTheme = \"Light\"\nThemeColor = \"Red\"\nLanguage = \"ja-JP\"\nStartUpPage = \"Page3\"\n");

        var result = CreateStore().Load();

        Assert.Equal(SettingLoadStatus.Loaded, result.Status);
        Assert.Equal(BaseTheme.Light, result.Settings.BaseTheme);
        Assert.Equal("Red", result.Settings.ThemeColor);
        Assert.Equal("ja-JP", result.Settings.Language);
        Assert.Equal(Pages.Page3, result.Settings.StartUpPage);
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void SaveThenLoad_RestoresValues_AtAnyCallerSpecifiedPath()
    {
        foreach (var path in new[] { SettingPath, Path.Combine(_directory, "nested", "deeper", "Portable.toml") })
        {
            var store = CreateStore(path);
            store.Save(new AppSettings
            {
                BaseTheme = BaseTheme.Light,
                ThemeColor = "Green",
                Language = "ja-JP",
                StartUpPage = Pages.Page4,
            });

            Assert.True(File.Exists(path));

            var loaded = CreateStore(path).Load();
            Assert.Equal(SettingLoadStatus.Loaded, loaded.Status);
            Assert.Equal(BaseTheme.Light, loaded.Settings.BaseTheme);
            Assert.Equal("Green", loaded.Settings.ThemeColor);
            Assert.Equal("ja-JP", loaded.Settings.Language);
            Assert.Equal(Pages.Page4, loaded.Settings.StartUpPage);
        }

        Assert.Empty(Directory.GetFiles(_directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("BaseTheme = \"Purple\"")]
    [InlineData("StartUpPage = \"Page99\"")]
    [InlineData("StartUpPage = \"1\"")]
    [InlineData("StartUpPage = 1")]
    [InlineData("Language = 5")]
    public void Load_UndefinedEnumOrWrongType_IsInvalid(string line)
    {
        File.WriteAllText(SettingPath, line + "\n");

        var result = CreateStore().Load();

        Assert.Equal(SettingLoadStatus.Invalid, result.Status);
        Assert.Single(BackupFiles());
    }

}
