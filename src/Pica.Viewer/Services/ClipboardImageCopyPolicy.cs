namespace Pica.Viewer.Services;

internal sealed class ClipboardImageCopyPolicy
{
    private readonly IImageViewerStateService _stateService;
    private readonly IClipboardImageCopyOverride? _hostOverride;

    public ClipboardImageCopyPolicy(
        IImageViewerStateService stateService,
        IEnumerable<IClipboardImageCopyOverride> hostOverrides)
    {
        _stateService = stateService ?? throw new ArgumentNullException(nameof(stateService));
        ArgumentNullException.ThrowIfNull(hostOverrides);
        _hostOverride = hostOverrides.SingleOrDefault();
    }

    internal async Task<ClipboardImageCopyMode> GetModeAsync(bool? requestOverride, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        bool? alwaysCopyPixels = _hostOverride?.AlwaysCopyPixels ?? requestOverride;

        if (alwaysCopyPixels is null)
        {
            ImageViewerState state = await _stateService.LoadAsync(ct).ConfigureAwait(false);
            alwaysCopyPixels = state.AlwaysCopyPixels;
        }

        return alwaysCopyPixels.Value ? ClipboardImageCopyMode.Compatible : ClipboardImageCopyMode.Legacy;
    }
}
