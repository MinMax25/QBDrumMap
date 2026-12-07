using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using libQBAvalonia.DialogServices;
using Xunit;

namespace UnitTest;

public class ThreeButtonDialogTests
{
    [Theory]
    [InlineData(true, "#ff292d33")]
    [InlineData(false, "#ffffffff")]
    public async Task DialogUsesExistingThemeBackground(bool dark, string expected)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var vm = new GenericDialogViewModel { IsThreeChoice = true };
            var dialog = new GenericDialog { DataContext = vm, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            dialog.Show(); Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse(expected), Assert.IsAssignableFrom<ISolidColorBrush>(dialog.Background).Color);
            Assert.True(dialog.FindControl<Button>("ThirdChoiceButton")!.IsEffectivelyVisible);
            dialog.Close();
        }, CancellationToken.None);
    }
}
