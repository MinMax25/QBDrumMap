using Avalonia.Controls;
using Avalonia.Threading;
using QBDrumMap.Services;

namespace UnitTest;

public class JapaneseFontTests
{
    [Fact]
    public async Task ChangingLanguageUpdatesTheWindowAndInheritedTextFont()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var originalCulture = Thread.CurrentThread.CurrentUICulture.Name;
            var text = new TextBlock { Text = "ファイル" };
            var window = new Window { Content = text };
            window.Show();
            try
            {
                SettingService.ApplyLanguage("ja-JP");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.Equal("Meiryo UI", window.FontFamily.Name);
                Assert.Equal("Meiryo UI", text.FontFamily.Name);

                SettingService.ApplyLanguage("en-US");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.Equal("Segoe UI", window.FontFamily.Name);
                Assert.Equal("Segoe UI", text.FontFamily.Name);
            }
            finally
            {
                window.Close();
                SettingService.ApplyLanguage(string.IsNullOrEmpty(originalCulture) ? "en-US" : originalCulture);
            }
        }, CancellationToken.None);
    }
}
