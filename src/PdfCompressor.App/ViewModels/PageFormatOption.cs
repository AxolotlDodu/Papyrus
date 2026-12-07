using PdfCompressor.Core.Layout;

namespace PdfCompressor.App.ViewModels;

public sealed record PageFormatOption(string Label, PageFormat Format)
{
    public static IReadOnlyList<PageFormatOption> All { get; } =
    [
        new("A4", PageFormat.A4),
        new("Letter", PageFormat.Letter),
        new("Taille de l'image", PageFormat.FitToImage),
    ];

    public override string ToString() => Label;
}
