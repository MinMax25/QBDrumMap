using Avalonia.Controls;
using Avalonia.Input;

namespace QBDrumMap.Views;

public partial class ArticulationMapView : Window
{
    public ArticulationMapView()
    {
        InitializeComponent();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
