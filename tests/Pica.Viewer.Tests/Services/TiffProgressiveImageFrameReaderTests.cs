using Avalonia;
using FluentAssertions;
using ImageMagick;
using Xunit;

using Pica.Tests.Common;
using Pica.Viewer.Services;
using Pica.Viewer.Tests.TestDoubles;

namespace Pica.Viewer.Tests.Services;

[Collection(AvaloniaHeadlessCollection.Name)]
public sealed class TiffProgressiveImageFrameReaderTests
{
    private static readonly SemaphoreSlim SessionLock = new(1, 1);

    [Fact]
    public async Task Decode_WithManyPages_DecodesRequestedNeighborsAndReleasesUnneededPages()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(SkiaViewerTestSession), SessionLock, async () =>
        {
            using MagickImageCollection source = new();

            for (int i = 0; i < 12; i++)
            {
                source.Add(new MagickImage(new MagickColor((byte)(i * 10), 30, 50, 77), (uint)(i + 2), 3));
            }

            using MemoryStream stream = new();
            source.Write(stream, MagickFormat.Tiff);
            stream.Position = 0;
            IMultiFrameImageDecoder decoder = MultiFrameImageDecoderTestFactory.Create();
            IImageDecoderResolver resolver = new ImageFormatRegistry();
            using DecodedImage image = decoder.Decode(stream, resolver.Resolve("layers.tiff"), CancellationToken.None);

            await DecodedImageTestWaiter.WaitForFrameAsync(image, 1);
            image.FrameCount.Should().Be(12);
            image.LoadedFrameCount.Should().Be(2);
            image.IsFrameAvailable(2).Should().BeFalse();
            image.SetPlaybackFrameIndex(8);
            await DecodedImageTestWaiter.WaitForFrameAsync(image, 8);
            await DecodedImageTestWaiter.WaitForFrameAsync(image, 7);
            await DecodedImageTestWaiter.WaitForFrameAsync(image, 9);
            image.LoadedFrameCount.Should().Be(3);
            image.IsFrameAvailable(0).Should().BeFalse();
            DecodedImageFrame page = image.GetFrame(8) ?? throw new InvalidOperationException("The selected page must exist.");
            page.Bitmap.PixelSize.Should().Be(new PixelSize(10, 3));
            PreparedBitmapPixels pixels = BitmapPixelReader.Read(page.Bitmap, CancellationToken.None);
            pixels.BgraPixels[3].Should().Be(77);
            image.SetPlaybackFrameIndex(0);
            await DecodedImageTestWaiter.WaitForFrameAsync(image, 0);
            image.GetFrame(0)?.Bitmap.PixelSize.Should().Be(new PixelSize(2, 3));
            image.CancelDecoding();
            (await image.DecodingCompletion).Should().BeNull();
        });
    }
}
