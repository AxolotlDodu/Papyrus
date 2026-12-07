using System.Globalization;

namespace PdfCompressor.Core;

public static class SizeFormatter
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static string Format(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} o",
        < 1024 * 1024 => (bytes / 1024.0).ToString("0", Fr) + " Ko",
        < 1024L * 1024 * 1024 => (bytes / (1024.0 * 1024)).ToString("0.00", Fr) + " Mo",
        _ => (bytes / (1024.0 * 1024 * 1024)).ToString("0.00", Fr) + " Go",
    };
}
