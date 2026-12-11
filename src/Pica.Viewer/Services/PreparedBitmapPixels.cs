using Avalonia.Platform;

namespace Pica.Viewer.Services;

internal record PreparedBitmapPixels(
    ImageDimensions Dimensions,
    int RowBytes,
    byte[] BgraPixels,
    AlphaFormat AlphaFormat = AlphaFormat.Premul);
