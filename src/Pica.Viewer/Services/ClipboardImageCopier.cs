using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Pica.Viewer.Services;

internal sealed class ClipboardImageCopier : IClipboardImageCopier
{
    private readonly IImageDecoderResolver _decoderResolver;
    private readonly ViewerClipboardFactory _clipboardFactory;
    private readonly IViewerUiDispatcher _uiDispatcher;
    private readonly ClipboardCopyCoordinator _copyCoordinator;

    public ClipboardImageCopier(
        IImageDecoderResolver decoderResolver,
        ViewerClipboardFactory clipboardFactory,
        IViewerUiDispatcher uiDispatcher,
        ClipboardCopyCoordinator copyCoordinator)
    {
        _decoderResolver = decoderResolver
            ?? throw new ArgumentNullException(nameof(decoderResolver));
        _clipboardFactory = clipboardFactory
            ?? throw new ArgumentNullException(nameof(clipboardFactory));
        _uiDispatcher = uiDispatcher
            ?? throw new ArgumentNullException(nameof(uiDispatcher));
        _copyCoordinator = copyCoordinator ?? throw new ArgumentNullException(nameof(copyCoordinator));
    }

    public async Task CopyFileAsync(
        string imagePath,
        IClipboard clipboard,
        IStorageProvider storageProvider,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        await CopyFileAsync(_ => Task.FromResult(imagePath), clipboard, storageProvider, ct).ConfigureAwait(false);
    }

    public async Task CopyFileAsync(
        Func<CancellationToken, Task<string>> resolveImagePathAsync,
        IClipboard clipboard,
        IStorageProvider storageProvider,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(resolveImagePathAsync);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(storageProvider);
        ct.ThrowIfCancellationRequested();

        using ClipboardCopyOperation operation = _copyCoordinator.CreateOperation(ct);
        ct = operation.Token;

        ViewerWindowPlatformContext platformContext = new(storageProvider, clipboard);
        using ViewerClipboardServices clipboardServices = _clipboardFactory.Create(
            platformContext);
        await clipboardServices.Writer.ClearAsync(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        string imagePath = await resolveImagePathAsync(ct).ConfigureAwait(false);
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        ct.ThrowIfCancellationRequested();
        using Bitmap bitmap = await LoadFileAsync(imagePath, ct).ConfigureAwait(false);

        IViewerFilePickerService filePickerService = new AvaloniaViewerFilePickerService(
            _uiDispatcher,
            platformContext);
        ViewerClipboardFileCopy fileCopy = new(
            filePickerService,
            clipboardServices.Writer);
        await fileCopy
            .CopyAsync(imagePath, bitmap, ct)
            .ConfigureAwait(false);
        await clipboardServices
            .FlushAsync(CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async Task<Bitmap> LoadFileAsync(
        string imagePath,
        CancellationToken ct)
    {
        ImageDecoderSelection decoderSelection = _decoderResolver.Resolve(imagePath);
        return await Task.Run(
            () => DecodeImage(imagePath, decoderSelection, ct),
            ct).ConfigureAwait(false);
    }

    private static Bitmap DecodeImage(
        string imagePath,
        ImageDecoderSelection decoderSelection,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using FileStream source = File.OpenRead(imagePath);

        return decoderSelection.Decoder.Decode(source, ct);
    }
}
