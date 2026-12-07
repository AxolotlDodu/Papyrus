using Papyrus.Core.Layout;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Papyrus.Core.Compression;

/// <summary>
/// Per-page state across compression passes: the downscale ladder, a cache of encoded sizes,
/// and the currently prepared (rotated + resized) image. Not thread-safe; one instance per page.
/// </summary>
internal sealed class PageWork : IDisposable
{
    private const double LadderStep = 0.85;

    private readonly PageJob _job;
    private readonly CompressionSettings _settings;
    private readonly int[] _ladder;              // long side in px, largest first
    private readonly double _longSideInches;     // physical size of the image's long side on paper
    private readonly Dictionary<(int Step, int Quality), int> _sizeCache = new();

    private Image<Rgb24>? _prepared;
    private int _preparedStep = -1;

    public PageWork(PageJob job, CompressionSettings settings)
    {
        _job = job;
        _settings = settings;

        var (w, h) = job.Source.RotatedSize(job.Rotation);
        var geometry = PageGeometry.Compute(w, h, settings.Format, settings.MarginMm);
        _longSideInches = geometry.ImageLongSideInches;

        int sourceLong = Math.Max(w, h);
        int maxLong = Math.Max(1, Math.Min(sourceLong, (int)Math.Round(_longSideInches * settings.MaxDpi)));
        int minLong = Math.Max(1, Math.Min(maxLong, settings.MinLongSidePx));

        var ladder = new List<int> { maxLong };
        int current = maxLong;
        while (current * LadderStep > minLong)
        {
            current = (int)(current * LadderStep);
            ladder.Add(current);
        }
        if (ladder[^1] != minLong)
            ladder.Add(minLong);
        _ladder = ladder.ToArray();

        double shortOverLong = (double)Math.Min(w, h) / Math.Max(w, h);
        Weight = (double)maxLong * maxLong * shortOverLong; // pixel area at the useful resolution
    }

    /// <summary>Share of the budget this page should get, relative to the other pages.</summary>
    public double Weight { get; }

    /// <summary>
    /// Best page that fits in <paramref name="budget"/> bytes: the highest resolution that fits at
    /// <see cref="CompressionSettings.MinQuality"/>, then the highest quality at that resolution.
    /// If even the smallest resolution doesn't fit, quality goes down to <see cref="CompressionSettings.FloorQuality"/>.
    /// </summary>
    public EncodedPage Fit(long budget, CancellationToken ct)
    {
        int last = _ladder.Length - 1;
        int minQ = _settings.MinQuality;

        // Size decreases as the step index grows: binary search the first step that fits at minQ.
        int step;
        if (SizeAt(0, minQ) <= budget)
        {
            step = 0;
        }
        else if (SizeAt(last, minQ) > budget)
        {
            // Smallest resolution and still too big: trade quality instead.
            int q = FindQuality(last, _settings.FloorQuality, minQ, budget, ct) ?? _settings.FloorQuality;
            return Build(last, q);
        }
        else
        {
            int lo = 0, hi = last; // lo doesn't fit, hi fits
            while (hi - lo > 1)
            {
                ct.ThrowIfCancellationRequested();
                int mid = (lo + hi) / 2;
                if (SizeAt(mid, minQ) <= budget) hi = mid;
                else lo = mid;
            }
            step = hi;
        }

        int quality = FindQuality(step, minQ, _settings.MaxQuality, budget, ct) ?? minQ;
        return Build(step, quality);
    }

    /// <summary>Highest quality in [lo, hi] whose size fits, or null if even <paramref name="lo"/> doesn't.</summary>
    private int? FindQuality(int step, int lo, int hi, long budget, CancellationToken ct)
    {
        if (SizeAt(step, lo) > budget) return null;
        if (SizeAt(step, hi) <= budget) return hi;

        // Invariant: lo fits, hi does not.
        while (hi - lo > 1)
        {
            ct.ThrowIfCancellationRequested();
            int mid = (lo + hi) / 2;
            if (SizeAt(step, mid) <= budget) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    private int SizeAt(int step, int quality)
    {
        if (_sizeCache.TryGetValue((step, quality), out int size))
            return size;

        size = Encode(step, quality).Length;
        _sizeCache[(step, quality)] = size;
        return size;
    }

    private EncodedPage Build(int step, int quality)
    {
        var jpeg = Encode(step, quality);
        var image = Prepared(step);
        double dpi = Math.Max(image.Width, image.Height) / _longSideInches;

        return new EncodedPage(
            jpeg,
            image.Width,
            image.Height,
            quality,
            dpi,
            Saturated: step == 0 && quality >= _settings.MaxQuality,
            AtFloor: step == _ladder.Length - 1 && quality <= _settings.FloorQuality,
            LowResolution: dpi < _settings.WarnBelowDpi - 0.5,
            LowQuality: quality < _settings.MinQuality);
    }

    private byte[] Encode(int step, int quality) =>
        JpegPageEncoder.Encode(Prepared(step), quality, _settings.Grayscale);

    private Image<Rgb24> Prepared(int step)
    {
        if (_preparedStep == step && _prepared is not null)
            return _prepared;

        _prepared?.Dispose();
        _prepared = _job.Source.Render(_job.Rotation, _ladder[step]);
        _preparedStep = step;
        return _prepared;
    }

    public void Dispose()
    {
        _prepared?.Dispose();
        _prepared = null;
    }
}
