using Avalonia.Platform;

namespace Pica.Viewer.Services;

internal sealed record PreparedClipboardImage(
    ImageDimensions Dimensions,
    int RowBytes,
    byte[] BgraPixels,
    byte[] PngContent,
    AlphaFormat AlphaFormat = AlphaFormat.Premul)
    : PreparedBitmapPixels(Dimensions, RowBytes, BgraPixels, AlphaFormat);
