using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace PdfCompressor.Core.Imaging;

/// <summary>
/// Decodes a file into an RGB image. Swap or chain implementations to add formats
/// (e.g. the HEIC/HEIF loader from ImageToJpg.Core).
/// </summary>
public interface IImageLoader
{
    bool CanLoad(string path);

    Task<Image<Rgb24>> LoadAsync(string path, CancellationToken ct = default);
}
