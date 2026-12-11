using FluentAssertions;
using Xunit;

using Pica.Viewer.Services;
using Pica.Viewer.Tests.TestDoubles;

namespace Pica.Viewer.Tests.Services;

public sealed class ClipboardImageCopyPolicyTests
{
    [Theory]
    [InlineData(true, null, null, true)]
    [InlineData(false, null, null, false)]
    [InlineData(false, true, null, true)]
    [InlineData(true, false, null, false)]
    [InlineData(false, null, true, true)]
    [InlineData(true, null, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, true, true)]
    public async Task GetModeAsync_WithConflictingSettings_AppliesHostBeforeRequestAndLocalState(
        bool localValue, bool? requestOverride, bool? hostValue, bool expected)
    {
        RecordingImageViewerStateService state = new(new ImageViewerState { AlwaysCopyPixels = localValue });
        IClipboardImageCopyOverride[] overrides = hostValue is { } value
            ? new IClipboardImageCopyOverride[] { new CopyOverride { AlwaysCopyPixels = value } }
            : Array.Empty<IClipboardImageCopyOverride>();
        ClipboardImageCopyPolicy policy = new(state, overrides);

        ClipboardImageCopyMode mode = await policy.GetModeAsync(requestOverride, CancellationToken.None);

        (mode == ClipboardImageCopyMode.Compatible).Should().Be(expected);
        (await state.LoadAsync(CancellationToken.None)).AlwaysCopyPixels.Should().Be(localValue);
        state.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task GetModeAsync_WhenHostSettingChanges_UsesNewValueWithoutRecreatingPolicy()
    {
        CopyOverride host = new() { AlwaysCopyPixels = true };
        ClipboardImageCopyPolicy policy = new(new RecordingImageViewerStateService(new ImageViewerState()),
            new IClipboardImageCopyOverride[] { host });

        ClipboardImageCopyMode first = await policy.GetModeAsync(null, CancellationToken.None);
        host.AlwaysCopyPixels = false;
        ClipboardImageCopyMode second = await policy.GetModeAsync(null, CancellationToken.None);

        first.Should().Be(ClipboardImageCopyMode.Compatible);
        second.Should().Be(ClipboardImageCopyMode.Legacy);
    }

    private sealed class CopyOverride : IClipboardImageCopyOverride
    {
        public bool AlwaysCopyPixels { get; set; }
    }
}
