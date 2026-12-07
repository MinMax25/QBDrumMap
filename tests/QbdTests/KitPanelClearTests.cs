using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using libQBAvalonia.Settings;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Models;
using QBDrumMap.Services;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views.Controls;
using Xunit;

namespace UnitTest;

[Collection(nameof(ScoreOptionsUiCollection))]
public sealed class KitPanelClearTests
{
    [Fact]
    public async Task ClearAppliesTheMidiDefaultsThroughTheExistingSettingsAndDeviceHooks()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var localization = new LocalizationScope();
            var map = new MapData();
            var undo = new UndoManager();
            using var midi = new MidiProbe();
            string path = Path.Combine(Path.GetTempPath(), $"qb-midi-clear-{Guid.NewGuid():N}.toml");
            var store = new TomlSettingStore<AppSettings>(path);
            var settings = new SettingService(store, null!, midi);
            settings.Load();
            settings.MidiInDevice = "Missing input";
            settings.MidiInFixedPitch = 60;
            var plugin = new Plugin { Name = "Test", MidiOutDevice = "Missing output" };
            plugin.RegisterUndoManager(undo);
            var factory = new KitPitchesPanelFactory(map, null!, null!, undo, settings, midi);
            using var vm = new KitPanelViewModel(map, null!, undo, settings, midi, factory, plugin);
            var panel = new KitPanel { DataContext = vm };
            var window = new Window { Content = panel, Width = 1200, Height = 900 };
            window.Show();
            try
            {
                var options = Assert.Single(panel.GetVisualDescendants().OfType<Expander>(),
                    expander => expander.GetLogicalDescendants().OfType<ComboBox>()
                        .Any(combo => ReferenceEquals(combo.ItemsSource, midi.MidiInDevices)));
                options.IsExpanded = true;
                window.UpdateLayout();
                var combos = options.GetVisualDescendants().OfType<ComboBox>().ToArray();
                var input = Assert.Single(combos, combo => ReferenceEquals(combo.ItemsSource, midi.MidiInDevices));
                var pitch = Assert.Single(combos, combo => ReferenceEquals(combo.ItemsSource, vm.NoteNames));
                var output = Assert.Single(combos, combo => ReferenceEquals(combo.ItemsSource, midi.MidiOutDevices));

                Assert.Equal("Missing input", settings.MidiInDevice);
                Assert.Equal("Missing output", plugin.MidiOutDevice);
                Assert.Null(input.SelectedItem);
                Assert.Null(output.SelectedItem);
                ClickClear(window, input);
                ClickClear(window, pitch);
                ClickClear(window, output);

                Assert.Equal(string.Empty, settings.MidiInDevice);
                Assert.Equal(string.Empty, midi.MidiInDevice);
                Assert.Equal(-1, settings.MidiInFixedPitch);
                Assert.Equal(-1, midi.MidiInFixedPitch);
                Assert.Equal(string.Empty, plugin.MidiOutDevice);
                Assert.Equal(string.Empty, midi.MidiOutDevice);
                settings.Save();
                var saved = store.Load().Settings;
                Assert.Equal(string.Empty, saved.MidiInDevice);
                Assert.Equal(-1, saved.MidiInFixedPitch);
                Assert.True(undo.CanUndo);
                undo.Undo();
                Assert.Equal("Missing output", plugin.MidiOutDevice);
                Assert.Equal("Missing output", midi.MidiOutDevice);
                Assert.False(undo.CanUndo);
            }
            finally
            {
                panel.DataContext = null;
                window.Content = null;
                window.Close();
                File.Delete(path);
            }
        }, CancellationToken.None);
    }

    private static void ClickClear(Window window, ComboBox comboBox)
    {
        window.UpdateLayout();
        var button = Assert.Single(comboBox.GetVisualDescendants().OfType<Button>(), candidate => candidate.Name == "ClearButton");
        Assert.True(button.IsVisible);
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Assert.False(comboBox.IsDropDownOpen);
    }

    private sealed class MidiProbe : IMidiService
    {
        public ObservableCollection<string> MidiInDevices { get; } = ["Connected input"];
        public ObservableCollection<string> MidiOutDevices { get; } = ["Connected output"];
        public string MidiInDevice { get; set; } = string.Empty;
        public string MidiOutDevice { get; set; } = string.Empty;
        public string MidiInDevState => string.Empty;
        public string MidiOutDevState => string.Empty;
        public bool MidiThruEnabled { get; set; }
        public bool FixedPitchEnabled { get; set; }
        public int MidiInFixedPitch { get; set; }
        public int MidiOutChannel { get; set; }
        public int SoundCheckVelocity { get; set; }
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public void Dispose() { }
        public void SetSoundCheckPitch(int pitch) { }
        public void SendNoteOn(int pitch, bool isFromMidiDevice = false) { }
        public void SendNoteOff(int pitch, bool isFromMidiDevice = false) { }
        public void SendProgramChange(Plugin plugin, Kit kit) { }
    }
}
