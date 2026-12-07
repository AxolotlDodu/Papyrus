using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using PdfCompressor.App.ViewModels;

namespace PdfCompressor.App.Views;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType ImageFiles = new("Images")
    {
        Patterns = ["*.jpg", "*.jpeg", "*.png", "*.bmp", "*.gif", "*.tif", "*.tiff", "*.webp", "*.heic", "*.heif"],
    };

    private static readonly FilePickerFileType PdfFile = new("PDF") { Patterns = ["*.pdf"] };

    private bool _syncingScroll;

    public MainWindow()
    {
        InitializeComponent();

        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        // Keep both preview panes on the same spot while panning a zoomed page.
        OriginalScroll.ScrollChanged += (_, _) => SyncScroll(OriginalScroll, CompressedScroll);
        CompressedScroll.ScrollChanged += (_, _) => SyncScroll(CompressedScroll, OriginalScroll);
    }

    private MainWindowViewModel ViewModel => (MainWindowViewModel)DataContext!;

    private void SyncScroll(ScrollViewer from, ScrollViewer to)
    {
        if (_syncingScroll) return;
        _syncingScroll = true;
        to.Offset = from.Offset;
        _syncingScroll = false;
    }

    private async void OnAddClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ajouter des images",
            AllowMultiple = true,
            FileTypeFilter = [ImageFiles, FilePickerFileTypes.All],
        });

        await ViewModel.AddPathsAsync(files.Select(f => f.TryGetLocalPath()).OfType<string>());
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.LastPdf is not { } pdf) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Enregistrer le PDF",
            SuggestedFileName = "document.pdf",
            DefaultExtension = "pdf",
            FileTypeChoices = [PdfFile],
            ShowOverwritePrompt = true,
        });
        if (file is null) return;

        try
        {
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await stream.WriteAsync(pdf);
            ViewModel.StatusText = $"Enregistré : {file.Name}";
        }
        catch (Exception ex)
        {
            ViewModel.StatusText = $"Échec de l'enregistrement : {ex.Message}";
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    // Avalonia 12 drag-and-drop API. If this differs from what ImageToJpg uses, copy its handler.
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var items = e.DataTransfer.TryGetFiles();
        if (items is null) return;

        await ViewModel.AddPathsAsync(items.Select(i => i.TryGetLocalPath()).OfType<string>());
    }
}
