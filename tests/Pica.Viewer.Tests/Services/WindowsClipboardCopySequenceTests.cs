using FluentAssertions;
using Xunit;

using Pica.Viewer.Services;

namespace Pica.Viewer.Tests.Services;

public sealed class WindowsClipboardCopySequenceTests
{
    [Fact]
    public void Advance_WithIndependentInstances_InvalidatesTheOlderCopy()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string name = $@"Local\Pica.Tests.{Guid.NewGuid():N}";
        using WindowsClipboardCopySequence first = new(name);
        using WindowsClipboardCopySequence second = new(name);
        ClipboardCopyStamp oldCopy = new(first.Advance());
        ClipboardCopyStamp newCopy = new(second.Advance());

        long version = second.Read();

        oldCopy.CanReplace(version).Should().BeFalse();
        newCopy.CanReplace(version).Should().BeTrue();
        version.Should().Be(2);
    }

    [Fact]
    public async Task Advance_WithConcurrentInstances_AssignsUniqueIncreasingVersions()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        const int Operations = 128;
        string name = $@"Local\Pica.Tests.{Guid.NewGuid():N}";
        using WindowsClipboardCopySequence first = new(name);
        using WindowsClipboardCopySequence second = new(name);
        IClipboardCopySequence[] sequences = [first, second];
        Task<long>[] requests = Enumerable.Range(0, Operations)
            .Select(index => Task.Run(() => sequences[index % sequences.Length].Advance())).ToArray();

        long[] versions = await Task.WhenAll(requests);

        versions.Order().Should().Equal(Enumerable.Range(1, Operations).Select(value => (long)value));
        first.Read().Should().Be(Operations);
        second.Read().Should().Be(Operations);
    }
}
