using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.Media;
using Avalonia.VisualTree;
using libQBAvalonia.Localization;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.Views;
using Xunit;

namespace UnitTest;

public class LocalizationKeyTests
{
    private static readonly Regex LocUsage = new(@"\{loc:Loc\b", RegexOptions.Compiled);

    private static readonly Regex DirectKey = new(@"\{loc:Loc\s+(?:Key\s*=\s*)?([^{},]+?)\s*\}", RegexOptions.Compiled);

    private const string ResourceGroup = "QBDrumMap.Resources";

    private static string FindProjectDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "QBDrumMap", "QBDrumMap.csproj");
            if (File.Exists(candidate))
            {
                return Path.Combine(dir.FullName, "QBDrumMap");
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("QBDrumMapプロジェクトのフォルダが見つかりません。");
    }

    private static IEnumerable<string> EnumerateAxamlFiles()
    {
        var root = FindProjectDirectory();
        var separator = Path.DirectorySeparatorChar;

        return Directory.EnumerateFiles(root, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}") && !f.Contains($"{separator}bin{separator}"));
    }

    [Fact]
    public void Axaml_LocKeys_AreFullyQualifiedStringsAndExistInResources()
    {
        var checkedCount = 0;
        var problems = new List<string>();

        foreach (var file in EnumerateAxamlFiles())
        {
            var text = File.ReadAllText(file);
            var usageCount = LocUsage.Matches(text).Count;
            var direct = DirectKey.Matches(text);

            if (usageCount != direct.Count)
            {
                problems.Add($"{Path.GetFileName(file)}: キー文字列を直接指定していない記述がある ({usageCount - direct.Count}件)");
            }

            foreach (Match match in direct)
            {
                var key = match.Groups[1].Value;
                checkedCount++;

                if (!key.StartsWith(ResourceGroup + ".", StringComparison.Ordinal))
                {
                    problems.Add($"{Path.GetFileName(file)}: 完全修飾キーではない '{key}'");
                    continue;
                }

                var name = key[(ResourceGroup.Length + 1)..];

                foreach (var culture in new[] { CultureInfo.InvariantCulture, new CultureInfo("ja-JP") })
                {
                    if (QBDrumMap.Resources.ResourceManager.GetString(name, culture) == null)
                    {
                        problems.Add($"{Path.GetFileName(file)}: リソースに存在しないキー '{key}' ({(culture.Name == "" ? "Invariant" : culture.Name)})");
                    }
                }
            }
        }

        Assert.True(checkedCount > 0, "AXAMLからローカライズキーを1件も検出できませんでした。");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Require_StillResolvesAndThrowsForUnknownKey()
    {
        using var localization = new LocalizationScope();
        var manager = LocalizationManager.Instance;
        manager.RegisterResourceManager(ResourceGroup, QBDrumMap.Resources.ResourceManager);
        manager.SetCulture("en-US");

        Assert.False(string.IsNullOrEmpty(manager.Require(() => QBDrumMap.Resources.Setting_PageTitle)));
        Assert.Throws<KeyNotFoundException>(() => manager.Require<QBDrumMap.Resources>("NoSuchKey_ForTest"));
    }

    // 翻訳せず固定表記とする文言（製品名・MIDI用語・DAWのスコア設定名）
    private static readonly HashSet<string> FixedLiterals = new(StringComparer.Ordinal)
    {
        "Github", "YouTube", "Studio One", "Cubase", "REAPER", "Note Mapper", "QB Drummer",
        "Program Change", "MSB", "LSB", "PG",
        "Score Pitch", "Note Head", "Technique", "Voice", "Note Head Set", "Instrument Entity ID", "Technique Entity ID",
    };

    private static readonly Regex LiteralText = new(
        @"\b(?:Text|Content|Header|Title|PlaceholderText|ToolTip\.Tip)=""([^""{]*[A-Za-z][^""{]*)""", RegexOptions.Compiled);

    private static readonly Regex CodeKey = new(@"(?<![\w.])Text\(""(\w+)""", RegexOptions.Compiled);

    [Fact]
    public void Axaml_VisibleTexts_AreLocalizedExceptFixedNames()
    {
        var problems = EnumerateAxamlFiles()
            .SelectMany(file => LiteralText.Matches(File.ReadAllText(file))
                .Select(match => match.Groups[1].Value)
                .Where(text => !FixedLiterals.Contains(text))
                .Select(text => $"{Path.GetFileName(file)}: '{text}'"))
            .ToList();

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Resources_EnglishAndJapaneseHaveSameKeysIncludingCodeReferences()
    {
        static HashSet<string> Keys(CultureInfo culture)
            => QBDrumMap.Resources.ResourceManager.GetResourceSet(culture, true, false)!
                .Cast<System.Collections.DictionaryEntry>()
                .Select(entry => (string)entry.Key)
                .ToHashSet(StringComparer.Ordinal);

        var english = Keys(CultureInfo.InvariantCulture);

        Assert.Empty(english.Except(Keys(new CultureInfo("ja"))));
        Assert.Empty(Keys(new CultureInfo("ja")).Except(english));

        var referenced = Directory.EnumerateFiles(Path.Combine(FindProjectDirectory(), "ViewModels"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => CodeKey.Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value));

        Assert.All(referenced, key => Assert.Contains(key, english));
    }

    [Theory]
    [InlineData("en-US", "ContextKitPitchesResetOrdeByPitch", "Reset Order By Pitch")]
    [InlineData("en-US", "ResetOrderByPitch", "Reset Order By Pitch")]
    [InlineData("ja-JP", "Button_Cancel", "キャンセル")]
    [InlineData("ja-JP", "Button_Yes", "はい")]
    [InlineData("ja-JP", "Button_No", "いいえ")]
    public void Resources_CorrectedTexts(string culture, string key, string expected)
        => Assert.Equal(expected, QBDrumMap.Resources.ResourceManager.GetString(key, new CultureInfo(culture)));

    private static readonly Regex FormatSpecifier = new(@"\{[0-9]+(?::[^}]+)?\}", RegexOptions.Compiled);

    private static Dictionary<string, string> ReadResx(string path)
        => XDocument.Load(path)
            .Root!
            .Elements("data")
            .ToDictionary(
                e => e.Attribute("name")!.Value,
                e => e.Element("value")?.Value ?? string.Empty,
                StringComparer.Ordinal);

    // 比較ペインの文言は各言語へ翻訳し、操作ガイドにも節と目次を持たせる
    [Theory]
    [InlineData("ja", "Properties/Resources.ja.resx", "Resources/Document/Manual/ja")]
    [InlineData("de-DE", "LanguagePacks/de-DE/QBDrumMap.Resources.resx", "LanguagePacks/de-DE/Manual")]
    [InlineData("es-ES", "LanguagePacks/es-ES/QBDrumMap.Resources.resx", "LanguagePacks/es-ES/Manual")]
    [InlineData("fr-FR", "LanguagePacks/fr-FR/QBDrumMap.Resources.resx", "LanguagePacks/fr-FR/Manual")]
    [InlineData("ko-KR", "LanguagePacks/ko-KR/QBDrumMap.Resources.resx", "LanguagePacks/ko-KR/Manual")]
    [InlineData("pt-BR", "LanguagePacks/pt-BR/QBDrumMap.Resources.resx", "LanguagePacks/pt-BR/Manual")]
    [InlineData("zh-CN", "LanguagePacks/zh-CN/QBDrumMap.Resources.resx", "LanguagePacks/zh-CN/Manual")]
    [InlineData("zh-TW", "LanguagePacks/zh-TW/QBDrumMap.Resources.resx", "LanguagePacks/zh-TW/Manual")]
    public void ComparisonPane_IsTranslatedAndDocumented(string culture, string resx, string manual)
    {
        var projectDir = FindProjectDirectory();
        var english = ReadResx(Path.Combine(projectDir, "Properties", "Resources.resx"));
        var translated = ReadResx(Path.Combine(projectDir, resx));

        var untranslated = english.Keys
            .Where(key => key.StartsWith("Comparison_", StringComparison.Ordinal) && translated[key] == english[key])
            .ToArray();
        Assert.True(untranslated.Length == 0, $"{culture}: {string.Join(", ", untranslated)}");

        var page = File.ReadAllText(Path.Combine(projectDir, manual, "page-parts.html"));
        Assert.Contains("<h2 id=\"comparison\">", page);
        Assert.Contains("href=\"page-parts.html#comparison\"", File.ReadAllText(Path.Combine(projectDir, manual, "index.html")));

        // 比較ペインの画像を載せ、参照先が存在する(言語パックは配置先が異なるため組み込みの画像名で確認する)
        var image = Regex.Match(page, "src=\"[^\"]*?((?:en|ja)/)?image/comparison-pane\\.png\"");
        Assert.True(image.Success, $"{culture}: comparison-pane.png");
        var imageFolder = culture == "ja" ? "ja" : "en";
        Assert.True(File.Exists(Path.Combine(projectDir, "Resources", "Document", "Manual", imageFolder, "image", "comparison-pane.png")));

        // ガイドは画面の項目名と同じ文言を使う
        foreach (var key in new[] { "Comparison_Reference", "Comparison_Target", "Comparison_Filter", "Comparison_SourceNone" })
        {
            Assert.Contains(translated[key], page);
        }
    }

    [Fact]
    public void ComparisonPane_EnglishGuideExists()
    {
        var manual = Path.Combine(FindProjectDirectory(), "Resources", "Document", "Manual", "en");
        Assert.Contains("<h2 id=\"comparison\">", File.ReadAllText(Path.Combine(manual, "page-parts.html")));
        Assert.Contains("href=\"page-parts.html#comparison\"", File.ReadAllText(Path.Combine(manual, "index.html")));
    }

    [Theory]
    [InlineData("de-DE", "de.png")]
    [InlineData("es-ES", "es.png")]
    [InlineData("fr-FR", "fr.png")]
    [InlineData("ko-KR", "kr.png")]
    [InlineData("pt-BR", "br.png")]
    [InlineData("zh-CN", "cn.png")]
    [InlineData("zh-TW", "tw.png")]
    public void LanguagePack_HasMatchingKeysFormatSpecifiersFlagAndManual(string culture, string flagFileName)
    {
        var projectDir = FindProjectDirectory();
        var en = ReadResx(Path.Combine(projectDir, "Properties", "Resources.resx"));
        var packDir = Path.Combine(projectDir, "LanguagePacks", culture);
        var packResx = Path.Combine(packDir, "QBDrumMap.Resources.resx");

        Assert.True(File.Exists(packResx), $"Missing resx for {culture}");
        Assert.True(File.Exists(Path.Combine(packDir, flagFileName)), $"Missing flag for {culture}");

        var pack = ReadResx(packResx);
        Assert.Empty(en.Keys.Except(pack.Keys, StringComparer.Ordinal));
        Assert.Empty(pack.Keys.Except(en.Keys, StringComparer.Ordinal));

        foreach (var (key, enValue) in en)
        {
            var value = pack[key];
            Assert.False(string.IsNullOrWhiteSpace(value), $"{culture}: empty value for '{key}'");
            var enSpecs = FormatSpecifier.Matches(enValue).Select(m => m.Value).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            var packSpecs = FormatSpecifier.Matches(value).Select(m => m.Value).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            Assert.Equal(enSpecs, packSpecs);
        }

        var enManualDir = Path.Combine(projectDir, "Resources", "Document", "Manual", "en");
        var packManualDir = Path.Combine(packDir, "Manual");
        Assert.True(Directory.Exists(packManualDir), $"Missing Manual directory for {culture}");

        var enPages = Directory.EnumerateFiles(enManualDir, "*.html").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var packPages = Directory.EnumerateFiles(packManualDir, "*.html").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(enPages, packPages);
    }

    [Fact]
    public async Task LanguagePacks_AllSevenLoadSwitchAndRenderWithoutErrorsInHeadless()
    {
        var projectDir = FindProjectDirectory();
        var packsDir = Path.Combine(projectDir, "LanguagePacks");
        var manager = LocalizationManager.Instance;
        manager.RegisterResourceManager(ResourceGroup, QBDrumMap.Resources.ResourceManager);

        var expected = new (string Culture, string DeleteTitle, string ResetPitch, string MoveTop, string MoveUp)[]
        {
            ("de-DE", "Löschen", "Nach Tonhöhe sortieren", "Ganz nach oben", "Nach oben"),
            ("es-ES", "Eliminar", "Ordenar por tono", "Mover al principio", "Subir"),
            ("fr-FR", "Supprimer", "Trier par hauteur", "Tout en haut", "Monter"),
            ("ko-KR", "삭제", "피치순으로 정렬", "맨 위로 이동", "위로 이동"),
            ("pt-BR", "Excluir", "Ordenar por tom", "Mover para o topo", "Mover para cima"),
            ("zh-CN", "删除", "按音高升序排列", "移至顶部", "上移"),
            ("zh-TW", "刪除", "按音高升序排列", "移至頂部", "上移"),
        };

        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var localization = new LocalizationScope();
            var bindingLog = new LanguageSelectorBindingTests.BindingLogSink();
            var previousSink = Logger.Sink;
            Logger.Sink = bindingLog;
            try
            {
                manager.Initialize(packsDir);
                Assert.Empty(manager.LanguagePackErrors);

                var map = new MapData();
                var settings = new SettingService(null!, null!);
                using var settingViewModel = new SettingViewModel(settings, null!);
                using var searchViewModel = new SearchArticulationViewModel(map) { FilterArticulationName = string.Empty };
                using var exportViewModel = new ExportViewModel(map, null!, settings);
                using var midiViewModel = new ConvertMidiViewModel(map, null!, settings);
                var search = new SearchArticulation { DataContext = searchViewModel };
                var shell = new ShellWindow();
                var setting = new SettingPage(settingViewModel);
                var plugin = new PluginPage();
                var parts = new PartsPage();
                var articulations = new ArticulationsPage();
                var export = new ExportPage(exportViewModel);
                var midi = new ConvertMidiPage(midiViewModel);
                var host = new Window { Width = 580, Height = 600 };
                var pages = new (UserControl Page, string[] Keys)[]
                {
                    (setting, ["Setting_PageTitle", "Setting_AccentColor", "Setting_StartUpPage", "Setting_IsOpenTheLastFileOpened"]),
                    (plugin, ["Title_PluginPage"]),
                    (parts, ["Parts_Title"]),
                    (articulations, ["Title_ArticulationsPage", "Label_ArticulationsDrumMapOrder"]),
                    (export, ["Title_ExportPage", "Setting_UseArticulationPitchName", "Setting_UseArticulationWhenExporting"]),
                    (midi, ["Title_ConvertMidiPage", "Label_SelectMidiFile", "Label_ConvertTo", "ButtonConvert"]),
                };

                try
                {
                    search.Show();
                    shell.Show();
                    host.Show();
                    foreach (var item in expected)
                    {
                        Assert.Contains(manager.AvailableLanguages, l => l.Code == item.Culture);
                        host.Content = setting;
                        host.UpdateLayout();
                        var languagePicker = Assert.Single(setting.GetVisualDescendants().OfType<ComboBox>(),
                            combo => combo.ItemsSource?.OfType<LanguageInfo>().Any() == true);
                        languagePicker.SelectedItem = Assert.Single(languagePicker.Items.OfType<LanguageInfo>(),
                            language => language.Code == item.Culture);
                        Dispatcher.UIThread.RunJobs();
                        Assert.Equal(item.Culture, settings.Language);

                        Assert.Equal(item.DeleteTitle, manager.Require(() => QBDrumMap.Resources.Title_Command_Delete));
                        Assert.Equal(item.ResetPitch, manager.Require(() => QBDrumMap.Resources.ResetOrderByPitch));
                        Assert.Equal(item.MoveTop, manager.Require(() => QBDrumMap.Resources.ButtonMoveTop));
                        Assert.Equal(item.MoveUp, manager.Require(() => QBDrumMap.Resources.ButtonMoveUp));
                        Assert.NotEqual(
                            manager.Require(() => QBDrumMap.Resources.ButtonMoveTop),
                            manager.Require(() => QBDrumMap.Resources.ButtonMoveUp));
                        Assert.NotEqual(
                            manager.Require(() => QBDrumMap.Resources.ButtonMoveDown),
                            manager.Require(() => QBDrumMap.Resources.ButtonMoveBottom));

                        search.UpdateLayout();
                        shell.UpdateLayout();
                        var pack = ReadResx(Path.Combine(packsDir, item.Culture, "QBDrumMap.Resources.resx"));
                        Assert.Equal(pack["Label_Articulations"], search.Title);
                        AssertVisibleText(search, pack["Label_Articulation"]);
                        var filter = Assert.Single(search.GetVisualDescendants().OfType<TextBox>());
                        Assert.Equal(pack["Label_ArticulationFilter"], filter.PlaceholderText);
                        AssertVisibleText(search, pack["Label_ArticulationFilter"]);
                        Assert.Contains(shell.GetVisualDescendants().OfType<MenuItem>(), menu => Equals(menu.Header, pack["File"]));
                        Assert.Contains(shell.GetVisualDescendants().OfType<MenuItem>(), menu => Equals(menu.Header, pack["Help"]));

                        foreach (var (page, keys) in pages)
                        {
                            host.Content = page;
                            host.UpdateLayout();
                            foreach (var key in keys)
                            {
                                AssertVisibleText(host, pack[key]);
                            }
                        }
                    }
                }
                finally
                {
                    host.Close();
                    shell.Close();
                    search.Close();
                }
                Assert.Empty(bindingLog.Messages);
            }
            finally
            {
                Logger.Sink = previousSink;
            }
        }, CancellationToken.None);
    }

    private static void AssertVisibleText(Window window, string expected)
    {
        var candidates = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.Text == expected)
            .ToArray();
        Assert.True(candidates.Length > 0, $"'{expected}' was not displayed in {window.Content?.GetType().Name}.");
        var measurements = new List<string>();
        bool fits = candidates.Any(text =>
        {
            var formatted = new FormattedText(
                expected,
                CultureInfo.CurrentUICulture,
                text.FlowDirection,
                new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
                text.FontSize,
                Brushes.Black);
            if (text.TextWrapping != TextWrapping.NoWrap && text.Bounds.Width > 0)
            {
                formatted.MaxTextWidth = text.Bounds.Width;
            }

            measurements.Add($"text {formatted.Width:0.##} × {formatted.Height:0.##}, bounds {text.Bounds}, at {text.TranslatePoint(default, window)}");
            const double layoutRoundingTolerance = 1;
            if (formatted.Width > text.Bounds.Width + layoutRoundingTolerance
                || formatted.Height > text.Bounds.Height + layoutRoundingTolerance)
            {
                return false;
            }

            var origin = text.TranslatePoint(default, window);
            if (origin is not { } position)
            {
                return false;
            }

            return position.X >= -layoutRoundingTolerance
                && position.Y >= -layoutRoundingTolerance
                && position.X + formatted.Width <= window.Bounds.Width + layoutRoundingTolerance
                && position.Y + formatted.Height <= window.Bounds.Height + layoutRoundingTolerance;
        });
        Assert.True(fits, $"'{expected}' in {window.Content?.GetType().Name}: {string.Join("; ", measurements)}");
    }
}
