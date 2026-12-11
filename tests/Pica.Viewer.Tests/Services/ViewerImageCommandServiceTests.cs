using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;
using FluentAssertions;
using Xunit;

using Pica.Protocol;
using Pica.Tests.Common;
using Pica.Viewer.Services;
using Pica.Viewer.Tests.TestDoubles;

namespace Pica.Viewer.Tests.Services;

[Collection(AvaloniaHeadlessCollection.Name)]
public sealed class ViewerImageCommandServiceTests
{
    private const int TestTimeoutSeconds = 10;

    private static readonly SemaphoreSlim SessionLock = new(1, 1);

    [Fact]
    public async Task CopyCurrentAsync_WhileWaitingForFullResolution_ClearsTheClipboardBeforePreparation()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
        {
            using ViewerImageCommandTestContext context = await CreateNavigationContextAsync();
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Readiness.WaitOperation = ct => release.Task.WaitAsync(ct);

            Task copy = context.CommandService.CopyCurrentAsync(CancellationToken.None);

            try
            {
                context.ClipboardWriter.ClearCount.Should().Be(1);
                context.ClipboardWriter.PreparedImageCount.Should().Be(0);
                context.ClipboardWriter.FileWithImageCount.Should().Be(0);
                copy.IsCompleted.Should().BeFalse();
            }
            finally
            {
                release.TrySetResult();
                await copy;
            }
        });
    }

    [Theory]
    [InlineData("Channel")]
    [InlineData("Frame")]
    [InlineData("Image")]
    public async Task CopyCurrentAsync_WhenSourceChangesDuringClipboardClearing_DoesNotCopyTheReplacement(string navigation)
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
        {
            using ViewerImageCommandTestContext context = await CreateNavigationContextAsync();
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            context.ClipboardWriter.BeforeClearAsync = ct => release.Task.WaitAsync(ct);

            Task copy = context.CommandService.CopyCurrentAsync(CancellationToken.None);

            try
            {
                Navigate(context, navigation);
            }
            finally
            {
                release.TrySetResult();
                await copy;
            }

            context.ClipboardWriter.ClearCount.Should().Be(1);
            context.ClipboardWriter.PreparedImageCount.Should().Be(0);
            context.ClipboardWriter.FileWithImageCount.Should().Be(0);
        });
    }

    [Theory]
    [InlineData("Channel")]
    [InlineData("Frame")]
    [InlineData("Image")]
    public async Task CopyCurrentAsync_WhenSourceChangesBeforePixelsAreCaptured_DoesNotCopyTheReplacement(string navigation)
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
        {
            using ViewerImageCommandTestContext context = await CreateNavigationContextAsync();
            if (navigation == "Frame")
            {
                context.Session.SelectMainImageModeCommand.Execute(null);
            }
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Readiness.WaitOperation = ct => release.Task.WaitAsync(ct);

            Task copy = context.CommandService.CopyCurrentAsync(CancellationToken.None);
            Navigate(context, navigation);
            release.SetResult();
            await copy;

            context.ClipboardWriter.PreparedImageCount.Should().Be(0);
            context.ClipboardWriter.FileWithImageCount.Should().Be(0);
        });
    }

    [Theory]
    [InlineData("Channel")]
    [InlineData("Frame")]
    [InlineData("Image")]
    public async Task CopyCurrentAsync_WhenSourceChangesAfterPixelsAreCaptured_FinishesWithTheOriginalPixels(string navigation)
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
        {
            using ViewerImageCommandTestContext context = await CreateNavigationContextAsync();
            if (navigation == "Frame")
            {
                context.Session.SelectMainImageModeCommand.Execute(null);
            }
            TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            context.ClipboardWriter.BeforePreparedWriteAsync = async ct =>
            {
                entered.SetResult();
                await release.Task.WaitAsync(ct);
            };

            Task copy = context.CommandService.CopyCurrentAsync(CancellationToken.None);

            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(TestTimeoutSeconds));
                PreparedBitmapPixels original = context.ClipboardWriter.LastPreparedImage
                    ?? throw new InvalidOperationException("The original clipboard pixels must be captured.");
                byte[] originalPixels = original.BgraPixels.ToArray();
                Navigate(context, navigation);
                release.SetResult();
                await copy;

                context.ClipboardWriter.LastPreparedImage.Should().BeSameAs(original);
                original.BgraPixels.Should().Equal(originalPixels);
                context.ClipboardWriter.PreparedImageCount.Should().Be(1);
            }
            finally
            {
                release.TrySetResult();
                await copy;
            }
        });
    }

    [Fact]
    public async Task DispatchCurrentAsync_WithSelectedTiffPage_DispatchesOnlyDisplayedPage()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
        {
            Bitmap first = BgraBitmapTestData.CreateBitmap();
            using SKBitmap pixels = new(1, 4, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            pixels.Erase(new SKColor(20, 40, 60, 77));
            using SKPixmap pixmap = pixels.PeekPixels();
            using SKData encoded = pixmap.Encode(SKEncodedImageFormat.Png, 100)
                ?? throw new InvalidOperationException("The test page must encode.");
            using Stream source = encoded.AsStream();
            Bitmap second = new(source);
            DecodedImage image = new(new[]
            {
                new DecodedImageFrame(first, TimeSpan.Zero),
                new DecodedImageFrame(second, TimeSpan.Zero)
            }, ImageFramePresentationModes.ManualNavigation, 0, 1);
            PicaImageItem item = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "image.tiff", "image.tiff");
            using ViewerImageCommandTestContext context = await ViewerImageCommandTestContext.CreateAsync(
                sourceItem: item, decodedImage: image);
            context.Session.SelectMainImageModeCommand.Execute(null);
            context.ActionDispatcher.UseDisplayedImage = true;
            PicaActionDefinition action = new("attach", "Attach", "M0,0", 0d, PicaActionTargets.CurrentImage, 0);

            await context.CommandService.DispatchCurrentAsync(action, CancellationToken.None);

            context.ActionDispatcher.CurrentImageDispatchCount.Should().Be(0);
            context.ActionDispatcher.DerivedImageDispatchCount.Should().Be(1);
            using SKBitmap attached = SKBitmap.Decode(context.ActionDispatcher.LastPngContent);
            attached.Width.Should().Be(1);
            attached.Height.Should().Be(4);
            attached.GetPixel(0, 0).Alpha.Should().Be(77);
        });
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return SkiaViewerTestSession.BuildAvaloniaApp();
    }

    [Fact]
    public async Task DispatchCurrentAsync_WhenDisplayedImageIsNotReady_DoesNotAttachPreview()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
        {
            using ViewerImageCommandTestContext context = await ViewerImageCommandTestContext.CreateAsync();
            context.Session.SelectMainImageModeCommand.Execute(null);
            context.ActionDispatcher.UseDisplayedImage = true;
            context.ActionDispatcher.AcceptBitmapWithoutEncoding = true;
            context.Readiness.IsReady = false;
            PicaActionDefinition action = new("attach", "Attach", "M0,0", 0d, PicaActionTargets.CurrentImage, 0);

            await context.CommandService.DispatchCurrentAsync(action, CancellationToken.None);

            context.ActionDispatcher.CurrentImageDispatchCount.Should().Be(0);
            context.ActionDispatcher.BitmapDispatchCount.Should().Be(0);
            context.ActionDispatcher.DerivedImageDispatchCount.Should().Be(0);
        });
    }

    [Fact]
    public async Task CopyCurrentAsync_WithMemoryImage_CopiesPng()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
            {
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync(isFileBacked: false);
                context.Session.SelectMainImageModeCommand.Execute(null);

                await context.CommandService.CopyCurrentAsync(CancellationToken.None);

                context.ClipboardWriter.PreparedImageCount.Should().Be(1);
                context.ClipboardWriter.LastPreparedImage.Should().BeOfType<PreparedClipboardImage>();
                context.ClipboardWriter.FileCount.Should().Be(0);
            });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DispatchCurrentAsync_WithFileImage_UsesRequestedContentSource(bool useDisplayedImage, bool acceptBitmap)
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
        {
            using ViewerImageCommandTestContext context = await ViewerImageCommandTestContext.CreateAsync();
            context.Session.SelectMainImageModeCommand.Execute(null);
            context.ActionDispatcher.UseDisplayedImage = useDisplayedImage;
            context.ActionDispatcher.AcceptBitmapWithoutEncoding = acceptBitmap;
            PicaActionDefinition action = new("attach", "Attach", "M0,0", 0d, PicaActionTargets.CurrentImage, 0);

            await context.CommandService.DispatchCurrentAsync(action, CancellationToken.None);

            context.ActionDispatcher.CurrentImageDispatchCount.Should().Be(useDisplayedImage ? 0 : 1);
            context.ActionDispatcher.BitmapDispatchCount.Should().Be(useDisplayedImage && acceptBitmap ? 1 : 0);
            context.ActionDispatcher.DerivedImageDispatchCount.Should().Be(useDisplayedImage && !acceptBitmap ? 1 : 0);
        });
    }

    [Fact]
    public async Task CopyCurrentAsync_WithTemporaryFile_CopiesIndependentImageWithoutFileReference()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
            {
                PicaImageItem item = new(
                    Guid.Parse("11111111-1111-1111-1111-111111111111"),
                    "temporary.webp",
                    "reference.webp")
                {
                    IsTemporary = true
                };
                RecordingViewerClipboardWriter writer;

                using (ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync(sourceItem: item))
                {
                    context.Session.SelectMainImageModeCommand.Execute(null);
                    writer = context.ClipboardWriter;

                    await context.CommandService.CopyCurrentAsync(CancellationToken.None);
                }

                PreparedBitmapPixels image = writer.LastPreparedImage
                    ?? throw new InvalidOperationException("The temporary image was not copied.");
                writer.PreparedImageCount.Should().Be(1);
                writer.FileCount.Should().Be(0);
                writer.FileWithImageCount.Should().Be(0);
                image.Should().NotBeOfType<PreparedClipboardImage>();
                image.BgraPixels.Should().Equal(BgraBitmapTestData.Pixels);
            });
    }

    [Fact]
    public async Task SaveCurrentAsync_WithMemoryImage_SavesPng()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
            {
                using RecordingStorageProvider storage = new();
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync(storage.Provider, isFileBacked: false);
                context.Session.SelectMainImageModeCommand.Execute(null);
                int saveWritingStartedCount = 0;
                context.CommandService.SaveWritingStarted += (_, _) =>
                    saveWritingStartedCount++;

                await context.CommandService.SaveCurrentAsync(CancellationToken.None);

                saveWritingStartedCount.Should().Be(1);
                storage.SuggestedFileName.Should().Be("image.png");
                storage.Destination.Content.Take(8).Should().Equal(137, 80, 78, 71, 13, 10, 26, 10);
            });
    }

    [Fact]
    public async Task PrepareCurrentOpenWithFileAsync_WithMemoryImage_CreatesPngAndCleansUp()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests), SessionLock, async () =>
            {
                string filePath;

                using (ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync(isFileBacked: false))
                {
                    context.Session.SelectMainImageModeCommand.Execute(null);

                    await context.CommandService.PrepareCurrentOpenWithFileAsync(CancellationToken.None);

                    context.CommandService.CanOpenCurrentImageWithApplication.Should().BeTrue();
                    filePath = context.CommandService.PreparedOpenWithFilePath
                        ?? throw new InvalidOperationException("The memory image file was not prepared.");
                    File.ReadAllBytes(filePath).Take(8).Should().Equal(137, 80, 78, 71, 13, 10, 26, 10);
                }

                File.Exists(filePath).Should().BeFalse();
            });
    }

    [Fact]
    public async Task DispatchCurrentAsync_WithSelectedChannel_DispatchesDerivedPng()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests),
            SessionLock,
            async () =>
            {
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync();
                context.ActionDispatcher.AcceptBitmapWithoutEncoding = true;
                PicaActionDefinition action = new(
                    "external-action",
                    "Внешнее действие",
                    "M0,0",
                    0d,
                    PicaActionTargets.CurrentImage,
                    0);

                await context.CommandService.DispatchCurrentAsync(
                    action,
                    CancellationToken.None);

                context.ActionDispatcher.DerivedImageDispatchCount.Should().Be(1);
                context.ActionDispatcher.BitmapDispatchCount.Should().Be(0);
                context.ActionDispatcher.LastFileName.Should().Be("image-R.png");
                context.ActionDispatcher.LastPngContent.Should().NotBeEmpty();
                context.Readiness.WaitCount.Should().Be(1);
            });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DispatchCurrentAsync_WithMemoryMainImage_UsesDirectBitmapOnlyWhenAccepted(
        bool acceptBitmapWithoutEncoding)
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests),
            SessionLock,
            async () =>
            {
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync(isFileBacked: false);
                context.Session.SelectMainImageModeCommand.Execute(null);
                context.ActionDispatcher.AcceptBitmapWithoutEncoding = acceptBitmapWithoutEncoding;
                PicaActionDefinition action = new(
                    "external-action",
                    "Внешнее действие",
                    "M0,0",
                    0d,
                    PicaActionTargets.CurrentImage,
                    0);

                await context.CommandService.DispatchCurrentAsync(
                    action,
                    CancellationToken.None);

                context.ActionDispatcher.BitmapDispatchCount.Should().Be(
                    acceptBitmapWithoutEncoding ? 1 : 0);
                context.ActionDispatcher.DerivedImageDispatchCount.Should().Be(
                    acceptBitmapWithoutEncoding ? 0 : 1);
                context.ActionDispatcher.LastFileName.Should().Be("image.png");
            });
    }

    [Fact]
    public async Task CopyCurrentAsync_WithSelectedChannel_CopiesPreparedChannelImage()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests),
            SessionLock,
            async () =>
            {
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync();

                await context.CommandService.CopyCurrentAsync(
                    CancellationToken.None);

                context.ClipboardWriter.PreparedImageCount.Should().Be(1);
                context.ClipboardWriter.LastPreparedImage
                    .Should()
                    .NotBeNull();
                context.ClipboardWriter.FileCount.Should().Be(0);
                context.ClipboardWriter.FileWithImageCount.Should().Be(0);
                context.Readiness.WaitCount.Should().Be(1);
            });
    }

    [Fact]
    public async Task CopyCurrentAsync_WhenPresentationUnavailable_DoesNotCopy()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests),
            SessionLock,
            async () =>
            {
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync();
                context.Readiness.IsReady = false;

                await context.CommandService.CopyCurrentAsync(
                    CancellationToken.None);

                context.Readiness.WaitCount.Should().Be(1);
                context.ClipboardWriter.PreparedImageCount.Should().Be(0);
                context.ClipboardWriter.FileCount.Should().Be(0);
                context.ClipboardWriter.FileWithImageCount.Should().Be(0);
            });
    }

    [Fact]
    public async Task PrepareCurrentOpenWithFileAsync_WithSelectedChannel_CreatesChannelPng()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests),
            SessionLock,
            async () =>
            {
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync();

                await context.CommandService.PrepareCurrentOpenWithFileAsync(
                    CancellationToken.None);

                string filePath = context.CommandService.PreparedOpenWithFilePath
                    ?? throw new InvalidOperationException(
                        "The channel file path must be prepared.");
                Path.GetFileName(filePath)
                    .Should()
                    .StartWith("Pica-channel-R-");
                Path.GetExtension(filePath).Should().Be(".png");
                File.Exists(filePath).Should().BeTrue();
                File.ReadAllBytes(filePath).Should().NotBeEmpty();
                context.Readiness.WaitCount.Should().Be(1);
            });
    }

    [Fact]
    public async Task SaveCurrentAsync_WithSelectedChannel_SavesNamedChannelPng()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests),
            SessionLock,
            async () =>
            {
                using RecordingStorageProvider storageProvider = new();
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync(
                        storageProvider.Provider);

                await context.CommandService.SaveCurrentAsync(
                    CancellationToken.None);

                storageProvider.SuggestedFileName.Should().Be("image-R.png");
                storageProvider.Destination.Content.Should().NotBeEmpty();
                storageProvider.Destination.Content
                    .Take(8)
                    .Should()
                    .Equal(137, 80, 78, 71, 13, 10, 26, 10);
                context.Readiness.WaitCount.Should().Be(1);
            });
    }

    [Fact]
    public async Task PrepareSelectionAsync_WithValidPixels_ReturnsPreparedCrop()
    {
        await HeadlessTestSessionDispatcher.DispatchAsync(
            typeof(ViewerImageCommandServiceTests),
            SessionLock,
            async () =>
            {
                using ViewerImageCommandTestContext context =
                    await ViewerImageCommandTestContext.CreateAsync();
                ImagePixelSelection selection = new(0, 0, 1, 1);

                PreparedClipboardImage? image =
                    await context.CommandService.PrepareSelectionAsync(
                        selection,
                        CancellationToken.None);

                image.Should().NotBeNull();
                image?.Dimensions.Should().Be(
                    new ImageDimensions(1, 1));
                image?.PngContent.Should().NotBeEmpty();
            });
    }
    private static async Task<ViewerImageCommandTestContext> CreateNavigationContextAsync()
    {
        PicaImageItem first = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "first.tiff", "first.tiff")
        {
            IsTemporary = true
        };
        PicaImageItem second = new(Guid.Parse("22222222-2222-2222-2222-222222222222"), "second.png", "second.png");
        DecodedImage pages = new(new DecodedImageFrame[]
        {
            new(BgraBitmapTestData.CreateBitmap(), TimeSpan.Zero),
            new(BgraBitmapTestData.CreateBitmap(), TimeSpan.Zero)
        }, ImageFramePresentationModes.ManualNavigation, 0);
        return await ViewerImageCommandTestContext.CreateAsync(isFileBacked: false, sourceItem: first,
            decodedImage: pages, sourceItems: new PicaImageItem[] { first, second });
    }

    private static void Navigate(ViewerImageCommandTestContext context, string navigation)
    {
        switch (navigation)
        {
            case "Channel":
                context.Session.SelectMainImageModeCommand.Execute(null);
                break;
            case "Frame":
                context.Session.NavigateContentCommand.Execute(1);
                context.Session.SelectedFrameIndex.Should().Be(1);
                break;
            case "Image":
                context.Session.NavigateCommand.Execute(1);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(navigation), navigation, "Unknown navigation scenario.");
        }
    }
}
