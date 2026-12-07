namespace PdfCompressor.Core.Layout;

public enum PageFormat
{
    /// <summary>210 × 297 mm, orientation follows the image.</summary>
    A4,

    /// <summary>8.5 × 11 in, orientation follows the image.</summary>
    Letter,

    /// <summary>Page has the image's aspect ratio, long side = 297 mm.</summary>
    FitToImage,
}
