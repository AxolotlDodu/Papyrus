using Avalonia;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Papyrus.Core;
using Papyrus.Core.Compression;
using Papyrus.Core.Imaging;
using Papyrus.Core.Layout;

namespace Papyrus.App.ViewModels;

public partial class PageItemViewModel : ViewModelBase, IDisposable
{
    private const int ThumbnailLongSide = 220;
    private const int OriginalPreviewLongSide = 2400;

    [ObservableProperty] private int _number;
    [ObservableProperty] private int _rotation;
    [ObservableProperty] private Bitmap? _thumbnail;
    [ObservableProperty] private Bitmap? _originalPreview;
    [ObservableProperty] private Bitmap? _compressedPreview;
    [ObservableProperty] private string _info = "—";
    [ObservableProperty] private string _originalInfo = "";
    [ObservableProperty] private bool _hasWarning;
    [ObservableProperty] private bool _isDragging;

    // Page layout in PDF points, from the same PageGeometry the PdfBuilder uses (A4 portrait until computed).
    [ObservableProperty] private double _pageWidthPt = 595.28;
    [ObservableProperty] private double _pageHeightPt = 841.89;
    [ObservableProperty] private double _imageWidthPt = 595.28;
    [ObservableProperty] private double _imageHeightPt = 841.89;
    [ObservableProperty] private Thickness _imageMargin;

    public PageItemViewModel(SourceImage source)
    {
        Source = source;
    }

    public SourceImage Source { get; }

    public string FileName => Path.GetFileName(Source.Path);

    public async Task RefreshPreviewsAsync()
    {
        int rotation = Rotation;
        var (thumb, original) = await Task.Run(() => (
            Source.RenderPreviewJpeg(rotation, ThumbnailLongSide, 85),
            Source.RenderPreviewJpeg(rotation, OriginalPreviewLongSide, 92)));

        Thumbnail = ToBitmap(thumb);
        OriginalPreview = ToBitmap(original);

        var (w, h) = Source.RotatedSize(rotation);
        OriginalInfo = $"{w} × {h} px";
        CompressedPreview = null; // stale until the next compression pass
        Info = "…";
    }

    public void ApplyResult(EncodedPage page, PageFormat format, double marginMm)
    {
        var geometry = PageGeometry.Compute(page.PixelWidth, page.PixelHeight, format, marginMm);
        PageWidthPt = geometry.PageWidthPt;
        PageHeightPt = geometry.PageHeightPt;
        ImageWidthPt = geometry.ImageWidthPt;
        ImageHeightPt = geometry.ImageHeightPt;
        ImageMargin = new Thickness(geometry.ImageXPt, geometry.ImageYPt, 0, 0);

        CompressedPreview = ToBitmap(page.Jpeg);
        Info = $"{SizeFormatter.Format(page.Jpeg.Length)} · Q{page.Quality} · {page.Dpi:0} dpi";
        HasWarning = page.NeedsCheck;
    }

    private static Bitmap ToBitmap(byte[] jpeg)
    {
        using var ms = new MemoryStream(jpeg, writable: false);
        return new Bitmap(ms);
    }

    // Dispose replaced bitmaps (bindings have already switched to the new one).
    partial void OnThumbnailChanged(Bitmap? oldValue, Bitmap? newValue) => oldValue?.Dispose();
    partial void OnOriginalPreviewChanged(Bitmap? oldValue, Bitmap? newValue) => oldValue?.Dispose();
    partial void OnCompressedPreviewChanged(Bitmap? oldValue, Bitmap? newValue) => oldValue?.Dispose();

    public void Dispose()
    {
        Thumbnail = null;
        OriginalPreview = null;
        CompressedPreview = null;
        Source.Dispose();
    }
}
