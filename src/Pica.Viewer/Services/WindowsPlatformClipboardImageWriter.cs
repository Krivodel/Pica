using System.Buffers.Binary;

using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Pica.Viewer.Services;

internal sealed class WindowsPlatformClipboardImageWriter : IPlatformClipboardImageWriter
{
    private const uint CopyDropEffect = 1;
    private const string PreferredDropEffectClipboardFormat = "Preferred DropEffect";

    private readonly AvaloniaClipboardDataWriter _clipboardDataWriter;
    private readonly ClipboardImagePreparer _imagePreparer;
    private readonly ViewerWindowPlatformContext _platformContext;
    private readonly ClipboardImageCopyPolicy _copyPolicy;
    private readonly bool? _alwaysCopyPixels;
    private readonly ClipboardCopyCoordinator _copyCoordinator;

    public WindowsPlatformClipboardImageWriter(
        AvaloniaClipboardDataWriter clipboardDataWriter,
        ClipboardImagePreparer imagePreparer,
        ViewerWindowPlatformContext platformContext,
        ClipboardImageCopyPolicy copyPolicy,
        ClipboardCopyCoordinator copyCoordinator,
        bool? alwaysCopyPixels)
    {
        _clipboardDataWriter = clipboardDataWriter
            ?? throw new ArgumentNullException(nameof(clipboardDataWriter));
        _imagePreparer = imagePreparer
            ?? throw new ArgumentNullException(nameof(imagePreparer));
        _platformContext = platformContext ?? throw new ArgumentNullException(nameof(platformContext));
        _copyPolicy = copyPolicy ?? throw new ArgumentNullException(nameof(copyPolicy));
        _copyCoordinator = copyCoordinator ?? throw new ArgumentNullException(nameof(copyCoordinator));
        _alwaysCopyPixels = alwaysCopyPixels;
    }

    public async Task ClearAsync(CancellationToken ct)
    {
        ClipboardCopyStamp? stamp = _copyCoordinator.GetActiveStamp();
        await WriteClipboardAsync(null, stamp, ct).ConfigureAwait(false);
    }

    public async Task SetImageAsync(PreparedBitmapPixels image, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        ClipboardImageCopyMode mode = await _copyPolicy.GetModeAsync(_alwaysCopyPixels, ct).ConfigureAwait(false);
        ClipboardCopyStamp? stamp = _copyCoordinator.GetActiveStamp();
        await WriteImageAsync(image, null, mode, stamp, ct).ConfigureAwait(false);
    }

    public async Task SetFileWithImageAsync(
        IStorageFile file,
        Bitmap bitmap,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(bitmap);

        string? filePath = file.TryGetLocalPath();

        if (string.IsNullOrWhiteSpace(filePath))
        {
            await _clipboardDataWriter.SetFileAsync(file, ct).ConfigureAwait(false);
            return;
        }

        ClipboardImageCopyMode mode = await _copyPolicy.GetModeAsync(_alwaysCopyPixels, ct).ConfigureAwait(false);
        ClipboardCopyStamp? stamp = _copyCoordinator.GetActiveStamp();
        PreparedBitmapPixels preparedBitmap = await _imagePreparer
            .PrepareBitmapAsync(bitmap, mode, ct)
            .ConfigureAwait(false);
        await WriteImageAsync(preparedBitmap, filePath, mode, stamp, ct).ConfigureAwait(false);
    }

    internal static async Task<(byte[]? Png, byte[]? Dib, byte[] DibV5)> PrepareContentAsync(
        PreparedBitmapPixels image, ClipboardImageCopyMode mode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (mode == ClipboardImageCopyMode.Legacy)
        {
            byte[] legacyDib = await Task.Run(() => WindowsDibBuilder.BuildLegacyV5(image), ct).ConfigureAwait(false);
            return (image is PreparedClipboardImage encodedImage ? encodedImage.PngContent : null, null, legacyDib);
        }

        byte[] pngContent = await PngImageEncoder.EncodePixelsAsync(image, ct).ConfigureAwait(false);
        (byte[] dibContent, byte[] dibV5Content) = await Task.Run(
            () => (WindowsDibBuilder.Build(image), WindowsDibBuilder.BuildV5(image)), ct).ConfigureAwait(false);
        return (pngContent, dibContent, dibV5Content);
    }

    private static byte[] CreatePreferredDropEffect()
    {
        byte[] content = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(content, CopyDropEffect);

        return content;
    }

    private async Task WriteImageAsync(PreparedBitmapPixels image, string? filePath,
        ClipboardImageCopyMode mode, ClipboardCopyStamp? stamp, CancellationToken ct)
    {
        (byte[]? pngContent, byte[]? dibContent, byte[] dibV5Content) =
            await PrepareContentAsync(image, mode, ct).ConfigureAwait(false);

        await WriteClipboardAsync(
            () =>
            {
                if (mode == ClipboardImageCopyMode.Legacy)
                {
                    WindowsClipboardAccess.SetBytes(WindowsClipboardAccess.DibV5Format, dibV5Content);
                }

                if (pngContent is not null)
                {
                    WindowsClipboardAccess.SetBytes(
                        WindowsClipboardAccess.RegisterFormat(PicaClipboardFormats.WindowsPng), pngContent);
                    WindowsClipboardAccess.SetBytes(
                        WindowsClipboardAccess.RegisterFormat(PicaClipboardFormats.PngMime), pngContent);
                }

                if (dibContent is not null)
                {
                    WindowsClipboardAccess.SetBytes(WindowsClipboardAccess.DibFormat, dibContent);
                    WindowsClipboardAccess.SetBytes(WindowsClipboardAccess.DibV5Format, dibV5Content);
                }

                if (filePath is not null)
                {
                    WindowsClipboardAccess.SetBytes(WindowsClipboardAccess.FileDropFormat, WindowsDropFilesBuilder.Build(filePath));
                    WindowsClipboardAccess.SetBytes(
                        WindowsClipboardAccess.RegisterFormat(PreferredDropEffectClipboardFormat), CreatePreferredDropEffect());
                }
            },
            stamp, ct).ConfigureAwait(false);
    }

    private async Task WriteClipboardAsync(
        Action? writeContent,
        ClipboardCopyStamp? stamp,
        CancellationToken ct)
    {
        await _clipboardDataWriter.ReleasePendingDataAsync(ct).ConfigureAwait(false);
        nint owner = await _platformContext.GetWindowHandleAsync(ct).ConfigureAwait(false);

        await Task.Run(
            () => WindowsClipboardAccess.UseAsync(
                owner,
                () =>
                {
                    _copyCoordinator.PublishIfCurrent(stamp, () =>
                    {
                        WindowsClipboardAccess.Clear();
                        writeContent?.Invoke();
                    }, ct);
                }, ct),
            ct).ConfigureAwait(false);
    }
}
