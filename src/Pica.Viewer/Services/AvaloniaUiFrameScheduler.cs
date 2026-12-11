using Avalonia;
using Avalonia.Controls;

namespace Pica.Viewer.Services;

public sealed class AvaloniaUiFrameScheduler :
    IUiFrameScheduler,
    IViewerRenderFrameAwaiter,
    IDisposable
{
    public bool HasPendingFrames => _scheduler.HasPendingFrames;

    private bool IsPresented => _topLevel.IsVisible
        && ((_topLevel is not Window window) || (window.WindowState != WindowState.Minimized));

    private readonly TopLevel _topLevel;
    private readonly AnimationFrameSchedulerCore _scheduler;
    private TaskCompletionSource _presentationInterrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _isObservingPresentation;
    private bool _isDisposed;

    public AvaloniaUiFrameScheduler(TopLevel topLevel)
    {
        _topLevel = topLevel
            ?? throw new ArgumentNullException(nameof(topLevel));
        _scheduler = new AnimationFrameSchedulerCore(SubmitFrame);
    }

    public void RequestAnimationFrame(Action<TimeSpan> frameAction)
    {
        ArgumentNullException.ThrowIfNull(frameAction);
        ThrowIfDisposed();
        StartObservingPresentation();
        UpdatePresentation();
        _scheduler.RequestAnimationFrame(
            frameTime => CompleteFrame(frameAction, frameTime));
    }

    public void CancelPendingFrames()
    {
        ThrowIfDisposed();
        _scheduler.CancelPendingFrames();
        StopObservingPresentation();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _presentationInterrupted.TrySetResult();
        _scheduler.CancelPendingFrames();
        StopObservingPresentation();
    }

    async Task IViewerRenderFrameAwaiter.WaitAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        if (!IsPresented)
        {
            return;
        }

        TaskCompletionSource frameRendered = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        RequestAnimationFrame(_ => frameRendered.TrySetResult());

        await Task.WhenAny(frameRendered.Task, _presentationInterrupted.Task)
            .WaitAsync(ct)
            .ConfigureAwait(false);
    }

    private bool SubmitFrame(Action<TimeSpan> frameAction)
    {
        _topLevel.RequestAnimationFrame(frameAction);

        return true;
    }

    private void CompleteFrame(
        Action<TimeSpan> frameAction,
        TimeSpan frameTime)
    {
        try
        {
            frameAction(frameTime);
        }
        finally
        {
            if (!_scheduler.HasPendingFrames)
            {
                StopObservingPresentation();
            }
        }
    }

    private void StartObservingPresentation()
    {
        if (_isObservingPresentation)
        {
            return;
        }

        _topLevel.PropertyChanged += OnTopLevelPropertyChanged;

        if (_topLevel is Window window)
        {
            window.Closed += OnWindowClosed;
        }

        _isObservingPresentation = true;
    }

    private void StopObservingPresentation()
    {
        if (!_isObservingPresentation)
        {
            return;
        }

        _topLevel.PropertyChanged -= OnTopLevelPropertyChanged;

        if (_topLevel is Window window)
        {
            window.Closed -= OnWindowClosed;
        }

        _isObservingPresentation = false;
    }

    private void UpdatePresentation()
    {
        bool isPresented = IsPresented;

        if (!isPresented)
        {
            _presentationInterrupted.TrySetResult();
        }
        else if (_presentationInterrupted.Task.IsCompleted)
        {
            _presentationInterrupted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        _scheduler.SetPresentation(isPresented);
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(
                nameof(AvaloniaUiFrameScheduler));
        }
    }

    private void OnTopLevelPropertyChanged(
        object? sender,
        AvaloniaPropertyChangedEventArgs e)
    {
        _ = sender;

        if ((e.Property == Visual.IsVisibleProperty)
            || (e.Property == Window.WindowStateProperty))
        {
            UpdatePresentation();
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        Dispose();
    }
}
