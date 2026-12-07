using System.IO;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class ConvertMidiPage : UserControl
{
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
        if (DataContext is not ConvertMidiViewModel vm || (e.DragEffects & DragDropEffects.Copy) == 0)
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
