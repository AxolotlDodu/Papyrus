using System.Runtime.InteropServices;
using Papyrus.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using static Papyrus.Core.Pdf.PdfiumNative;

namespace Papyrus.Core.Pdf;

/// <summary>
/// Opens an existing PDF and renders each page to an image, so imported pages go through the
/// same compression as photos/scans and can be reordered, rotated or removed one by one.
/// Text in imported pages becomes part of the image (no longer selectable).
/// </summary>
public sealed class PdfRasterizer : IDisposable
{
    /// <summary>
    /// 200 DPI: sharp text on screen and in print, while keeping memory reasonable
    /// (an A4 page ≈ 1654 × 2339 px ≈ 12 MB in memory).
    /// </summary>
    public const int DefaultDpi = 200;

    // PDFium is not thread-safe: one global lock for every native call.
    private static readonly object Gate = new();
    private static bool _initialized;

    private readonly string _path;
    private IntPtr _buffer;     // PDF bytes; PDFium reads them lazily, so they live as long as the document
    private IntPtr _document;

    private PdfRasterizer(string path, IntPtr buffer, IntPtr document, int pageCount)
    {
        _path = path;
        _buffer = buffer;
        _document = document;
        PageCount = pageCount;
    }

    public int PageCount { get; }

    public static bool IsPdf(string path) =>
        string.Equals(System.IO.Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);

    public static PdfRasterizer Open(string path)
    {
        // Loaded from memory: avoids any issue with non-ASCII characters in the file path.
        byte[] bytes = File.ReadAllBytes(path);
        IntPtr buffer = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, buffer, bytes.Length);

        lock (Gate)
        {
            if (!_initialized)
            {
                FPDF_InitLibrary();
                _initialized = true;
            }

            IntPtr document = FPDF_LoadMemDocument(buffer, bytes.Length, null);
            if (document == IntPtr.Zero)
            {
                uint error = FPDF_GetLastError();
                Marshal.FreeHGlobal(buffer);
                throw new InvalidDataException(Describe(error));
            }

            return new PdfRasterizer(path, buffer, document, FPDF_GetPageCount(document));
        }
    }

    /// <summary>Renders one page (0-based) on a white background.</summary>
    public SourceImage RenderPage(int index, int dpi = DefaultDpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, PageCount);

        Image<Rgb24> image;
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(_document == IntPtr.Zero, this);
            image = RenderLocked(index, dpi);
        }

        string label = $"{System.IO.Path.GetFileName(_path)} · p. {index + 1}/{PageCount}";
        return SourceImage.FromPixels(_path, label, image);
    }

    private Image<Rgb24> RenderLocked(int index, int dpi)
    {
        IntPtr page = FPDF_LoadPage(_document, index);
        if (page == IntPtr.Zero)
            throw new InvalidDataException($"Page {index + 1} illisible.");

        IntPtr bitmap = IntPtr.Zero;
        try
        {
            double widthPt = FPDF_GetPageWidthF(page);
            double heightPt = FPDF_GetPageHeightF(page);
            double scale = Math.Min(dpi / 72.0, SourceImage.DefaultMaxLongSide / Math.Max(widthPt, heightPt));
            int width = Math.Max(1, (int)Math.Round(widthPt * scale));
            int height = Math.Max(1, (int)Math.Round(heightPt * scale));

            bitmap = FPDFBitmap_Create(width, height, 0);
            if (bitmap == IntPtr.Zero)
                throw new InsufficientMemoryException($"Mémoire insuffisante pour la page {index + 1}.");

            FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF); // white paper
            FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, FPDF_ANNOT);

            IntPtr buffer = FPDFBitmap_GetBuffer(bitmap);
            int stride = FPDFBitmap_GetStride(bitmap);
            var row = new byte[stride];

            var image = new Image<Rgb24>(width, height);
            image.ProcessPixelRows(accessor =>
            {
                for (int y = 0; y < accessor.Height; y++)
                {
                    Marshal.Copy(buffer + y * stride, row, 0, stride);
                    var pixels = accessor.GetRowSpan(y);
                    for (int x = 0; x < pixels.Length; x++)
                    {
                        int i = x * 4; // BGRx
                        pixels[x] = new Rgb24(row[i + 2], row[i + 1], row[i]);
                    }
                }
            });
            return image;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) FPDFBitmap_Destroy(bitmap);
            FPDF_ClosePage(page);
        }
    }

    private static string Describe(uint error) => error switch
    {
        FPDF_ERR_FILE => "Fichier PDF introuvable ou illisible.",
        FPDF_ERR_FORMAT => "Fichier PDF corrompu ou format non reconnu.",
        FPDF_ERR_PASSWORD => "PDF protégé par un mot de passe.",
        FPDF_ERR_SECURITY => "PDF protégé (schéma de sécurité non supporté).",
        FPDF_ERR_PAGE => "Page PDF introuvable ou corrompue.",
        _ => $"Impossible d'ouvrir le PDF (erreur PDFium {error}).",
    };

    public void Dispose()
    {
        lock (Gate)
        {
            if (_document != IntPtr.Zero)
            {
                FPDF_CloseDocument(_document);
                _document = IntPtr.Zero;
            }
        }

        if (_buffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
    }
}
