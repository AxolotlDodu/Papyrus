using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace PdfCompressor.Core.Imaging;

/// <summary>Formats natively supported by ImageSharp (JPEG, PNG, BMP, GIF, TIFF, WebP, TGA, PBM, QOI).</summary>
public sealed class ImageSharpLoader : IImageLoader
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".tga", ".pbm", ".qoi",
    };

    public bool CanLoad(string path) => Extensions.Contains(Path.GetExtension(path));

    public async Task<Image<Rgb24>> LoadAsync(string path, CancellationToken ct = default)
    {
        // Load with alpha, flatten on white (transparent PNG scans would otherwise turn black).
        using var rgba = await Image.LoadAsync<Rgba32>(path, ct);
        rgba.Mutate(x => x.BackgroundColor(Color.White));
        return rgba.CloneAs<Rgb24>();
    }
}
