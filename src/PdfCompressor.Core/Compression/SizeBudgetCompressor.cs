using PdfCompressor.Core.Pdf;

namespace PdfCompressor.Core.Compression;

/// <summary>
/// Builds a PDF from images so that the file stays under <see cref="CompressionSettings.TargetBytes"/>
/// while keeping as much quality as possible.
///
/// Pass 1 splits the budget by pixel area. Each later pass measures the real PDF overhead, then either
/// takes bytes from the pages that can still shrink (over target) or gives the slack to the pages that
/// can still grow (well under target).
/// </summary>
public sealed class SizeBudgetCompressor
{
    private const long InitialFixedOverhead = 1024;
    private const long InitialPerPageOverhead = 700;
    private const long MinPageBudget = 2048;

    public Task<CompressionResult> CompressAsync(
        IReadOnlyList<PageJob> jobs,
        CompressionSettings settings,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        if (jobs.Count == 0) throw new ArgumentException("At least one page is required.", nameof(jobs));
        settings.Validate();

        return Task.Run(() => Compress(jobs, settings, progress, ct), ct);
    }

    private static CompressionResult Compress(
        IReadOnlyList<PageJob> jobs, CompressionSettings s, IProgress<string>? progress, CancellationToken ct)
    {
        var work = jobs.Select(j => new PageWork(j, s)).ToArray();
        try
        {
            int n = work.Length;
            double totalWeight = work.Sum(w => w.Weight);

            long overhead = InitialFixedOverhead + InitialPerPageOverhead * n;
            long available = Math.Max(s.TargetBytes - overhead, MinPageBudget * n);
            var budgets = work.Select(w => Math.Max(MinPageBudget, (long)(available * w.Weight / totalWeight))).ToArray();

            CompressionResult? best = null;
            CompressionResult? last = null;
            var parallel = new ParallelOptions
            {
                CancellationToken = ct,
                MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1),
            };

            for (int pass = 1; pass <= s.MaxPasses; pass++)
            {
                progress?.Report($"Compression — passe {pass}/{s.MaxPasses}…");

                var encoded = new EncodedPage[n];
                Parallel.For(0, n, parallel, i => encoded[i] = work[i].Fit(budgets[i], ct));
                ct.ThrowIfCancellationRequested();

                var pdf = PdfBuilder.Build(encoded, s.Format, s.MarginMm);
                long jpegTotal = encoded.Sum(e => (long)e.Jpeg.Length);
                overhead = pdf.LongLength - jpegTotal;
                available = s.TargetBytes - overhead;

                last = new CompressionResult(pdf, encoded, s.TargetBytes, pass);
                if (last.TargetReached && (best is null || last.SizeBytes > best.SizeBytes))
                    best = last;

                if (!last.TargetReached)
                {
                    if (!Shrink(encoded, budgets, jpegTotal - available))
                        break; // every page is at its floor: target impossible above the readability limit
                }
                else
                {
                    if (last.SizeBytes >= s.TargetBytes * s.FillRatio)
                        break;
                    if (!Grow(encoded, work, budgets, available - jpegTotal))
                        break; // nothing left that more bytes would improve
                }
            }

            return best ?? last!;
        }
        finally
        {
            foreach (var w in work) w.Dispose();
        }
    }

    /// <summary>Removes <paramref name="excess"/> bytes from pages that can still shrink, in proportion to their size.</summary>
    private static bool Shrink(EncodedPage[] encoded, long[] budgets, long excess)
    {
        long shrinkable = 0;
        for (int i = 0; i < encoded.Length; i++)
            if (!encoded[i].AtFloor) shrinkable += encoded[i].Jpeg.Length;

        if (shrinkable == 0) return false;

        double cut = excess * 1.03; // small margin: quality steps are discrete
        for (int i = 0; i < encoded.Length; i++)
        {
            long size = encoded[i].Jpeg.Length;
            budgets[i] = encoded[i].AtFloor
                ? size
                : Math.Max(MinPageBudget, (long)(size - cut * size / shrinkable));
        }
        return true;
    }

    /// <summary>Gives <paramref name="slack"/> bytes to pages that can still grow, by weight.</summary>
    private static bool Grow(EncodedPage[] encoded, PageWork[] work, long[] budgets, long slack)
    {
        double growableWeight = 0;
        for (int i = 0; i < encoded.Length; i++)
            if (!encoded[i].Saturated) growableWeight += work[i].Weight;

        if (growableWeight == 0 || slack <= 0) return false;

        double share = slack * 0.97;
        for (int i = 0; i < encoded.Length; i++)
        {
            long size = encoded[i].Jpeg.Length;
            budgets[i] = encoded[i].Saturated ? size : size + (long)(share * work[i].Weight / growableWeight);
        }
        return true;
    }
}
