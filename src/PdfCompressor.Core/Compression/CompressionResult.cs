namespace PdfCompressor.Core.Compression;

public sealed record CompressionResult(
    byte[] Pdf,
    IReadOnlyList<EncodedPage> Pages,
    long TargetBytes,
    int Passes)
{
    public long SizeBytes => Pdf.LongLength;

    public bool TargetReached => SizeBytes <= TargetBytes;
}
