namespace Pica.Viewer.Services;

internal sealed class ClipboardCopyCoordinator
{
    private readonly object _sync = new();
    private readonly IClipboardCopySequence _sequence;
    private CancellationTokenSource? _activeCopy;
    private ClipboardCopyStamp? _activeStamp;

    public ClipboardCopyCoordinator(IClipboardCopySequence sequence)
    {
        _sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));
    }

    internal ClipboardCopyOperation CreateOperation(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bool isRegistered = false;

        try
        {
            lock (_sync)
            {
                ClipboardCopyStamp stamp = new(_sequence.Advance());
                _activeCopy?.Cancel();
                _activeCopy = cancellation;
                _activeStamp = stamp;
                isRegistered = true;
            }
        }
        finally
        {
            if (!isRegistered)
            {
                cancellation.Dispose();
            }
        }

        return new ClipboardCopyOperation(this, cancellation);
    }

    internal void CompleteOperation(CancellationTokenSource cancellation)
    {
        lock (_sync)
        {
            if (ReferenceEquals(_activeCopy, cancellation))
            {
                _activeCopy = null;
                _activeStamp = null;
            }

            cancellation.Dispose();
        }
    }

    internal ClipboardCopyStamp? GetActiveStamp()
    {
        lock (_sync)
        {
            return _activeStamp;
        }
    }

    internal void PublishIfCurrent(ClipboardCopyStamp? stamp, Action publish, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(publish);
        ct.ThrowIfCancellationRequested();

        if (stamp is { } copyStamp && !CanPublish(copyStamp))
        {
            CancelIfCurrent(copyStamp);
            ct.ThrowIfCancellationRequested();
            return;
        }

        publish();
    }

    internal bool CanPublish(ClipboardCopyStamp stamp)
    {
        return stamp.CanReplace(_sequence.Read());
    }

    private void CancelIfCurrent(ClipboardCopyStamp stamp)
    {
        lock (_sync)
        {
            if (_activeStamp == stamp)
            {
                _activeCopy?.Cancel();
            }
        }
    }

}
