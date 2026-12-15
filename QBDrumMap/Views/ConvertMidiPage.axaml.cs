using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using QBDrumMap.Class.MapModels;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class ConvertMidiPage : UserControl
{
    private const double DragThresholdPixels = 4.0;

    private Point? _dragStartPoint;
    private PointerPressedEventArgs _dragPressedEventArgs;
    private KitListItem _dragKitItem;
    private bool _dragUnassigned;
    private bool _isDragging;

    public ConvertMidiPage()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    public ConvertMidiPage(ConvertMidiViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    private void OnMidiDragPointerPressed(object sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control
            || DataContext is not ConvertMidiViewModel { CanDragMidi: true }
            || (control.Name != "UnassignedMidiDragHandle" && control.DataContext is not KitListItem))
        {
            return;
        }

        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragStartPoint = e.GetPosition(control);
        _dragPressedEventArgs = e;
        _dragUnassigned = control.Name == "UnassignedMidiDragHandle";
        _dragKitItem = control.DataContext as KitListItem;
        _isDragging = false;
        e.Handled = true;
    }

    private async void OnMidiDragPointerMoved(object sender, PointerEventArgs e)
    {
        if (sender is not Control control
            || _dragStartPoint is not Point startPoint
            || _dragPressedEventArgs is not PointerPressedEventArgs pressedArgs
            || _isDragging
            || (!_dragUnassigned && _dragKitItem == null))
        {
            return;
        }

        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            ResetDragState();
            return;
        }

        Point currentPoint = e.GetPosition(control);
        double dx = currentPoint.X - startPoint.X;
        double dy = currentPoint.Y - startPoint.Y;
        if (Math.Sqrt((dx * dx) + (dy * dy)) < DragThresholdPixels)
        {
            return;
        }

        _isDragging = true;
        _dragStartPoint = null;
        _dragPressedEventArgs = null;
        e.Handled = true;

        if (DataContext is not ConvertMidiViewModel vm)
        {
            ResetDragState();
            return;
        }

        try
        {
            bool created = _dragUnassigned
                ? vm.TryCreateUnassignedDragMidiFile(out string midiPath, out string errorMessage)
                : vm.TryCreateDragMidiFile(_dragKitItem.KitName, out midiPath, out errorMessage);
            if (!created)
            {
                await vm.ShowDragErrorAsync(errorMessage);
                return;
            }

            var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storageProvider == null)
            {
                return;
            }

            var storageFile = await storageProvider.TryGetFileFromPathAsync(midiPath);
            if (storageFile == null)
            {
                return;
            }

            using var dataTransfer = new DataTransfer();
            dataTransfer.Add(DataTransferItem.CreateFile(storageFile));
            await DragDrop.DoDragDropAsync(pressedArgs, dataTransfer, DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            Trace.TraceError($"[ConvertMidiPage] MIDI drag-and-drop failed: {ex}");
        }
        finally
        {
            ResetDragState();
        }
    }

    private void OnMidiDragPointerReleased(object sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging)
        {
            ResetDragState();
        }
    }

    private void OnMidiDragPointerCaptureLost(object sender, PointerCaptureLostEventArgs e)
    {
        if (!_isDragging)
        {
            ResetDragState();
        }
    }

    private void ResetDragState()
    {
        _dragStartPoint = null;
        _dragPressedEventArgs = null;
        _dragKitItem = null;
        _dragUnassigned = false;
        _isDragging = false;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.DragEffects = TryGetDropCommand(e, out _, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        bool canDrop = TryGetDropCommand(e, out var command, out var path);
        e.DragEffects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;

        if (canDrop)
        {
            command.Execute(path);
        }
    }

    private bool TryGetDropCommand(DragEventArgs e, out ICommand command, out string path)
    {
        command = null;
        path = null;
        if (_isDragging || DataContext is not ConvertMidiViewModel vm || (e.DragEffects & DragDropEffects.Copy) == 0)
        {
            return false;
        }

        var files = e.DataTransfer.TryGetFiles();
        if (files is not { Length: 1 } || files[0] is not IStorageFile file
            || file.TryGetLocalPath() is not string localPath
            || !string.Equals(Path.GetExtension(localPath), ".mid", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        command = vm.DropFileCommand;
        path = localPath;
        return command.CanExecute(path);
    }
}
