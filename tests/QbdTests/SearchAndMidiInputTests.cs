using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.Views;
using Xunit;

namespace UnitTest;

public sealed class SearchAndMidiInputTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("escape-grid")]
    [InlineData("escape-filter")]
    [InlineData("close")]
    public async Task ArticulationDialogReturnsOnlyTheConfirmedRow(string operation)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Part" };
            var selected = new Articulation { ID = 1, Name = "Selected", DisplayOrder = 1 };
            var confirmed = new Articulation { ID = 2, Name = "Confirmed", DisplayOrder = 2 };
            part.Articulations.Add(selected);
            part.Articulations.Add(confirmed);
            map.Parts.Add(part);

            using var viewModel = new SearchArticulationViewModel(map);
            var owner = new Window { Width = 800, Height = 600 };
            owner.Show();
            int callbackCount = 0;
            Articulation? result = null;
            var service = new WindowService(new SearchViewModelProvider(viewModel));
            var dialogTask = service.ShowWindowWithCallbackAsync<SearchArticulation, SearchArticulationViewModel, Articulation>(
                owner: owner,
                resultCallback: value =>
                {
                    result = value;
                    callbackCount++;
                });
            var dialog = Assert.IsType<SearchArticulation>(Assert.Single(owner.OwnedWindows));
            try
            {
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                var grid = Assert.Single(dialog.GetVisualDescendants().OfType<DataGrid>());
                grid.SelectedItem = selected;
                Assert.Null(viewModel.GetResult());

                if (operation == "confirm")
                {
                    var button = Assert.Single(grid.GetVisualDescendants().OfType<Button>(),
                        candidate => ReferenceEquals(candidate.CommandParameter, confirmed));
                    Assert.Same(viewModel.ConfirmArticulationCommand, button.Command);
                    var location = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), dialog)!.Value;
                    dialog.MouseDown(location, MouseButton.Left, RawInputModifiers.None);
                    dialog.MouseUp(location, MouseButton.Left, RawInputModifiers.None);
                }
                else if (operation is "escape-grid" or "escape-filter")
                {
                    var source = operation == "escape-grid"
                        ? (Control)grid
                        : Assert.Single(dialog.GetVisualDescendants().OfType<TextBox>());
                    source.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
                }
                else
                {
                    dialog.Close();
                }

                await dialogTask.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.Equal(1, callbackCount);
                Assert.Same(operation == "confirm" ? confirmed : null, result);
            }
            finally
            {
                if (dialog.IsVisible)
                {
                    dialog.Close();
                }

                owner.Close();
            }
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData("single", true)]
    [InlineData("multiple", false)]
    [InlineData("extension", false)]
    [InlineData("remote", false)]
    [InlineData("folder", false)]
    [InlineData("empty", false)]
    [InlineData("move-only", false)]
    [InlineData("no-context", false)]
    public async Task MidiDragOverAndDropUseTheSameAcceptanceRule(string input, bool accepted)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var viewModel = new ConvertMidiViewModel(new MapData(), null!, new SettingService(null!, null!));
            var page = new ConvertMidiPage(viewModel);
            if (input == "no-context")
            {
                page.DataContext = null;
            }

            var data = new DataTransfer();
            if (input != "empty")
            {
                var file = input switch
                {
                    "remote" => StorageItemProxy.Create<IStorageFile>("https://example.test/clip.mid"),
                    "folder" => (IStorageItem)StorageItemProxy.Create<IStorageFolder>("file:///C:/clip.mid"),
                    "extension" => StorageItemProxy.Create<IStorageFile>("file:///C:/clip.wav"),
                    _ => StorageItemProxy.Create<IStorageFile>("file:///C:/clip.MID")
                };
                data.Add(DataTransferItem.CreateFile(file));
                if (input == "multiple")
                {
                    data.Add(DataTransferItem.CreateFile(StorageItemProxy.Create<IStorageFile>("file:///C:/other.mid")));
                }
            }

            var availableEffects = input == "move-only" ? DragDropEffects.Move : DragDropEffects.Copy | DragDropEffects.Move;
            var dragOver = new DragEventArgs(DragDrop.DragOverEvent, data, page, default, KeyModifiers.None)
            {
                DragEffects = availableEffects
            };
            var drop = new DragEventArgs(DragDrop.DropEvent, data, page, default, KeyModifiers.None)
            {
                DragEffects = availableEffects
            };

            page.RaiseEvent(dragOver);
            Assert.True(dragOver.Handled);
            Assert.Equal(accepted ? DragDropEffects.Copy : DragDropEffects.None, dragOver.DragEffects);
            Assert.Empty(viewModel.LastConvertMIDIFilePath);

            page.RaiseEvent(drop);
            Assert.True(drop.Handled);
            Assert.Equal(dragOver.DragEffects, drop.DragEffects);
            Assert.Equal(accepted ? new Uri("file:///C:/clip.MID").LocalPath : string.Empty, viewModel.LastConvertMIDIFilePath);
        }, CancellationToken.None);
    }

    private sealed class SearchViewModelProvider(SearchArticulationViewModel viewModel) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(SearchArticulationViewModel) ? viewModel : null;
    }

    public class StorageItemProxy : DispatchProxy
    {
        private Uri _path = null!;

        public static T Create<T>(string uri) where T : class, IStorageItem
        {
            var item = Create<T, StorageItemProxy>();
            ((StorageItemProxy)(object)item)._path = new Uri(uri);
            return item;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod?.Name == "get_Path" ? _path : throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
