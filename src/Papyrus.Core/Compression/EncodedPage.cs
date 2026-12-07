namespace Papyrus.Core.Compression;

/// <summary>
/// A page as it is embedded in the PDF. <see cref="Jpeg"/> is byte-identical to the image stream
/// inside the PDF, so previewing it shows exactly what the reader will see.
/// </summary>
/// <param name="Saturated">Full resolution at max quality: more budget would not change anything.</param>
/// <param name="AtFloor">Smallest resolution at floor quality: cannot get any smaller.</param>
/// <param name="LowResolution">Under <see cref="CompressionSettings.WarnBelowDpi"/>: worth checking in the preview.</param>
/// <param name="LowQuality">Under <see cref="CompressionSettings.MinQuality"/>: compression artefacts likely.</param>
public sealed record EncodedPage(
    byte[] Jpeg,
    int PixelWidth,
    int PixelHeight,
    int Quality,
    double Dpi,
    bool Saturated,
    bool AtFloor,
    bool LowResolution,
    bool LowQuality)
{
    public bool NeedsCheck => LowResolution || LowQuality;
}
