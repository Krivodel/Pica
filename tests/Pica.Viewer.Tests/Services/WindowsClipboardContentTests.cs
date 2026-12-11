using System.Buffers.Binary;
using System.Text;

using Avalonia.Platform;
using FluentAssertions;
using SkiaSharp;
using Xunit;

using Pica.Viewer.Services;

namespace Pica.Viewer.Tests.Services;

public sealed class WindowsClipboardContentTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task PrepareContentAsync_WithCopyMode_PreservesTheCorrespondingClipboardRepresentations(
        bool alwaysCopyPixels, bool alreadyEncoded)
    {
        ClipboardImageCopyMode mode = alwaysCopyPixels ? ClipboardImageCopyMode.Compatible : ClipboardImageCopyMode.Legacy;
        PreparedBitmapPixels image = new(new ImageDimensions(1, 2), 4,
            new byte[] { 20, 40, 60, 128, 10, 20, 30, 255 }, AlphaFormat.Premul);
        byte[] cachedPng = PngImageEncoder.EncodePixels(image, CancellationToken.None);

        if (alreadyEncoded)
        {
            image = new PreparedClipboardImage(image.Dimensions, image.RowBytes, image.BgraPixels, cachedPng);
        }

        (byte[]? png, byte[]? dib, byte[] v5) = await WindowsPlatformClipboardImageWriter.PrepareContentAsync(
            image, mode, CancellationToken.None);

        BinaryPrimitives.ReadInt32LittleEndian(v5.AsSpan(8, 4))
            .Should().Be(mode == ClipboardImageCopyMode.Legacy ? -2 : 2);

        if (mode == ClipboardImageCopyMode.Legacy)
        {
            dib.Should().BeNull();
            v5.AsSpan(WindowsDibBuilder.V5HeaderSize).ToArray().Should().Equal(image.BgraPixels);

            if (alreadyEncoded)
            {
                png.Should().BeSameAs(cachedPng);
            }
            else
            {
                png.Should().BeNull();
            }
        }
        else
        {
            png.Should().NotBeNull();
            dib.Should().NotBeNull();
        }
    }

    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(false, 7, 0)]
    [InlineData(false, 17, 8)]
    [InlineData(true, 1, 0)]
    [InlineData(true, 7, 8)]
    [InlineData(true, 257, 16)]
    public void Build_WithOddWidthAndPaddedSourceRows_PreservesEveryPixelThroughAnIndependentDecoder(bool useV5, int width, int padding)
    {
        const int Height = 5;
        const int BytesPerPixel = 4;
        int rowBytes = width * BytesPerPixel + padding;
        byte[] source = Enumerable.Repeat((byte)237, rowBytes * Height).ToArray();

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int offset = y * rowBytes + x * BytesPerPixel;
                source[offset] = (byte)(30 + x / 256);
                source[offset + 1] = (byte)y;
                source[offset + 2] = (byte)(x % 256);
                source[offset + 3] = byte.MaxValue;
            }
        }

        PreparedBitmapPixels bitmap = new(new ImageDimensions(width, Height), rowBytes, source, AlphaFormat.Unpremul);

        byte[] dib = useV5 ? WindowsDibBuilder.BuildV5(bitmap) : WindowsDibBuilder.Build(bitmap);
        using SKBitmap decoded = SKBitmap.Decode(WindowsClipboardDibCodec.CreateBitmapFile(dib))
            ?? throw new InvalidDataException("The clipboard DIB could not be decoded.");

        BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(8, 4)).Should().Be(Height);
        BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(20, 4)).Should().Be(width * Height * BytesPerPixel);
        BinaryPrimitives.ReadUInt32LittleEndian(dib.AsSpan(16, 4)).Should().Be(useV5 ? 3u : 0u);
        decoded.Width.Should().Be(width);
        decoded.Height.Should().Be(Height);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                decoded.GetPixel(x, y).Should().Be(new SKColor((byte)(x % 256), (byte)y, (byte)(30 + x / 256)));
            }
        }
    }

    [Theory]
    [InlineData(AlphaFormat.Unpremul, 40, 80, 120)]
    [InlineData(AlphaFormat.Premul, 20, 40, 60)]
    public void Build_WithTranslucentPixels_PreservesTheSameColorAndAlphaInEveryRepresentation(
        AlphaFormat alphaFormat, byte blue, byte green, byte red)
    {
        PreparedBitmapPixels bitmap = new(new ImageDimensions(1, 1), 4, new byte[] { blue, green, red, 128 }, alphaFormat);

        byte[] dib = WindowsDibBuilder.Build(bitmap);
        byte[] dibV5 = WindowsDibBuilder.BuildV5(bitmap);
        byte[] png = PngImageEncoder.EncodePixels(bitmap, CancellationToken.None);
        using SKBitmap decodedDib = SKBitmap.Decode(WindowsClipboardDibCodec.CreateBitmapFile(dibV5))
            ?? throw new InvalidDataException("The clipboard DIB could not be decoded.");
        using SKBitmap decodedPng = SKBitmap.Decode(png)
            ?? throw new InvalidDataException("The clipboard PNG could not be decoded.");

        dib.AsSpan(WindowsDibBuilder.HeaderSize).ToArray().Should().Equal(40, 80, 120, 128);
        decodedDib.GetPixel(0, 0).Should().Be(decodedPng.GetPixel(0, 0));
        decodedPng.GetPixel(0, 0).Alpha.Should().Be(128);
        ((int)decodedPng.GetPixel(0, 0).Red).Should().BeInRange(119, 121);
        ((int)decodedPng.GetPixel(0, 0).Green).Should().BeInRange(79, 81);
        ((int)decodedPng.GetPixel(0, 0).Blue).Should().BeInRange(39, 41);
    }

    [Fact]
    public void Build_WithAnInvalidSourceStride_RejectsTheBuffer()
    {
        PreparedBitmapPixels bitmap = new(new ImageDimensions(3, 2), 8, new byte[16]);

        Action build = () => WindowsDibBuilder.Build(bitmap);

        build.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void BuildV5_WithPreparedBitmap_CreatesBottomUpDibV5WithExactPixels()
    {
        byte[] pixels = BgraBitmapTestData.Pixels;
        PreparedBitmapPixels bitmap = new(
            new ImageDimensions(
                BgraBitmapTestData.Width,
                BgraBitmapTestData.Height),
            BgraBitmapTestData.RowBytes,
            pixels);

        byte[] content = WindowsDibBuilder.BuildV5(bitmap);

        BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(0, 4))
            .Should().Be(WindowsDibBuilder.V5HeaderSize);
        BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(4, 4))
            .Should().Be(BgraBitmapTestData.Width);
        BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(8, 4))
            .Should().Be(BgraBitmapTestData.Height);
        BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(14, 2)).Should().Be(32);
        content.AsSpan(WindowsDibBuilder.V5HeaderSize, BgraBitmapTestData.RowBytes).ToArray()
            .Should().Equal(pixels.Skip(BgraBitmapTestData.RowBytes));
        content.AsSpan(WindowsDibBuilder.V5HeaderSize + BgraBitmapTestData.RowBytes).ToArray()
            .Should().Equal(pixels.Take(BgraBitmapTestData.RowBytes));
    }

    [Fact]
    public void Build_WithFilePath_CreatesUnicodeFileDropContent()
    {
        string filePath = Path.Combine(
            Path.GetTempPath(),
            "pica-tests",
            "clipboard-photo.jpg");
        string expectedPath = Path.GetFullPath(filePath);

        byte[] content = WindowsDropFilesBuilder.Build(filePath);

        BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(0, 4))
            .Should().Be(WindowsDropFilesBuilder.HeaderSize);
        BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(16, 4)).Should().Be(1);
        Encoding.Unicode.GetString(content, WindowsDropFilesBuilder.HeaderSize,
                content.Length - WindowsDropFilesBuilder.HeaderSize)
            .Should().Be(expectedPath + "\0\0");
    }
}
