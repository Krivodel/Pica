namespace Pica.Viewer.Services;

internal interface IPlatformClipboardImageWriterFactory
{
    IPlatformClipboardImageWriter Create(
        AvaloniaClipboardDataWriter clipboardDataWriter,
        ViewerWindowPlatformContext platformContext,
        bool? alwaysCopyPixels);
}
