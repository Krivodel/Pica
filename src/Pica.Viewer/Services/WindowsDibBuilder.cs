using System.Buffers.Binary;

using Avalonia.Platform;

namespace Pica.Viewer.Services;

internal static class WindowsDibBuilder
{
    internal const int HeaderSize = 40;
    internal const int V5HeaderSize = 124;

    private const int BytesPerPixel = 4;
    private const uint BitFieldsCompression = 3;
    private const uint RedMask = 0x00FF0000;
    private const uint GreenMask = 0x0000FF00;
    private const uint BlueMask = 0x000000FF;
    private const uint AlphaMask = 0xFF000000;
    private const uint SrgbColorSpace = 0x73524742;
    private const uint ImagesRenderingIntent = 4;

    public static byte[] Build(PreparedBitmapPixels image)
    {
        return Build(image, HeaderSize);
    }

    public static byte[] BuildV5(PreparedBitmapPixels image)
    {
        return Build(image, V5HeaderSize);
    }

    public static byte[] BuildLegacyV5(PreparedBitmapPixels image)
    {
        return Build(image, V5HeaderSize, ClipboardImageCopyMode.Legacy);
    }

    private static byte[] Build(PreparedBitmapPixels image, int headerSize,
        ClipboardImageCopyMode mode = ClipboardImageCopyMode.Compatible)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(image.BgraPixels);
        int width = image.Dimensions.Width;
        int height = image.Dimensions.Height;
        int rowBytes = checked(width * BytesPerPixel);

        if (width <= 0 || height <= 0 || image.RowBytes < rowBytes
            || image.BgraPixels.Length != checked(image.RowBytes * height))
        {
            throw new InvalidDataException(
                "The clipboard pixel buffer does not match its dimensions and row stride.");
        }

        int imageSize = checked(rowBytes * height);
        byte[] content = new byte[checked(headerSize + imageSize)];
        Span<byte> header = content.AsSpan(0, headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header[0..4], (uint)headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(
            header[4..8],
            image.Dimensions.Width);
        BinaryPrimitives.WriteInt32LittleEndian(
            header[8..12],
            mode == ClipboardImageCopyMode.Legacy ? -height : height);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..14], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..16], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..20], headerSize == V5HeaderSize ? BitFieldsCompression : 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..24], (uint)imageSize);

        if (headerSize == V5HeaderSize)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header[40..44], RedMask);
            BinaryPrimitives.WriteUInt32LittleEndian(header[44..48], GreenMask);
            BinaryPrimitives.WriteUInt32LittleEndian(header[48..52], BlueMask);
            BinaryPrimitives.WriteUInt32LittleEndian(header[52..56], AlphaMask);
            BinaryPrimitives.WriteUInt32LittleEndian(header[56..60], SrgbColorSpace);
            BinaryPrimitives.WriteUInt32LittleEndian(header[108..112], ImagesRenderingIntent);
        }

        for (int row = 0; row < height; row++)
        {
            ReadOnlySpan<byte> source = image.BgraPixels.AsSpan(row * image.RowBytes, rowBytes);
            int destinationRow = mode == ClipboardImageCopyMode.Legacy ? row : height - row - 1;
            Span<byte> destination = content.AsSpan(headerSize + destinationRow * rowBytes, rowBytes);
            CopyRow(source, destination, image.AlphaFormat,
                mode == ClipboardImageCopyMode.Legacy ? AlphaFormat.Premul : AlphaFormat.Unpremul);
        }

        return content;
    }

    private static void CopyRow(ReadOnlySpan<byte> source, Span<byte> destination,
        AlphaFormat alphaFormat, AlphaFormat destinationAlphaFormat)
    {
        source.CopyTo(destination);

        if (alphaFormat == destinationAlphaFormat)
        {
            return;
        }

        for (int offset = 0; offset < destination.Length; offset += BytesPerPixel)
        {
            if (alphaFormat == AlphaFormat.Opaque)
            {
                destination[offset + 3] = byte.MaxValue;
                continue;
            }

            int alpha = destination[offset + 3];

            if (alpha == 0 && destinationAlphaFormat == AlphaFormat.Premul)
            {
                destination.Slice(offset, 3).Clear();
            }

            if (alpha is > 0 and < byte.MaxValue)
            {
                for (int channel = 0; channel < 3; channel++)
                {
                    destination[offset + channel] = destinationAlphaFormat == AlphaFormat.Premul
                        ? (byte)((destination[offset + channel] * alpha + byte.MaxValue / 2) / byte.MaxValue)
                        : (byte)Math.Min(byte.MaxValue,
                            (destination[offset + channel] * byte.MaxValue + alpha / 2) / alpha);
                }
            }
        }
    }
}
