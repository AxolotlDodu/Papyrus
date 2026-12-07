namespace PdfCompressor.Core.Layout;

/// <summary>Page size and image placement, in PDF points (1/72 in).</summary>
public readonly record struct PageGeometry(
    double PageWidthPt,
    double PageHeightPt,
    double ImageXPt,
    double ImageYPt,
    double ImageWidthPt,
    double ImageHeightPt)
{
    private const double PointsPerMm = 72.0 / 25.4;

    /// <summary>Physical length of the image's long side on paper, in inches.</summary>
    public double ImageLongSideInches => Math.Max(ImageWidthPt, ImageHeightPt) / 72.0;

    /// <summary>
    /// Computes the page for an image of the given pixel size. Only the aspect ratio matters,
    /// so the result is the same at every downscale step.
    /// </summary>
    public static PageGeometry Compute(int pixelWidth, int pixelHeight, PageFormat format, double marginMm)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(pixelWidth), "Image size must be positive.");

        bool landscape = pixelWidth > pixelHeight;
        double aspectShortOverLong = (double)Math.Min(pixelWidth, pixelHeight) / Math.Max(pixelWidth, pixelHeight);

        (double shortMm, double longMm) = format switch
        {
            PageFormat.A4 => (210.0, 297.0),
            PageFormat.Letter => (215.9, 279.4),
            PageFormat.FitToImage => (297.0 * aspectShortOverLong + 2 * marginMm, 297.0 + 2 * marginMm),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };

        double pageW = (landscape ? longMm : shortMm) * PointsPerMm;
        double pageH = (landscape ? shortMm : longMm) * PointsPerMm;
        double margin = Math.Max(0, marginMm) * PointsPerMm;

        double boxW = Math.Max(1, pageW - 2 * margin);
        double boxH = Math.Max(1, pageH - 2 * margin);

        double scale = Math.Min(boxW / pixelWidth, boxH / pixelHeight);
        double drawW = pixelWidth * scale;
        double drawH = pixelHeight * scale;

        return new PageGeometry(
            pageW,
            pageH,
            (pageW - drawW) / 2,
            (pageH - drawH) / 2,
            drawW,
            drawH);
    }
}
