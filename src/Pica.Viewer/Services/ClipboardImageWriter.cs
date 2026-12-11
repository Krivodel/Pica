using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Pica.Viewer.Services;

internal sealed class ClipboardImageWriter : IViewerClipboardWriter
{
    private readonly AvaloniaClipboardDataWriter _clipboardDataWriter;
    private readonly IPlatformClipboardImageWriter _platformImageWriter;

    public ClipboardImageWriter(
        AvaloniaClipboardDataWriter clipboardDataWriter,
        IPlatformClipboardImageWriter platformImageWriter)
    {
        _clipboardDataWriter = clipboardDataWriter
            ?? throw new ArgumentNullException(nameof(clipboardDataWriter));
        _platformImageWriter = platformImageWriter
            ?? throw new ArgumentNullException(nameof(platformImageWriter));
    }

    public async Task ClearAsync(CancellationToken ct)
    {
        await _platformImageWriter.ClearAsync(ct).ConfigureAwait(false);
    }

    public async Task FlushAsync(CancellationToken ct)
    {
        await _clipboardDataWriter
            .FlushAsync(ct)
            .ConfigureAwait(false);
    }

    async Task IViewerClipboardWriter.SetPreparedImageAsync(
        PreparedBitmapPixels image,
        CancellationToken ct)
    {
        await _platformImageWriter
            .SetImageAsync(image, ct)
            .ConfigureAwait(false);
    }

    async Task IViewerClipboardWriter.SetFileAsync(IStorageFile file, CancellationToken ct)
    {
        await _clipboardDataWriter
            .SetFileAsync(file, ct)
            .ConfigureAwait(false);
    }

    async Task IViewerClipboardWriter.SetFileWithImageAsync(
        IStorageFile file,
        Bitmap bitmap,
        CancellationToken ct)
    {
        await _platformImageWriter
            .SetFileWithImageAsync(file, bitmap, ct)
            .ConfigureAwait(false);
    }
}
