using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace PdfCompressor.Core.Imaging;

/// <summary>Tries each loader in order; first one that accepts the file wins.</summary>
public sealed class CompositeImageLoader(params IImageLoader[] loaders) : IImageLoader
{
    public bool CanLoad(string path) => loaders.Any(l => l.CanLoad(path));

    public Task<Image<Rgb24>> LoadAsync(string path, CancellationToken ct = default)
    {
        var loader = loaders.FirstOrDefault(l => l.CanLoad(path))
            ?? throw new NotSupportedException($"Format non supporté : {Path.GetExtension(path)}");
        return loader.LoadAsync(path, ct);
    }
}
