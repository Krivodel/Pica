using FluentAssertions;
using Xunit;

namespace Pica.Protocol.Tests;

public sealed class PicaProtocolStreamTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WriteRequestAsync_WithCopyPixelsOverride_PreservesExplicitHostChoice(bool? value)
    {
        PicaViewerRequest request = new(Array.Empty<PicaImageItem>(), Guid.Empty) { AlwaysCopyPixels = value };
        using MemoryStream stream = new();

        await PicaProtocolStream.WriteAsync(stream, request, CancellationToken.None);
        stream.Position = 0;
        PicaViewerRequest restored = await PicaProtocolStream.ReadAsync<PicaViewerRequest>(stream, CancellationToken.None);

        restored.AlwaysCopyPixels.Should().Be(value);
    }

    private static readonly Guid ItemId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public void Constructor_WithoutActionsOrPayload_UsesEmptyDefaults()
    {
        List<PicaImageItem> items = [];

        PicaViewerRequest request = new(items, ItemId);

        request.Actions.Should().BeEmpty();
        request.ActionPayloadDirectory.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteAsync_WithViewerRequest_RoundTripsMessage(bool isTemporary)
    {
        PicaViewerRequest request = new(
            new List<PicaImageItem>
            {
                new(
                    ItemId,
                    @"C:\Images\image.png",
                    "image.png",
                    @"C:\Images\Thumbnails\image.png")
                {
                    IsTemporary = isTemporary
                }
            },
            ItemId,
            new List<PicaActionDefinition>
            {
                new(
                    "sample.action",
                    "Действие",
                    "M0,0 L1,1",
                    0d,
                    PicaActionTargets.CurrentImage,
                    100)
            },
            @"C:\Temp\Pica");
        using MemoryStream stream = new();

        await PicaProtocolStream.WriteAsync(stream, request, CancellationToken.None);
        stream.Position = 0;
        PicaViewerRequest restoredRequest = await PicaProtocolStream
            .ReadAsync<PicaViewerRequest>(stream, CancellationToken.None);

        restoredRequest.Should().BeEquivalentTo(request);
    }

    [Fact]
    public async Task ReadAsync_WithoutOptionalViewerFields_UsesEmptyDefaults()
    {
        Dictionary<string, object> minimalRequest = [];
        minimalRequest["items"] = Array.Empty<PicaImageItem>();
        minimalRequest["selectedItemId"] = ItemId;
        using MemoryStream stream = new();
        await PicaProtocolStream.WriteAsync(
            stream,
            minimalRequest,
            CancellationToken.None);
        stream.Position = 0;

        PicaViewerRequest request = await PicaProtocolStream
            .ReadAsync<PicaViewerRequest>(
                stream,
                CancellationToken.None);

        request.Items.Should().BeEmpty();
        request.SelectedItemId.Should().Be(ItemId);
        request.Actions.Should().BeEmpty();
        request.ActionPayloadDirectory.Should().BeNull();
    }

    [Fact]
    public async Task ReadAsync_WithInvalidLength_ThrowsInvalidDataException()
    {
        byte[] invalidHeader = BitConverter.GetBytes(PicaProtocolConstants.MaximumMessageBytes + 1);
        using MemoryStream stream = new(invalidHeader);

        Func<Task> act = async () => await PicaProtocolStream
            .ReadAsync<PicaViewerRequest>(stream, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>();
    }
}
