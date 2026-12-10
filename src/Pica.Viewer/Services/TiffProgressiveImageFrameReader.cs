using Avalonia.Media.Imaging;
using ImageMagick;

namespace Pica.Viewer.Services;

internal sealed class TiffProgressiveImageFrameReader : IProgressiveImageFrameReader
{
    public int FrameCount => FrameDurations.Count;
    public uint AnimationIterations => 0;
    public IReadOnlyList<TimeSpan> FrameDurations { get; }

    private readonly MemoryStream _source;

    internal TiffProgressiveImageFrameReader(Stream source, int frameCount, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(frameCount, 2);
        FrameDurations = Array.AsReadOnly(Enumerable.Repeat(TimeSpan.Zero, frameCount).ToArray());
        _source = ImageStreamBuffer.CopyToMemory(source, ct);
    }

    public DecodedImageFrame ReadFrame(int frameIndex, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frameIndex, FrameCount);
        ct.ThrowIfCancellationRequested();
        _source.Position = 0;
        MagickReadSettings settings = new()
        {
            Format = MagickFormat.Tiff,
            FrameIndex = checked((uint)frameIndex),
            FrameCount = 1
        };
        using MagickImage image = new(_source, settings);
        ct.ThrowIfCancellationRequested();
        image.AutoOrient();
        Bitmap bitmap = MagickImageDecoder.CreateBitmap(image, ct);

        return new DecodedImageFrame(bitmap, TimeSpan.Zero);
    }

    public void Dispose()
    {
        _source.Dispose();
    }
}
