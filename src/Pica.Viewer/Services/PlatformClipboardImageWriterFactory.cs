namespace Pica.Viewer.Services;

internal sealed class PlatformClipboardImageWriterFactory : IPlatformClipboardImageWriterFactory
{
    private readonly ClipboardImagePreparer _imagePreparer;
    private readonly ClipboardImageCopyPolicy _copyPolicy;
    private readonly ClipboardCopyCoordinator _copyCoordinator;

    public PlatformClipboardImageWriterFactory(
        ClipboardImagePreparer imagePreparer,
        ClipboardImageCopyPolicy copyPolicy,
        ClipboardCopyCoordinator copyCoordinator)
    {
        _imagePreparer = imagePreparer ?? throw new ArgumentNullException(nameof(imagePreparer));
        _copyPolicy = copyPolicy ?? throw new ArgumentNullException(nameof(copyPolicy));
        _copyCoordinator = copyCoordinator ?? throw new ArgumentNullException(nameof(copyCoordinator));
    }

    public IPlatformClipboardImageWriter Create(
        AvaloniaClipboardDataWriter clipboardDataWriter,
        ViewerWindowPlatformContext platformContext,
        bool? alwaysCopyPixels)
    {
        ArgumentNullException.ThrowIfNull(clipboardDataWriter);
        ArgumentNullException.ThrowIfNull(platformContext);

        if (OperatingSystem.IsWindows())
        {
            return new WindowsPlatformClipboardImageWriter(
                clipboardDataWriter,
                _imagePreparer,
                platformContext,
                _copyPolicy,
                _copyCoordinator,
                alwaysCopyPixels);
        }

        string pngFormat = OperatingSystem.IsMacOS()
            ? PicaClipboardFormats.MacOsPng
            : PicaClipboardFormats.PngMime;

        return new PngPlatformClipboardImageWriter(clipboardDataWriter, pngFormat);
    }
}
