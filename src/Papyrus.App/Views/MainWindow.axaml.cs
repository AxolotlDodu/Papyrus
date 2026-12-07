using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Papyrus.App.ViewModels;

namespace Papyrus.App.Views;

public partial class MainWindow : Window
{
    private const double DragThreshold = 6;
    private const double AutoScrollZone = 32;
    private const double AutoScrollStep = 14;
    private const double WheelZoomFactor = 1.15;

    private static readonly FilePickerFileType ImageFiles = new("Images et PDF")
    {
        Patterns = ["*.jpg", "*.jpeg", "*.png", "*.bmp", "*.gif", "*.tif", "*.tiff", "*.webp", "*.heic", "*.heif", "*.pdf"],
    };

    private static readonly FilePickerFileType PdfFile = new("PDF") { Patterns = ["*.pdf"] };

    private bool _syncingScroll;

    // Drag-to-reorder state
    private PageItemViewModel? _pressedPage;
    private Point _pressPoint;
    private bool _reordering;
    private bool _orderChanged;

    public MainWindow()
    {
        InitializeComponent();

        // Files dropped from the explorer
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        // Keep both comparison panes on the same spot while panning a zoomed page.
        OriginalScroll.ScrollChanged += (_, _) => SyncScroll(OriginalScroll, CompressedScroll);
        CompressedScroll.ScrollChanged += (_, _) => SyncScroll(CompressedScroll, OriginalScroll);

        // Ctrl + wheel zoom. Tunnel so it runs before the ScrollViewer scrolls.
        foreach (var scroll in new[] { DocumentScroll, OriginalScroll, CompressedScroll })
            scroll.AddHandler(PointerWheelChangedEvent, OnPreviewWheel, RoutingStrategies.Tunnel);

        // Reorder pages by dragging them in the list. handledEventsToo: ListBoxItem handles the press for selection.
        PageList.AddHandler(PointerPressedEvent, OnPageListPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        PageList.AddHandler(PointerMovedEvent, OnPageListPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        PageList.AddHandler(PointerReleasedEvent, OnPageListPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        PageList.AddHandler(PointerCaptureLostEvent, (_, _) => EndReorder(), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private MainWindowViewModel ViewModel => (MainWindowViewModel)DataContext!;

    // ---------- Comparison scroll sync ----------

    private void SyncScroll(ScrollViewer from, ScrollViewer to)
    {
        if (_syncingScroll) return;
        _syncingScroll = true;
        to.Offset = from.Offset;
        _syncingScroll = false;
    }

    // ---------- Ctrl + wheel zoom ----------

    private void OnPreviewWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || sender is not ScrollViewer scroll || e.Delta.Y == 0)
            return;

        e.Handled = true;

        var mouse = e.GetPosition(scroll);
        var before = scroll.Offset;
        double ratio = ViewModel.ZoomBy(e.Delta.Y > 0 ? WheelZoomFactor : 1 / WheelZoomFactor);
        if (Math.Abs(ratio - 1) < 1e-6) return;

        // Keep the point under the cursor in place.
        scroll.UpdateLayout();
        scroll.Offset = new Vector(
            Math.Max(0, (before.X + mouse.X) * ratio - mouse.X),
            Math.Max(0, (before.Y + mouse.Y) * ratio - mouse.Y));
    }

    // ---------- Drag-to-reorder in the page list ----------

    private void OnPageListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(PageList).Properties.IsLeftButtonPressed || IsInsideButton(e.Source))
            return;

        _pressedPage = (e.Source as StyledElement)?.DataContext as PageItemViewModel;
        _pressPoint = e.GetPosition(PageList);
    }

    private void OnPageListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedPage is null) return;

        var pos = e.GetPosition(PageList);
        if (!_reordering)
        {
            if (Math.Abs(pos.X - _pressPoint.X) < DragThreshold && Math.Abs(pos.Y - _pressPoint.Y) < DragThreshold)
                return;

            _reordering = true;
            _orderChanged = false;
            _pressedPage.IsDragging = true;
            e.Pointer.Capture(PageList);
        }

        int from = ViewModel.Pages.IndexOf(_pressedPage);
        int to = IndexAt(pos.Y);
        if (from >= 0 && to >= 0 && from != to)
        {
            ViewModel.MovePage(from, to);
            ViewModel.SelectedPage = _pressedPage; // Move can drop the selection
            _orderChanged = true;
        }

        AutoScroll(pos.Y);
        e.Handled = true;
    }

    private void OnPageListPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        bool wasReordering = _reordering;
        EndReorder();
        if (wasReordering)
        {
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void EndReorder()
    {
        if (_reordering && _pressedPage is not null)
        {
            _pressedPage.IsDragging = false;
            ViewModel.EndReorder(_orderChanged);
        }

        _pressedPage = null;
        _reordering = false;
        _orderChanged = false;
    }

    /// <summary>Index of the page row under <paramref name="y"/> (list coordinates); clamps above/below the list.</summary>
    private int IndexAt(double y)
    {
        int count = ViewModel.Pages.Count;
        if (count == 0) return -1;
        if (y < 0) return 0;
        if (y > PageList.Bounds.Height) return count - 1;

        for (int i = 0; i < count; i++)
        {
            if (PageList.ContainerFromIndex(i) is not Control container) continue; // not realized (virtualized)
            if (container.TranslatePoint(new Point(0, 0), PageList) is not { } top) continue;
            if (y >= top.Y && y < top.Y + container.Bounds.Height)
                return i;
        }
        return -1;
    }

    private void AutoScroll(double y)
    {
        if (PageList.FindDescendantOfType<ScrollViewer>() is not { } scroll) return;

        if (y < AutoScrollZone)
            scroll.Offset = scroll.Offset.WithY(Math.Max(0, scroll.Offset.Y - AutoScrollStep));
        else if (y > PageList.Bounds.Height - AutoScrollZone)
            scroll.Offset = scroll.Offset.WithY(scroll.Offset.Y + AutoScrollStep);
    }

    private bool IsInsideButton(object? source)
    {
        for (var visual = source as Visual; visual is not null && visual != PageList; visual = visual.GetVisualParent())
            if (visual is Button)
                return true;
        return false;
    }

    // ---------- Files ----------

    private async void OnAddClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ajouter des images ou des PDF",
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

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var items = e.DataTransfer.TryGetFiles();
        if (items is null) return;

        await ViewModel.AddPathsAsync(items.Select(i => i.TryGetLocalPath()).OfType<string>());
    }
}
