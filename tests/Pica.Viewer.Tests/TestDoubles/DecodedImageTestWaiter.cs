using Pica.Viewer.Services;

namespace Pica.Viewer.Tests.TestDoubles;

internal static class DecodedImageTestWaiter
{
    internal static async Task WaitForFrameAsync(DecodedImage image, int frameIndex)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));

        while (!image.IsFrameAvailable(frameIndex))
        {
            if (image.IsDecodingComplete)
            {
                throw new InvalidOperationException("The requested test frame was not decoded.", await image.DecodingCompletion);
            }

            await Task.Delay(1, timeout.Token);
        }
    }
}
