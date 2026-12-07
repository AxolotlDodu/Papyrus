using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace PdfCompressor.Core.Imaging;

/// <summary>
/// A decoded, EXIF-oriented source image kept in memory for the whole session.
/// Read-only after construction, so it can be rendered from several threads at once.
/// </summary>
public sealed class SourceImage : IDisposable
{
    /// <summary>Hard cap on stored resolution (long side). 6000 px ≈ 500 DPI on A4, more than any target needs.</summary>
    public const int DefaultMaxLongSide = 6000;

    private readonly Image<Rgb24> _pixels;

    private SourceImage(string path, Image<Rgb24> pixels)
    {
        Path = path;
        _pixels = pixels;
    }

    public string Path { get; }
    public int Width => _pixels.Width;
    public int Height => _pixels.Height;

    public static async Task<SourceImage> LoadAsync(
        string path, IImageLoader loader, int maxLongSide = DefaultMaxLongSide, CancellationToken ct = default)
    {
        var image = await loader.LoadAsync(path, ct);
        try
        {
            image.Mutate(x =>
            {
                x.AutoOrient();
                if (Math.Max(image.Width, image.Height) > maxLongSide)
                    x.Resize(new ResizeOptions { Size = new Size(maxLongSide, maxLongSide), Mode = ResizeMode.Max });
            });
            return new SourceImage(path, image);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    /// <summary>Size after applying a rotation (90/270 swap width and height).</summary>
    public (int Width, int Height) RotatedSize(int rotation) =>
        NormalizeRotation(rotation) is 90 or 270 ? (Height, Width) : (Width, Height);

    /// <summary>Returns a new image rotated and downscaled so its long side is at most <paramref name="maxLongSide"/>.</summary>
    public Image<Rgb24> Render(int rotation, int maxLongSide)
    {
        var mode = NormalizeRotation(rotation) switch
        {
            90 => RotateMode.Rotate90,
            180 => RotateMode.Rotate180,
            270 => RotateMode.Rotate270,
            _ => RotateMode.None,
        };

        return _pixels.Clone(x =>
        {
            if (mode != RotateMode.None)
                x.Rotate(mode);
            if (Math.Max(_pixels.Width, _pixels.Height) > maxLongSide)
                x.Resize(new ResizeOptions
                {
                    Size = new Size(maxLongSide, maxLongSide),
                    Mode = ResizeMode.Max,
                    Sampler = KnownResamplers.Lanczos3,
                });
        });
    }

    /// <summary>JPEG bytes for UI previews (thumbnails, "original" pane).</summary>
    public byte[] RenderPreviewJpeg(int rotation, int maxLongSide, int quality = 90)
    {
        using var image = Render(rotation, maxLongSide);
        using var ms = new MemoryStream();
        image.SaveAsJpeg(ms, new JpegEncoder { Quality = quality });
        return ms.ToArray();
    }

    public static int NormalizeRotation(int rotation) => ((rotation % 360) + 360) % 360;

    public void Dispose() => _pixels.Dispose();
}
