using PdfCompressor.Core.Imaging;

namespace PdfCompressor.Core.Compression;

/// <summary>One page to compress: a source image plus the user's rotation (0/90/180/270).</summary>
public sealed record PageJob(SourceImage Source, int Rotation);
