using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

using Pica.Viewer.Services;

namespace Pica.Viewer.Tests.TestDoubles;

internal sealed class RecordingViewerClipboardWriter : IViewerClipboardWriter, IPlatformClipboardImageWriter
{
    internal int ClearCount { get; private set; }
    internal int PreparedImageCount { get; private set; }
    internal int FileCount { get; private set; }
    internal int FileWithImageCount { get; private set; }
    internal PreparedBitmapPixels? LastPreparedImage { get; private set; }
    internal IStorageFile? LastFileWithImage { get; private set; }
    internal Func<CancellationToken, Task>? BeforePreparedWriteAsync { get; set; }
    internal Func<CancellationToken, Task>? BeforeClearAsync { get; set; }

    public async Task ClearAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (BeforeClearAsync is not null)
        {
            await BeforeClearAsync(ct);
        }

        ct.ThrowIfCancellationRequested();
        ClearCount++;
    }

    public async Task SetImageAsync(PreparedBitmapPixels image, CancellationToken ct)
    {
        await SetPreparedImageAsync(image, ct);
    }

    public Task FlushAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return Task.CompletedTask;
    }

    public Task SetImageAsync(
        Bitmap bitmap,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ct.ThrowIfCancellationRequested();

        return Task.CompletedTask;
    }

    public async Task SetPreparedImageAsync(
        PreparedBitmapPixels image,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        ct.ThrowIfCancellationRequested();
        PreparedImageCount++;
        LastPreparedImage = image;

        if (BeforePreparedWriteAsync is not null)
        {
            await BeforePreparedWriteAsync(ct);
        }
    }

    public Task SetFileAsync(
        IStorageFile file,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        ct.ThrowIfCancellationRequested();
        FileCount++;

        return Task.CompletedTask;
    }

    public Task SetFileWithImageAsync(
        IStorageFile file,
        Bitmap bitmap,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(bitmap);
        ct.ThrowIfCancellationRequested();
        FileWithImageCount++;
        LastFileWithImage = file;

        return Task.CompletedTask;
    }
}
