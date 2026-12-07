using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;

namespace PdfCompressor.Core.Compression;

public static class JpegPageEncoder
{
    public static byte[] Encode(Image<Rgb24> image, int quality, bool grayscale)
    {
        var encoder = new JpegEncoder
        {
            Quality = quality,
            ColorType = grayscale ? JpegEncodingColor.Luminance : JpegEncodingColor.YCbCrRatio420,
        };

        using var ms = new MemoryStream();
        image.SaveAsJpeg(ms, encoder);
        return ms.ToArray();
    }
}
