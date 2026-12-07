using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PdfCompressor.Core;
using PdfCompressor.Core.Compression;
using PdfCompressor.Core.Imaging;

namespace PdfCompressor.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private const int RecomputeDelayMs = 400;
    private const double BasePreviewWidth = 700;

    // Add the HEIC loader from ImageToJpg.Core here: new CompositeImageLoader(new HeifImageLoader(), new ImageSharpLoader())
    private readonly IImageLoader _loader = new CompositeImageLoader(new ImageSharpLoader());
    private readonly SizeBudgetCompressor _compressor = new();

    private CancellationTokenSource? _recomputeCts;
    private Task? _runningCompression;

    [ObservableProperty] private PageItemViewModel? _selectedPage;

    [ObservableProperty] private decimal? _targetValue = 1;
    [ObservableProperty] private string _selectedUnit = "Mo";
    [ObservableProperty] private PageFormatOption _selectedFormat = PageFormatOption.All[0];
    [ObservableProperty] private decimal? _marginMm = 0;
    [ObservableProperty] private bool _grayscale;
    [ObservableProperty] private decimal? _minDpi = 150;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewWidth))]
    private double _zoom = 1;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Glissez des images ici ou cliquez sur « Ajouter ».";
    [ObservableProperty] private string _resultText = "";
    [ObservableProperty] private bool _targetReached = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    private byte[]? _lastPdf;

    public ObservableCollection<PageItemViewModel> Pages { get; } = [];

    public IReadOnlyList<string> Units { get; } = ["Ko", "Mo"];

    public IReadOnlyList<PageFormatOption> Formats => PageFormatOption.All;

    public double PreviewWidth => BasePreviewWidth * Zoom;

    public bool CanSave => LastPdf is not null;

    // ---------- Adding pages ----------

    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        var files = ExpandPaths(paths).ToList();
        if (files.Count == 0)
        {
            StatusText = "Aucune image compatible trouvée.";
            return;
        }

        int added = 0;
        foreach (var file in files)
        {
            StatusText = $"Chargement de {Path.GetFileName(file)}…";
            try
            {
                var source = await Task.Run(() => SourceImage.LoadAsync(file, _loader));
                var item = new PageItemViewModel(source);
                await item.RefreshPreviewsAsync();
                Pages.Add(item);
                added++;
            }
            catch (Exception ex)
            {
                StatusText = $"Impossible de lire {Path.GetFileName(file)} : {ex.Message}";
            }
        }

        SelectedPage ??= Pages.FirstOrDefault();
        Renumber();
        if (added > 0)
            ScheduleRecompute();
    }

    /// <summary>Files are kept in the given order; folders are scanned (sorted by name).</summary>
    private IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                             .Where(_loader.CanLoad)
                             .Order(StringComparer.OrdinalIgnoreCase))
                    yield return file;
            }
            else if (File.Exists(path) && _loader.CanLoad(path))
            {
                yield return path;
            }
        }
    }

    // ---------- Page commands ----------

    [RelayCommand]
    private void MoveUp(PageItemViewModel page) => Move(page, -1);

    [RelayCommand]
    private void MoveDown(PageItemViewModel page) => Move(page, +1);

    private void Move(PageItemViewModel page, int delta)
    {
        int from = Pages.IndexOf(page);
        int to = from + delta;
        if (from < 0 || to < 0 || to >= Pages.Count) return;

        Pages.Move(from, to);
        Renumber();
        ScheduleRecompute();
    }

    [RelayCommand]
    private async Task RotateAsync(PageItemViewModel page)
    {
        page.Rotation = SourceImage.NormalizeRotation(page.Rotation + 90);
        await page.RefreshPreviewsAsync();
        ScheduleRecompute();
    }

    [RelayCommand]
    private async Task RemoveAsync(PageItemViewModel page)
    {
        int index = Pages.IndexOf(page);
        if (index < 0) return;

        Pages.RemoveAt(index);
        if (SelectedPage == page)
            SelectedPage = Pages.Count == 0 ? null : Pages[Math.Min(index, Pages.Count - 1)];

        // The running compression may still be reading this image: wait for it before disposing.
        await CancelRunningCompressionAsync();
        page.Dispose();

        Renumber();
        ScheduleRecompute();
    }

    [RelayCommand]
    private async Task ClearAsync()
    {
        var removed = Pages.ToList();
        Pages.Clear();
        SelectedPage = null;
        await CancelRunningCompressionAsync();
        foreach (var page in removed) page.Dispose();
        ScheduleRecompute();
    }

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(8, Zoom * 1.25);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(0.25, Zoom / 1.25);

    [RelayCommand]
    private void ZoomReset() => Zoom = 1;

    private void Renumber()
    {
        for (int i = 0; i < Pages.Count; i++)
            Pages[i].Number = i + 1;
    }

    // ---------- Settings → live recompute ----------

    partial void OnTargetValueChanged(decimal? value) => ScheduleRecompute();
    partial void OnSelectedUnitChanged(string value) => ScheduleRecompute();
    partial void OnSelectedFormatChanged(PageFormatOption value) => ScheduleRecompute();
    partial void OnMarginMmChanged(decimal? value) => ScheduleRecompute();
    partial void OnGrayscaleChanged(bool value) => ScheduleRecompute();
    partial void OnMinDpiChanged(decimal? value) => ScheduleRecompute();

    private CompressionSettings? BuildSettings()
    {
        if (TargetValue is not { } target || target <= 0)
            return null;

        long multiplier = SelectedUnit == "Mo" ? 1024L * 1024 : 1024L;
        int minDpi = (int)(MinDpi ?? 150);

        return new CompressionSettings
        {
            TargetBytes = (long)(target * multiplier),
            Format = SelectedFormat.Format,
            MarginMm = (double)(MarginMm ?? 0),
            Grayscale = Grayscale,
            MinDpi = minDpi,
            MaxDpi = Math.Max(minDpi, 300),
        };
    }

    // ---------- Compression ----------

    /// <summary>Debounced: rapid setting changes only trigger one compression.</summary>
    private async void ScheduleRecompute()
    {
        _recomputeCts?.Cancel();
        var cts = new CancellationTokenSource();
        _recomputeCts = cts;

        try
        {
            await Task.Delay(RecomputeDelayMs, cts.Token);

            if (Pages.Count == 0)
            {
                LastPdf = null;
                ResultText = "";
                StatusText = "Glissez des images ici ou cliquez sur « Ajouter ».";
                return;
            }

            if (BuildSettings() is not { } settings)
            {
                StatusText = "Taille cible invalide.";
                return;
            }

            // Make sure a previous (cancelled) run has released its images before starting.
            if (_runningCompression is { } previous)
                await previous.ContinueWith(_ => { }, TaskScheduler.Default);
            cts.Token.ThrowIfCancellationRequested();

            IsBusy = true;
            var pages = Pages.ToList();
            var jobs = pages.Select(p => new PageJob(p.Source, p.Rotation)).ToList();
            var progress = new Progress<string>(message => StatusText = message);

            var task = _compressor.CompressAsync(jobs, settings, progress, cts.Token);
            _runningCompression = task;
            var result = await task;

            if (cts.IsCancellationRequested) return;
            ApplyResult(pages, result);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer request.
        }
        catch (Exception ex)
        {
            StatusText = $"Erreur : {ex.Message}";
            LastPdf = null;
        }
        finally
        {
            if (_recomputeCts == cts)
                IsBusy = false;
        }
    }

    private void ApplyResult(IReadOnlyList<PageItemViewModel> pages, CompressionResult result)
    {
        for (int i = 0; i < pages.Count; i++)
            pages[i].ApplyResult(result.Pages[i]);

        LastPdf = result.Pdf;
        TargetReached = result.TargetReached;
        ResultText = $"{SizeFormatter.Format(result.SizeBytes)} / {SizeFormatter.Format(result.TargetBytes)}";

        int warnings = result.Pages.Count(p => p.BelowMinDpi || p.AtFloor);
        StatusText = !result.TargetReached
            ? "Cible impossible sans passer sous la résolution minimale. Augmentez la taille cible ou baissez le DPI minimum."
            : warnings > 0
                ? $"{pages.Count} page(s) — {warnings} page(s) à vérifier (résolution faible)."
                : $"{pages.Count} page(s) — prêt à enregistrer.";
    }

    private async Task CancelRunningCompressionAsync()
    {
        _recomputeCts?.Cancel();
        if (_runningCompression is { } running)
        {
            try { await running; }
            catch { /* cancelled or failed: either way it no longer touches the images */ }
        }
    }

    public void Dispose()
    {
        _recomputeCts?.Cancel();
        try { _runningCompression?.Wait(TimeSpan.FromSeconds(2)); } catch { /* shutting down */ }
        foreach (var page in Pages) page.Dispose();
    }
}
