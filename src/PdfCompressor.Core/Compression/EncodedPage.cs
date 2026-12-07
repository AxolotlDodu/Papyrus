namespace PdfCompressor.Core.Compression;

/// <summary>
/// A page as it is embedded in the PDF. <see cref="Jpeg"/> is byte-identical to the image stream
/// inside the PDF, so previewing it shows exactly what the reader will see.
/// </summary>
/// <param name="Saturated">Full resolution at max quality: more budget would not change anything.</param>
/// <param name="AtFloor">Minimum quality at minimum resolution: cannot get any smaller.</param>
/// <param name="BelowMinDpi">Resolution is under the readability threshold (source too small).</param>
public sealed record EncodedPage(
    byte[] Jpeg,
    int PixelWidth,
    int PixelHeight,
    int Quality,
    double Dpi,
    bool Saturated,
    bool AtFloor,
    bool BelowMinDpi);
