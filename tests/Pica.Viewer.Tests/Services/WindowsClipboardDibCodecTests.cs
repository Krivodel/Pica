using System.Buffers.Binary;

using Microsoft.Extensions.Logging.Abstractions;

using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using FluentAssertions;
using SkiaSharp;
using Xunit;

using Pica.Protocol;
using Pica.Tests.Common;
using Pica.Viewer.Services;
using Pica.Viewer.Tests.TestDoubles;

namespace Pica.Viewer.Tests.Services;

[Collection(AvaloniaHeadlessCollection.Name)]
public sealed class WindowsClipboardDibCodecTests
{
    private static readonly SemaphoreSlim SessionLock = new(1, 1);

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<Application>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    [Fact]
    public async Task CreateBitmapFile_WithDibV5_PreservesDimensionsColorsAndTransparency()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(WindowsClipboardDibCodecTests), SessionLock, async () =>
        {
            byte[] pixels = BgraBitmapTestData.Pixels;
            pixels[0] = 0;
            pixels[1] = 0;
            pixels[2] = 255;
            pixels[3] = 128;
            PreparedBitmapPixels prepared = new(new ImageDimensions(2, 2), BgraBitmapTestData.RowBytes, pixels, AlphaFormat.Unpremul);
            byte[] dib = WindowsDibBuilder.BuildV5(prepared);
            byte[] bmp = WindowsClipboardDibCodec.CreateBitmapFile(dib);
            ImageFormatRegistry registry = new();
            FullResolutionImageLoader loader = new(registry, MultiFrameImageDecoderTestFactory.Create());

            using DecodedImageContent content = await loader.LoadAsync(bmp, "clipboard.bmp", CancellationToken.None);
            DecodedImage image = content.Groups[0].GetRequiredImage();
            Bitmap bitmap = image.GetFrame(0)?.Bitmap ?? throw new InvalidOperationException("The first frame is unavailable.");
            PreparedBitmapPixels decoded = BitmapPixelReader.ReadUnpremultiplied(bitmap, CancellationToken.None);

            bitmap.PixelSize.Should().Be(BgraBitmapTestData.PixelSize);
            decoded.BgraPixels[3].Should().Be(pixels[3]);
            decoded.BgraPixels.Skip(4).Should().Equal(pixels.Skip(4));

            for (int channel = 0; channel < 3; channel++)
            {
                ((int)decoded.BgraPixels[channel]).Should().BeInRange(pixels[channel] - 1, pixels[channel] + 1);
            }
            BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10, 4)).Should().Be(14 + WindowsDibHeader.V5Size);
        });
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void CreateBitmapFile_WithUncompressedV5_RespectsExplicitAlphaAndRowOrder(
        bool hasAlphaMask, bool hasRgbMasks, bool topDown)
    {
        const int Width = 3;
        const int Height = 2;
        const int BytesPerPixel = 4;
        byte[] pixels = new byte[]
        {
            0, 0, 255, 128, 0, 255, 0, 255, 255, 0, 0, 0,
            255, 0, 255, 255, 0, 255, 255, 128, 255, 255, 0, 255
        };
        PreparedBitmapPixels prepared = new(new ImageDimensions(Width, Height), Width * BytesPerPixel, pixels, AlphaFormat.Unpremul);
        byte[] dib = WindowsDibBuilder.BuildV5(prepared);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(16, 4), 0);

        if (!hasAlphaMask)
        {
            dib.AsSpan(52, 4).Clear();
        }

        if (!hasRgbMasks)
        {
            dib.AsSpan(40, 12).Clear();
        }

        if (topDown)
        {
            BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8, 4), -Height);
        }

        byte[] originalDib = dib.ToArray();

        byte[] bitmapFile = WindowsClipboardDibCodec.CreateBitmapFile(dib);
        using SKBitmap decoded = SKBitmap.Decode(bitmapFile)
            ?? throw new InvalidDataException("The clipboard DIB could not be decoded.");

        dib.Should().Equal(originalDib);
        decoded.Width.Should().Be(Width);
        decoded.Height.Should().Be(Height);

        for (int y = 0; y < Height; y++)
        {
            int sourceY = topDown ? Height - y - 1 : y;

            for (int x = 0; x < Width; x++)
            {
                int offset = (sourceY * Width + x) * BytesPerPixel;
                byte alpha = hasAlphaMask ? pixels[offset + 3] : byte.MaxValue;
                SKColor expected = alpha == 0
                    ? new SKColor(0, 0, 0, 0)
                    : new SKColor(pixels[offset + 2], pixels[offset + 1], pixels[offset], alpha);
                decoded.GetPixel(x, y).Should().Be(expected);
            }
        }
    }

    [Fact]
    public void CreateBitmapFile_WithIncompleteHeader_RejectsData()
    {
        Action decode = () => WindowsClipboardDibCodec.CreateBitmapFile(new byte[] { 1, 2, 3 });

        decode.Should().Throw<InvalidDataException>();
    }
}
