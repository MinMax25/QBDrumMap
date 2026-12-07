using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Styling;
using Avalonia.Threading;
using libQBAvalonia.Localization;
using Xunit;
using QBDrumMap.ViewModels;

namespace UnitTest;

public class LanguageSelectorBindingTests
{
    private static Lazy<HeadlessUnitTestSession> Session => HeadlessTestSession.Instance;

    internal sealed class BindingLogSink : ILogSink
    {
        public List<string> Messages { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) => area == LogArea.Binding && level >= LogEventLevel.Warning;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
        {
            Messages.Add(messageTemplate);
        }

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            Messages.Add($"{messageTemplate} {string.Join(" ", propertyValues)}");
        }
    }

    [Fact]
    public void LanguageInfo_IsSelectable_AndTheGroupHeaderIsNot()
    {
        var info = new LanguageInfo { Code = "en-US", DisplayName = "English", IsBuiltIn = true };

        Assert.True(info.IsSelectable);
        Assert.False(LanguageGroupHeaderItem.BuiltIn.IsSelectable);
        Assert.False(LanguageGroupHeaderItem.LanguagePacks.IsSelectable);
    }

    [Fact]
    public async Task ComboBoxItems_BindIsSelectableWithoutErrors_AndOnlyHeadersAreDisabled()
    {
        await Session.Value.Dispatch(() =>
        {
            var sink = new BindingLogSink();
            var previous = Logger.Sink;
            Logger.Sink = sink;

            try
            {
                object[] items =
                [
                    LanguageGroupHeaderItem.BuiltIn,
                    new LanguageInfo { Code = "ja-JP", DisplayName = "日本語", IsBuiltIn = true },
                    new LanguageInfo { Code = "en-US", DisplayName = "English", IsBuiltIn = true },
                    LanguageGroupHeaderItem.LanguagePacks,
                    new LanguageInfo { Code = "de-DE", DisplayName = "Deutsch", IsBuiltIn = false },
                ];

                var comboBox = new ComboBox { ItemsSource = items };
                var style = new Style(x => x.OfType<ComboBoxItem>());
                style.Setters.Add(new Setter(InputElement.IsEnabledProperty, new Binding("IsSelectable")));
                comboBox.Styles.Add(style);

                var window = new Window { Content = comboBox };
                window.Show();
                comboBox.IsDropDownOpen = true;
                Dispatcher.UIThread.RunJobs();

                for (var i = 0; i < items.Length; i++)
                {
                    var container = Assert.IsType<ComboBoxItem>(comboBox.ContainerFromIndex(i));
                    Assert.Equal(items[i] is LanguageInfo, container.IsEnabled);
                }

                Assert.Empty(sink.Messages);
                window.Close();
            }
            finally
            {
                Logger.Sink = previous;
            }
        }, CancellationToken.None);
    }
}
