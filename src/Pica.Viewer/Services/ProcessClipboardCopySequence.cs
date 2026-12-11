namespace Pica.Viewer.Services;

internal sealed class ProcessClipboardCopySequence : IClipboardCopySequence
{
    private long _version;

    public long Advance()
    {
        return Interlocked.Increment(ref _version);
    }

    public long Read()
    {
        return Interlocked.Read(ref _version);
    }
}
