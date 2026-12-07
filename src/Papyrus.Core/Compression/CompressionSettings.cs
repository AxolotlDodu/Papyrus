using Papyrus.Core.Layout;

namespace Papyrus.Core.Compression;

/// <summary>
/// The target size always wins: pages are shrunk as far as needed to fit. The user judges readability
/// in the preview and raises the target if needed. Low resolution / quality only produce warnings.
/// </summary>
public sealed record CompressionSettings
{
    /// <summary>Maximum size of the final PDF, in bytes.</summary>
    public required long TargetBytes { get; init; }

    public PageFormat Format { get; init; } = PageFormat.A4;

    public double MarginMm { get; init; }

    /// <summary>Encode pages as single-channel JPEG. Roughly halves the size of text documents.</summary>
    public bool Grayscale { get; init; }

    /// <summary>Pages are never stored above this; extra pixels cost bytes without improving print/screen quality.</summary>
    public int MaxDpi { get; init; } = 300;

    /// <summary>Smallest long side a page can be reduced to, in pixels.</summary>
    public int MinLongSidePx { get; init; } = 64;

    public int MaxQuality { get; init; } = 90;

    /// <summary>
    /// Preferred lowest quality: the resolution is lowered before going under it.
    /// Only the smallest resolution step goes below, down to <see cref="FloorQuality"/>.
    /// </summary>
    public int MinQuality { get; init; } = 30;

    /// <summary>Absolute lowest JPEG quality.</summary>
    public int FloorQuality { get; init; } = 5;

    /// <summary>Pages under this resolution get a warning in the UI. Does not limit compression.</summary>
    public int WarnBelowDpi { get; init; } = 100;

    /// <summary>Stop iterating once the PDF uses at least this share of the target.</summary>
    public double FillRatio { get; init; } = 0.92;

    public int MaxPasses { get; init; } = 5;

    public void Validate()
    {
        if (TargetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(TargetBytes));
        if (MaxDpi <= 0) throw new ArgumentOutOfRangeException(nameof(MaxDpi));
        if (MinLongSidePx < 8) throw new ArgumentOutOfRangeException(nameof(MinLongSidePx));
        if (FloorQuality < 1 || MinQuality < FloorQuality || MaxQuality < MinQuality || MaxQuality > 100)
            throw new ArgumentOutOfRangeException(nameof(MinQuality));
    }
}
