using PdfCompressor.Core.Layout;

namespace PdfCompressor.Core.Compression;

public sealed record CompressionSettings
{
    /// <summary>Maximum size of the final PDF, in bytes.</summary>
    public required long TargetBytes { get; init; }

    public PageFormat Format { get; init; } = PageFormat.A4;

    public double MarginMm { get; init; }

    /// <summary>Encode pages as single-channel JPEG. Roughly halves the size of text documents.</summary>
    public bool Grayscale { get; init; }

    /// <summary>Readability floor: pages are never downscaled below this (unless the source itself is smaller).</summary>
    public int MinDpi { get; init; } = 150;

    /// <summary>Pages are never stored above this; extra pixels cost bytes without improving print/screen quality.</summary>
    public int MaxDpi { get; init; } = 300;

    public int MinQuality { get; init; } = 35;

    public int MaxQuality { get; init; } = 90;

    /// <summary>Stop iterating once the PDF uses at least this share of the target.</summary>
    public double FillRatio { get; init; } = 0.92;

    public int MaxPasses { get; init; } = 5;

    public void Validate()
    {
        if (TargetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(TargetBytes));
        if (MinDpi <= 0 || MaxDpi < MinDpi) throw new ArgumentOutOfRangeException(nameof(MinDpi));
        if (MinQuality is < 1 or > 100 || MaxQuality is < 1 or > 100 || MaxQuality < MinQuality)
            throw new ArgumentOutOfRangeException(nameof(MinQuality));
    }
}
