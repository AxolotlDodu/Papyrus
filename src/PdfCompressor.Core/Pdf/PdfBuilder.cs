using PdfCompressor.Core.Compression;
using PdfCompressor.Core.Layout;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace PdfCompressor.Core.Pdf;

public static class PdfBuilder
{
    /// <summary>
    /// One page per image. PDFsharp embeds JPEG data unchanged (DCTDecode), so the PDF size is
    /// the sum of the JPEGs plus a small structural overhead.
    /// </summary>
    public static byte[] Build(IReadOnlyList<EncodedPage> pages, PageFormat format, double marginMm)
    {
        var streams = new List<MemoryStream>(pages.Count);
        try
        {
            using var document = new PdfDocument();
            document.Info.Creator = "PdfCompressor";
            document.Options.CompressContentStreams = true;

            foreach (var encoded in pages)
            {
                var geometry = PageGeometry.Compute(encoded.PixelWidth, encoded.PixelHeight, format, marginMm);

                var page = document.AddPage();
                page.Width = XUnit.FromPoint(geometry.PageWidthPt);
                page.Height = XUnit.FromPoint(geometry.PageHeightPt);

                // Keep the stream alive until Save, in case the image data is read lazily.
                var stream = new MemoryStream(encoded.Jpeg, writable: false);
                streams.Add(stream);

                using var gfx = XGraphics.FromPdfPage(page);
                using var image = XImage.FromStream(stream);
                gfx.DrawImage(image, geometry.ImageXPt, geometry.ImageYPt, geometry.ImageWidthPt, geometry.ImageHeightPt);
            }

            using var output = new MemoryStream();
            document.Save(output, closeStream: false);
            return output.ToArray();
        }
        finally
        {
            foreach (var s in streams) s.Dispose();
        }
    }
}
