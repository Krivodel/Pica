using FluentAssertions;
using Xunit;

using Pica.Viewer.Services;

namespace Pica.Viewer.Tests.Services;

public sealed class ClipboardCopyCoordinatorTests
{
    [Fact]
    public void PublishIfCurrent_WhenCanceledBeforeClearing_DoesNotChangeTheClipboard()
    {
        ClipboardCopyCoordinator coordinator = new(new ProcessClipboardCopySequence());
        using ClipboardCopyOperation oldCopy = coordinator.CreateOperation(CancellationToken.None);
        ClipboardCopyStamp? oldStamp = coordinator.GetActiveStamp();
        using ClipboardCopyOperation newCopy = coordinator.CreateOperation(CancellationToken.None);
        string clipboard = "new image";

        Action clearOld = () => coordinator.PublishIfCurrent(oldStamp, () => clipboard = string.Empty, oldCopy.Token);

        clearOld.Should().Throw<OperationCanceledException>();
        clipboard.Should().Be("new image");
    }

    [Fact]
    public void PublishIfCurrent_WhenAnotherProcessStartsCopying_DoesNotClearItsClipboard()
    {
        ProcessClipboardCopySequence sequence = new();
        ClipboardCopyCoordinator firstProcess = new(sequence);
        ClipboardCopyCoordinator secondProcess = new(sequence);
        using ClipboardCopyOperation oldCopy = firstProcess.CreateOperation(CancellationToken.None);
        ClipboardCopyStamp? oldStamp = firstProcess.GetActiveStamp();
        using ClipboardCopyOperation newCopy = secondProcess.CreateOperation(CancellationToken.None);
        string clipboard = "old image";
        secondProcess.PublishIfCurrent(secondProcess.GetActiveStamp(), () => clipboard = "new image", newCopy.Token);

        Action clearOld = () => firstProcess.PublishIfCurrent(oldStamp, () => clipboard = string.Empty, oldCopy.Token);

        clearOld.Should().Throw<OperationCanceledException>();
        clipboard.Should().Be("new image");
    }

    [Fact]
    public void CreateOperation_WhenNewCopyStarts_CancelsOnlyOlderCopies()
    {
        ClipboardCopyCoordinator coordinator = new(new ProcessClipboardCopySequence());
        using ClipboardCopyOperation first = coordinator.CreateOperation(CancellationToken.None);
        using ClipboardCopyOperation second = coordinator.CreateOperation(CancellationToken.None);

        first.Token.IsCancellationRequested.Should().BeTrue();
        second.Token.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public void Dispose_WhenOldWindowFinishes_DoesNotReleaseNewWindowOperation()
    {
        ClipboardCopyCoordinator coordinator = new(new ProcessClipboardCopySequence());
        ClipboardCopyOperation first = coordinator.CreateOperation(CancellationToken.None);
        using ClipboardCopyOperation second = coordinator.CreateOperation(CancellationToken.None);

        first.Dispose();
        using ClipboardCopyOperation third = coordinator.CreateOperation(CancellationToken.None);

        second.Token.IsCancellationRequested.Should().BeTrue();
        third.Token.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task CreateOperation_WhenOldPreparationCompletesAfterNewCopy_PreventsOldResultFromBeingPublished()
    {
        ClipboardCopyCoordinator coordinator = new(new ProcessClipboardCopySequence());
        TaskCompletionSource releaseOldCopy = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ClipboardCopyOperation oldCopy = coordinator.CreateOperation(CancellationToken.None);
        Task<(byte[]? Png, byte[]? Dib, byte[] DibV5)> oldPreparation = PrepareOldCopyAsync(
            releaseOldCopy.Task, oldCopy.Token);
        using ClipboardCopyOperation newCopy = coordinator.CreateOperation(CancellationToken.None);
        PreparedBitmapPixels image = new(new ImageDimensions(1, 1), 4, new byte[] { 10, 20, 30, 255 });

        (byte[]? png, _, _) = await WindowsPlatformClipboardImageWriter.PrepareContentAsync(
            image, ClipboardImageCopyMode.Compatible, newCopy.Token);
        releaseOldCopy.SetResult();
        Func<Task> finishOldCopy = async () => await oldPreparation;

        png.Should().NotBeNull();
        await finishOldCopy.Should().ThrowAsync<OperationCanceledException>();
        newCopy.Token.IsCancellationRequested.Should().BeFalse();
    }

    private static async Task<(byte[]? Png, byte[]? Dib, byte[] DibV5)> PrepareOldCopyAsync(
        Task release, CancellationToken ct)
    {
        await release;
        PreparedBitmapPixels image = new(new ImageDimensions(1, 1), 4, new byte[] { 40, 50, 60, 255 });
        return await WindowsPlatformClipboardImageWriter.PrepareContentAsync(
            image, ClipboardImageCopyMode.Compatible, ct);
    }
}
