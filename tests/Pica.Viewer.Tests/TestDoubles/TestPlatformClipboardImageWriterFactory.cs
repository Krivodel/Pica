using Pica.Viewer.Services;

namespace Pica.Viewer.Tests.TestDoubles;

internal sealed class TestPlatformClipboardImageWriterFactory : IPlatformClipboardImageWriterFactory
{
    internal IPlatformClipboardImageWriter? Writer { get; init; }

    public IPlatformClipboardImageWriter Create(
        AvaloniaClipboardDataWriter clipboardDataWriter,
        ViewerWindowPlatformContext platformContext,
        bool? alwaysCopyPixels)
    {
        return Writer ?? new PngPlatformClipboardImageWriter(clipboardDataWriter, PicaClipboardFormats.PngMime);
    }
}
