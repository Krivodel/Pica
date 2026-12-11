using Microsoft.Extensions.Logging.Abstractions;

using FluentAssertions;
using Xunit;

using Pica.Viewer.Services;
using Pica.Viewer.Tests.TestDoubles;

namespace Pica.Viewer.Tests.Services;

public sealed class ClipboardImageCopierTests
{
    [Fact]
    public async Task CopyFileAsync_WhileResolvingSource_ClearsBeforeLoadingOrEncoding()
    {
        RecordingViewerClipboardWriter writer = new();
        ClipboardImageCopier copier = CreateCopier(writer);
        RecordingClipboard clipboard = new();
        using RecordingStorageProvider storage = new();
        using CancellationTokenSource cancellation = new();
        TaskCompletionSource<string> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool resolutionStarted = false;

        Task copy = copier.CopyFileAsync(ct =>
        {
            resolutionStarted = true;
            writer.ClearCount.Should().Be(1);
            return source.Task.WaitAsync(ct);
        }, clipboard.Clipboard, storage.Provider, cancellation.Token);

        try
        {
            resolutionStarted.Should().BeTrue();
            copy.IsCompleted.Should().BeFalse();
            writer.ClearCount.Should().Be(1);
            writer.FileWithImageCount.Should().Be(0);
            writer.PreparedImageCount.Should().Be(0);
        }
        finally
        {
            cancellation.Cancel();
            Func<Task> finish = async () => await copy;
            await finish.Should().ThrowAsync<OperationCanceledException>();
        }
    }

    [Fact]
    public async Task CopyFileAsync_WhenClearingFails_DoesNotPrepareTheSource()
    {
        IOException error = new("Clipboard is unavailable.");
        RecordingViewerClipboardWriter writer = new()
        {
            BeforeClearAsync = _ => Task.FromException(error)
        };
        ClipboardImageCopier copier = CreateCopier(writer);
        RecordingClipboard clipboard = new();
        using RecordingStorageProvider storage = new();
        bool resolutionStarted = false;

        Func<Task> copy = () => copier.CopyFileAsync(_ =>
        {
            resolutionStarted = true;
            return Task.FromResult("unused.png");
        }, clipboard.Clipboard, storage.Provider, CancellationToken.None);

        await copy.Should().ThrowAsync<IOException>();
        resolutionStarted.Should().BeFalse();
        writer.FileWithImageCount.Should().Be(0);
    }

    private static ClipboardImageCopier CreateCopier(RecordingViewerClipboardWriter writer)
    {
        ViewerClipboardFactory factory = new(new ClipboardFlushCoordinator(),
            NullLogger<AvaloniaClipboardDataWriter>.Instance, new DelegateClipboardImageReader(),
            new TestPlatformClipboardImageWriterFactory { Writer = writer });

        return new ClipboardImageCopier(new ImageFormatRegistry(), factory, new AvaloniaViewerUiDispatcher(),
            new ClipboardCopyCoordinator(new ProcessClipboardCopySequence()));
    }
}
