using System.Globalization;
using System.Security.Cryptography;
using libQBAvalonia.Localization;
using Xunit;
using QBDrumMap.Models;
using QBDrumMap.Services;

namespace UnitTest;

public sealed class LanguagePackValidationTests : IDisposable
{
    private const string Group = "QBDrumMap.Resources";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "QBLanguagePackTests", Guid.NewGuid().ToString("N"));

    private readonly string _languages;

    private readonly LocalizationScope _localization = new();

    public LanguagePackValidationTests()
    {
        _languages = Path.Combine(_root, "Languages");
        Directory.CreateDirectory(_languages);
        LocalizationManager.Instance.RegisterResourceManager(Group, QBDrumMap.Resources.ResourceManager);
    }

    public void Dispose()
    {
        _localization.Dispose();

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string Resx(params (string Name, string Value)[] entries)
    {
        var body = string.Concat(entries.Select(e => $"  <data name=\"{e.Name}\" xml:space=\"preserve\">\n    <value>{e.Value}</value>\n  </data>\n"));
        return $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n{body}</root>\n";
    }

    private string WritePack(string folder, string file, string content)
    {
        var dir = Path.Combine(_languages, folder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, file);
        File.WriteAllText(path, content);
        return path;
    }

    private static LocalizationManager Initialize(string languages)
    {
        var manager = LocalizationManager.Instance;
        manager.Initialize(languages);
        return manager;
    }

    private static bool IsAvailable(LocalizationManager manager, string code) =>
        manager.AvailableLanguages.Any(l => l.Code == code);

    #region 読み込み

    [Fact]
    public void ValidPack_IsRegisteredAndNoErrorIsReported()
    {
        WritePack("fr-FR", "QBDrumMap.Resources.resx", Resx(("Setting_PageTitle", "Tableau de bord")));

        var manager = Initialize(_languages);

        Assert.True(IsAvailable(manager, "fr-FR"));
        Assert.Empty(manager.LanguagePackErrors);
    }

    #endregion

    #region パック単位の無効化

    [Fact]
    public void BadAndGoodPacks_Mixed_GoodPackIsStillUsable_AndBuiltInsAreUnaffected()
    {
        WritePack("fr-FR", "QBDrumMap.Resources.resx", "<root><data");
        WritePack("de-DE", "QBDrumMap.Resources.resx", Resx(("Setting_PageTitle", "Armaturenbrett")));

        var manager = Initialize(_languages);
        manager.SetCulture("de-DE");

        Assert.False(IsAvailable(manager, "fr-FR"));
        Assert.True(IsAvailable(manager, "de-DE"));
        Assert.True(IsAvailable(manager, "en-US"));
        Assert.True(IsAvailable(manager, "ja-JP"));
        Assert.Equal("Armaturenbrett", manager.Require<QBDrumMap.Resources>("Setting_PageTitle"));
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    #endregion

    #region 翻訳キー不足と動的切り替え

    [Fact]
    public void MissingKeysInAValidPack_FallBackToTheBuiltInResources()
    {
        WritePack("de-DE", "QBDrumMap.Resources.resx", Resx(("Setting_PageTitle", "Armaturenbrett")));
        var manager = Initialize(_languages);

        manager.SetCulture("de-DE");

        Assert.Empty(manager.LanguagePackErrors);
        Assert.True(IsAvailable(manager, "de-DE"));
        Assert.Equal("Armaturenbrett", manager.Require<QBDrumMap.Resources>("Setting_PageTitle"));
        var builtIn = QBDrumMap.Resources.ResourceManager.GetString("Setting_Language", new CultureInfo("de-DE"));
        Assert.Equal(builtIn, manager.Require<QBDrumMap.Resources>("Setting_Language"));
    }

    [Fact]
    public void BuiltInLanguages_StillWork_AndCultureSwitchingIsDynamic()
    {
        WritePack("fr-FR", "QBDrumMap.Resources.resx", "<root><data");
        var manager = Initialize(_languages);
        var raised = 0;
        manager.PropertyChanged += (_, _) => raised++;

        manager.SetCulture("ja-JP");
        var ja = manager.Require<QBDrumMap.Resources>("Setting_PageTitle");
        manager.SetCulture("en-US");
        var en = manager.Require<QBDrumMap.Resources>("Setting_PageTitle");

        Assert.NotEqual(ja, en);
        Assert.Equal(2, raised);
    }

    #endregion

    #region 内蔵言語と同じコード・空のパック

    [Theory]
    [InlineData("en-US")]
    [InlineData("ja-JP")]
    [InlineData("EN-us")]
    [InlineData("JA-jp")]
    public void PackWithABuiltInCode_IsRejected_NotDuplicated_AndDoesNotOverrideTheBuiltInTranslation(string folder)
    {
        var file = WritePack(folder, "QBDrumMap.Resources.resx", Resx(("Setting_PageTitle", "HIJACKED")));
        var before = Hash(file);
        var manager = Initialize(_languages);

        var error = Assert.Single(manager.LanguagePackErrors);
        Assert.Equal(folder, error.FolderName);
        Assert.Equal(Path.Combine(_languages, folder), error.Path);
        Assert.Contains("built in", error.Reason);

        Assert.Equal(["en-US", "ja-JP"], manager.AvailableLanguages.Select(l => l.Code).ToArray());
        Assert.All(manager.AvailableLanguages, l => Assert.True(l.IsBuiltIn));

        manager.SetCulture("en-US");
        Assert.False(manager.TryGetOverride(Group + ".Setting_PageTitle", out _));
        Assert.NotEqual("HIJACKED", manager.Require<QBDrumMap.Resources>("Setting_PageTitle"));
        manager.SetCulture("ja-JP");
        Assert.NotEqual("HIJACKED", manager.Require<QBDrumMap.Resources>("Setting_PageTitle"));

        Assert.Equal(before, Hash(file));
    }

    [Fact]
    public void BuiltInCodePack_IsAggregatedIntoTheStartupNotice_AndOtherPacksAreUnaffected()
    {
        WritePack("en-US", "QBDrumMap.Resources.resx", Resx(("A", "x")));
        WritePack("de-DE", "QBDrumMap.Resources.resx", Resx(("A", "y")));
        var manager = Initialize(_languages);

        Assert.True(IsAvailable(manager, "de-DE"));
        var message = StartupNotice.FromReport("Setting.toml", new SettingLoadReport(null, null, null, manager.LanguagePackErrors));
        Assert.Contains("en-US", message);
        Assert.Contains("built in", message);
        Assert.DoesNotContain("de-DE", message);
    }

    [Fact]
    public void ResxWithoutAnyTranslationData_DisablesThePackWithAWarning()
    {
        var file = WritePack("fr-FR", "QBDrumMap.Resources.resx", Resx());
        WritePack("fr-FR", "Other.Resources.resx", Resx());
        WritePack("de-DE", "QBDrumMap.Resources.resx", Resx(("A", "y")));
        var before = Hash(file);

        var manager = Initialize(_languages);

        var error = Assert.Single(manager.LanguagePackErrors);
        Assert.Equal("fr-FR", error.FolderName);
        Assert.Equal(Path.Combine(_languages, "fr-FR"), error.Path);
        Assert.Contains("no translation data", error.Reason);
        Assert.False(IsAvailable(manager, "fr-FR"));
        Assert.True(IsAvailable(manager, "de-DE"));
        Assert.Equal(before, Hash(file));

        var message = StartupNotice.FromReport("Setting.toml", new SettingLoadReport(null, null, null, manager.LanguagePackErrors));
        Assert.Contains("fr-FR", message);
        Assert.Contains("no translation data", message);
    }

    [Fact]
    public void SomeEmptyResx_IsStillValid_WhenAnotherResxHasTranslationData()
    {
        WritePack("fr-FR", "Empty.Resources.resx", Resx());
        WritePack("fr-FR", "QBDrumMap.Resources.resx", Resx(("Setting_PageTitle", "Tableau de bord")));

        var manager = Initialize(_languages);
        manager.SetCulture("fr-FR");

        Assert.Empty(manager.LanguagePackErrors);
        Assert.True(IsAvailable(manager, "fr-FR"));
        Assert.Equal("Tableau de bord", manager.Require<QBDrumMap.Resources>("Setting_PageTitle"));
    }

    [Fact]
    public void SavedLanguageOfAnEmptyPack_FallsBackToEnUs_WithThePackFailureExplained()
    {
        WritePack("fr-FR", "QBDrumMap.Resources.resx", Resx());
        Initialize(_languages);
        File.WriteAllText(SettingPath, "ThemeColor = \"Red\"\nLanguage = \"fr-FR\"\n");
        var service = CreateService();

        var report = service.Load();

        Assert.Equal("en-US", service.Language);
        Assert.Equal("Red", service.ThemeColor);
        var message = StartupNotice.FromReport(SettingPath, report);
        Assert.Contains("language pack that could not be loaded", message);
        Assert.Contains("no translation data", message);
    }

    #endregion

    #region 起動後の警告と設定言語との連携

    private string SettingPath => Path.Combine(_root, "Setting.toml");

    private SettingService CreateService() => new(new libQBAvalonia.Settings.TomlSettingStore<QBDrumMap.Models.AppSettings>(SettingPath), null!);

    [Fact]
    public void Notice_MultipleBadPacks_AreAggregatedIntoOneMessage()
    {
        var fr = WritePack("fr-FR", "QBDrumMap.Resources.resx", "<root><data");
        WritePack("bad_code", "QBDrumMap.Resources.resx", Resx(("A", "x")));
        var manager = Initialize(_languages);
        manager.SetCulture("en-US");

        var message = StartupNotice.FromReport("Setting.toml", new SettingLoadReport(null, null, null, manager.LanguagePackErrors));

        Assert.NotNull(message);
        Assert.Contains("fr-FR", message);
        Assert.Contains("bad_code", message);
        Assert.Contains(fr, message);
        Assert.Contains("Invalid XML", message);
        Assert.Contains("started normally", message);
        Assert.Contains("not changed", message);
    }

    [Fact]
    public void Notice_IsNull_WhenThereAreNoBadPacks()
    {
        WritePack("de-DE", "QBDrumMap.Resources.resx", Resx(("A", "x")));
        var manager = Initialize(_languages);

        Assert.Null(StartupNotice.FromReport("Setting.toml", new SettingLoadReport(null, null, null, manager.LanguagePackErrors)));
        Assert.Null(StartupNotice.FromReport("Setting.toml", new SettingLoadReport(null, null)));
    }

    [Fact]
    public void Load_SavedLanguageOfADisabledPack_FallsBackToEnUsAndKeepsOtherSettings()
    {
        WritePack("fr-FR", "QBDrumMap.Resources.resx", "<root><data");
        var manager = Initialize(_languages);
        File.WriteAllText(SettingPath, "BaseTheme = \"Light\"\nThemeColor = \"Red\"\nLanguage = \"fr-FR\"\nStartUpPage = \"Page3\"\n");
        var service = CreateService();

        var report = service.Load();

        Assert.Equal("en-US", service.Language);
        Assert.Equal(libQBAvalonia.Enums.BaseTheme.Light, service.BaseTheme);
        Assert.Equal("Red", service.ThemeColor);
        Assert.Equal(QBDrumMap.Models.Pages.ArticulationsPage, service.StartUpPage);
        Assert.Equal("fr-FR", report.UnavailableLanguage);
        Assert.False(report.IsLanguageInvalid);

        var message = StartupNotice.FromReport(SettingPath, report);
        Assert.Contains("language pack that could not be loaded", message);
        Assert.Contains("Invalid XML", message);
        Assert.DoesNotContain("is not valid", message);
        Assert.Equal(1, CountOccurrences(message, "\"fr-FR\""));
    }

    [Fact]
    public void Load_InvalidSavedCodeThatMatchesABadFolder_IsExplainedOnceAsADisabledPack()
    {
        WritePack("bad_code", "QBDrumMap.Resources.resx", Resx(("A", "x")));
        Initialize(_languages);
        File.WriteAllText(SettingPath, "Language = \"bad_code\"\n");

        var report = CreateService().Load();

        Assert.True(report.IsLanguageInvalid);
        var message = StartupNotice.FromReport(SettingPath, report);
        Assert.Contains("language pack that could not be loaded", message);
        Assert.DoesNotContain("is not valid", message);
    }

    [Fact]
    public void Load_SavedLanguageWithoutAnyPack_FallsBackToEnUs_WithAnAccurateReason()
    {
        Initialize(_languages);
        File.WriteAllText(SettingPath, "Language = \"fr-FR\"\n");
        var service = CreateService();

        var report = service.Load();

        Assert.Equal("en-US", service.Language);
        var message = StartupNotice.FromReport(SettingPath, report);
        Assert.Contains("is not available", message);
        Assert.DoesNotContain("language pack that could not be loaded", message);
    }

    [Fact]
    public void Load_SavedLanguageOfAValidExternalPack_IsApplied()
    {
        WritePack("de-DE", "QBDrumMap.Resources.resx", Resx(("Setting_PageTitle", "Armaturenbrett")));
        Initialize(_languages);
        File.WriteAllText(SettingPath, "Language = \"de-DE\"\n");
        var service = CreateService();

        var report = service.Load();

        Assert.Equal("de-DE", service.Language);
        Assert.Null(StartupNotice.FromReport(SettingPath, report));
        Assert.Equal("Armaturenbrett", LocalizationManager.Instance.Require<QBDrumMap.Resources>("Setting_PageTitle"));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("ja-JP")]
    public void Load_SavedBuiltInLanguage_IsAppliedAsBefore(string code)
    {
        Initialize(_languages);
        File.WriteAllText(SettingPath, $"Language = \"{code}\"\n");
        var service = CreateService();

        var report = service.Load();

        Assert.Equal(code, service.Language);
        Assert.False(report.IsLanguageUnavailable);
        Assert.False(report.IsLanguageInvalid);
    }

    [Fact]
    public void IsAvailableLanguage_DistinguishesAValidCodeFromAnAvailableLanguage()
    {
        Initialize(_languages);

        Assert.True(SettingService.IsValidLanguageCode("fr-FR"));
        Assert.False(SettingService.IsAvailableLanguage("fr-FR"));
        Assert.True(SettingService.IsAvailableLanguage("ja-JP"));
        Assert.True(SettingService.IsAvailableLanguage("EN-us"));
    }

    private static int CountOccurrences(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    #endregion
}
