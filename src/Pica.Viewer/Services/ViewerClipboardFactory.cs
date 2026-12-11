using Microsoft.Extensions.Logging;

namespace Pica.Viewer.Services;

internal sealed class ViewerClipboardFactory
{
    private readonly ClipboardFlushCoordinator _flushCoordinator;
    private readonly ILogger<AvaloniaClipboardDataWriter> _dataWriterLogger;
    private readonly IClipboardImageReader _reader;
    private readonly IPlatformClipboardImageWriterFactory _platformWriterFactory;

    public ViewerClipboardFactory(
        ClipboardFlushCoordinator flushCoordinator,
        ILogger<AvaloniaClipboardDataWriter> dataWriterLogger,
        IClipboardImageReader reader,
        IPlatformClipboardImageWriterFactory platformWriterFactory)
    {
        _flushCoordinator = flushCoordinator
            ?? throw new ArgumentNullException(nameof(flushCoordinator));
        _dataWriterLogger = dataWriterLogger
            ?? throw new ArgumentNullException(nameof(dataWriterLogger));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _platformWriterFactory = platformWriterFactory ?? throw new ArgumentNullException(nameof(platformWriterFactory));
    }

    internal ViewerClipboardServices Create(
        ViewerWindowPlatformContext platformContext,
        bool? alwaysCopyPixels = null)
    {
        ArgumentNullException.ThrowIfNull(platformContext);
        AvaloniaClipboardDataWriter dataWriter = new(
            platformContext,
            _dataWriterLogger);
        IPlatformClipboardImageWriter platformWriter =
            _platformWriterFactory.Create(
                dataWriter,
                platformContext,
                alwaysCopyPixels);
        ClipboardImageWriter writer = new(
            dataWriter,
            platformWriter);
        IDisposable registration = _flushCoordinator.Register(dataWriter);

        return new ViewerClipboardServices(
            writer,
            dataWriter,
            registration,
            _reader);
    }
}
