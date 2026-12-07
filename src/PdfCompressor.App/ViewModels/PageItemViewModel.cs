using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using PdfCompressor.Core;
using PdfCompressor.Core.Compression;
using PdfCompressor.Core.Imaging;

namespace PdfCompressor.App.ViewModels;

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

    public void ApplyResult(EncodedPage page)
    {
        CompressedPreview = ToBitmap(page.Jpeg);
        Info = $"{SizeFormatter.Format(page.Jpeg.Length)} · Q{page.Quality} · {page.Dpi:0} dpi";
        HasWarning = page.BelowMinDpi || page.AtFloor;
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
