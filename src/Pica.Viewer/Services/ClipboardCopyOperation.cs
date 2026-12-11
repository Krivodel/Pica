namespace Pica.Viewer.Services;

internal sealed class ClipboardCopyOperation : IDisposable
{
    internal CancellationToken Token { get; }

    private readonly ClipboardCopyCoordinator _coordinator;
    private readonly CancellationTokenSource _cancellation;
    private bool _isDisposed;

    internal ClipboardCopyOperation(ClipboardCopyCoordinator coordinator, CancellationTokenSource cancellation)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _cancellation = cancellation ?? throw new ArgumentNullException(nameof(cancellation));
        Token = cancellation.Token;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _coordinator.CompleteOperation(_cancellation);
    }
}
