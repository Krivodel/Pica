using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;

namespace Pica.Viewer.Services;

[SupportedOSPlatform("windows")]
internal sealed class WindowsClipboardCopySequence : IClipboardCopySequence, IDisposable
{
    private const string SharedName = @"Local\Pica.ClipboardCopySequence";
    private const long Capacity = sizeof(long);
    private readonly Mutex _mutex;
    private readonly MemoryMappedFile _memory;
    private readonly MemoryMappedViewAccessor _view;

    public WindowsClipboardCopySequence()
        : this(SharedName)
    {
    }

    internal WindowsClipboardCopySequence(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _mutex = new Mutex(false, $"{name}.Lock");
        MemoryMappedFile? memory = null;
        MemoryMappedViewAccessor? view = null;

        try
        {
            memory = MemoryMappedFile.CreateOrOpen(name, Capacity, MemoryMappedFileAccess.ReadWrite);
            view = memory.CreateViewAccessor(0, Capacity, MemoryMappedFileAccess.ReadWrite);
            _memory = memory;
            _view = view;
        }
        finally
        {
            if (view is null)
            {
                memory?.Dispose();
                _mutex.Dispose();
            }
        }
    }

    public long Advance()
    {
        return WithLock(() =>
        {
            long version = checked(_view.ReadInt64(0) + 1);
            _view.Write(0, version);
            return version;
        });
    }

    public long Read()
    {
        return WithLock(() => _view.ReadInt64(0));
    }

    public void Dispose()
    {
        _view.Dispose();
        _memory.Dispose();
        _mutex.Dispose();
    }

    private T WithLock<T>(Func<T> operation)
    {
        bool acquired;

        try
        {
            acquired = _mutex.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        try
        {
            return operation();
        }
        finally
        {
            if (acquired)
            {
                _mutex.ReleaseMutex();
            }
        }
    }
}
