namespace Pica.Viewer.Services;

internal static class WindowsDibHeader
{
    internal const int InfoSize = 40;
    internal const int V5Size = 124;
    internal const uint BitFieldsCompression = 3;
    internal const uint AlphaBitFieldsCompression = 6;
    internal const uint RedMask = 0x00FF0000;
    internal const uint GreenMask = 0x0000FF00;
    internal const uint BlueMask = 0x000000FF;
    internal const uint AlphaMask = 0xFF000000;
}
