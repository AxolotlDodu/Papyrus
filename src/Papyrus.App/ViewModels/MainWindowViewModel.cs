using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Papyrus.App.Services;
using Papyrus.Core;
using Papyrus.Core.Compression;
using Papyrus.Core.Imaging;
using Papyrus.Core.Pdf;

namespace Papyrus.App.ViewModels;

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
    [ObservableProperty] private int _selectedTabIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewWidth))]
    private double _zoom = 1;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Glissez des images ou des PDF ici, ou cliquez sur « Ajouter ».";
    [ObservableProperty] private string _resultText = "";
    [ObservableProperty] private bool _targetReached = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    private byte[]? _lastPdf;

    public ObservableCollection<PageItemViewModel> Pages { get; } = [];

    public IReadOnlyList<string> Units { get; } = ["Ko", "Mo"];

    public IReadOnlyList<PageFormatOption> Formats => PageFormatOption.All;

    public double PreviewWidth => BasePreviewWidth * Zoom;

    private bool _loadingSettings;

    public MainWindowViewModel()
    {
        // Restore the last session's settings without triggering a save/recompute for each property.
        var saved = SettingsStore.Load();
        _loadingSettings = true;
        TargetValue = saved.TargetValue > 0 ? saved.TargetValue : 1;
        SelectedUnit = Units.Contains(saved.Unit) ? saved.Unit : "Mo";
        SelectedFormat = Formats.FirstOrDefault(f => f.Format == saved.Format) ?? Formats[0];
        MarginMm = Math.Clamp(saved.MarginMm, 0, 50);
        Grayscale = saved.Grayscale;
        _loadingSettings = false;
    }

    public bool CanSave => LastPdf is not null;

    // ---------- Adding pages ----------

    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        var files = ExpandPaths(paths).ToList();
        if (files.Count == 0)
        {
            StatusText = "Aucune image ou PDF compatible trouvé.";
            return;
        }

        int added = 0;
        foreach (var file in files)
        {
            StatusText = $"Chargement de {Path.GetFileName(file)}…";
            try
            {
                if (PdfRasterizer.IsPdf(file))
                {
                    added += await AddPdfPagesAsync(file);
                }
                else
                {
                    var source = await Task.Run(() => SourceImage.LoadAsync(file, _loader));
                    await AddPageAsync(source);
                    added++;
                }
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

    /// <summary>Each page of the PDF becomes its own page item (movable, rotatable, removable individually).</summary>
    private async Task<int> AddPdfPagesAsync(string file)
    {
        string name = Path.GetFileName(file);
        using var pdf = await Task.Run(() => PdfRasterizer.Open(file));

        int added = 0;
        for (int i = 0; i < pdf.PageCount; i++)
        {
            StatusText = $"Import de {name} — page {i + 1}/{pdf.PageCount}…";
            int index = i;
            var source = await Task.Run(() => pdf.RenderPage(index));
            await AddPageAsync(source);
            added++;
        }
        return added;
    }

    private async Task AddPageAsync(SourceImage source)
    {
        var item = new PageItemViewModel(source);
        await item.RefreshPreviewsAsync();
        Pages.Add(item);
        item.Number = Pages.Count;
    }

    private bool IsSupported(string path) => _loader.CanLoad(path) || PdfRasterizer.IsPdf(path);

    /// <summary>Files are kept in the given order; folders are scanned (sorted by name).</summary>
    private IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                             .Where(IsSupported)
                             .Order(StringComparer.OrdinalIgnoreCase))
                    yield return file;
            }
            else if (File.Exists(path) && IsSupported(path))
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

    /// <summary>Click on a page in the document view: select it and open the comparison.</summary>
    [RelayCommand]
    private void OpenInComparison(PageItemViewModel page)
    {
        SelectedPage = page;
        SelectedTabIndex = 0;
    }

    // ---------- Drag-to-reorder (driven by the view) ----------

    /// <summary>Live move while dragging; the recompute waits for <see cref="EndReorder"/>.</summary>
    public void MovePage(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= Pages.Count || to >= Pages.Count) return;
        Pages.Move(from, to);
        Renumber();
    }

    public void EndReorder(bool orderChanged)
    {
        if (orderChanged)
            ScheduleRecompute();
    }

    // ---------- Zoom ----------

    public const double MinZoom = 0.25;
    public const double MaxZoom = 8;

    [RelayCommand]
    private void ZoomIn() => ZoomBy(1.25);

    [RelayCommand]
    private void ZoomOut() => ZoomBy(1 / 1.25);

    /// <summary>Multiplies the zoom, clamped. Returns the ratio actually applied.</summary>
    public double ZoomBy(double factor)
    {
        double old = Zoom;
        Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        return Zoom / old;
    }

    [RelayCommand]
    private void ZoomReset() => Zoom = 1;

    private void Renumber()
    {
        for (int i = 0; i < Pages.Count; i++)
            Pages[i].Number = i + 1;
    }

    // ---------- Settings → live recompute ----------

    partial void OnTargetValueChanged(decimal? value) => OnSettingChanged();
    partial void OnSelectedUnitChanged(string value) => OnSettingChanged();
    partial void OnSelectedFormatChanged(PageFormatOption value) => OnSettingChanged();
    partial void OnMarginMmChanged(decimal? value) => OnSettingChanged();
    partial void OnGrayscaleChanged(bool value) => OnSettingChanged();

    private void OnSettingChanged()
    {
        if (_loadingSettings) return;
        SaveSettings();
        ScheduleRecompute();
    }

    /// <summary>Saved on every change and on close. An empty/invalid size field keeps the last valid value.</summary>
    private void SaveSettings()
    {
        var previous = SettingsStore.Load();
        SettingsStore.Save(new AppSettings
        {
            TargetValue = TargetValue is { } t && t > 0 ? t : previous.TargetValue,
            Unit = SelectedUnit,
            Format = SelectedFormat.Format,
            MarginMm = MarginMm ?? 0,
            Grayscale = Grayscale,
        });
    }

    private CompressionSettings? BuildSettings()
    {
        if (TargetValue is not { } target || target <= 0)
            return null;

        long multiplier = SelectedUnit == "Mo" ? 1024L * 1024 : 1024L;

        return new CompressionSettings
        {
            TargetBytes = (long)(target * multiplier),
            Format = SelectedFormat.Format,
            MarginMm = (double)(MarginMm ?? 0),
            Grayscale = Grayscale,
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
                StatusText = "Glissez des images ou des PDF ici, ou cliquez sur « Ajouter ».";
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
            ApplyResult(pages, result, settings);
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

    private void ApplyResult(IReadOnlyList<PageItemViewModel> pages, CompressionResult result, CompressionSettings settings)
    {
        for (int i = 0; i < pages.Count; i++)
            pages[i].ApplyResult(result.Pages[i], settings.Format, settings.MarginMm);

        LastPdf = result.Pdf;
        TargetReached = result.TargetReached;
        ResultText = $"{SizeFormatter.Format(result.SizeBytes)} / {SizeFormatter.Format(result.TargetBytes)}";

        int warnings = result.Pages.Count(p => p.NeedsCheck);
        StatusText = !result.TargetReached
            ? "Taille cible inatteignable même à la compression maximale. Augmentez la taille cible."
            : warnings > 0
                ? $"{pages.Count} page(s) — {warnings} page(s) très compressée(s) : vérifiez la lisibilité dans l'aperçu."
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
        SaveSettings();
        _recomputeCts?.Cancel();
        try { _runningCompression?.Wait(TimeSpan.FromSeconds(2)); } catch { /* shutting down */ }
        foreach (var page in Pages) page.Dispose();
    }
}
