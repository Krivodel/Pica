using Microsoft.Extensions.Logging;

using Avalonia.Controls;
using Avalonia.Input;

using Pica.Viewer.ViewModels;

namespace Pica.Viewer.Views;

internal sealed class ViewerWindowCloseController
{
    private readonly ImageViewerWindow _window;
    private readonly ImageViewerSettingsViewModel _settings;
    private readonly ViewerWindowModeController _windowMode;
    private readonly ImageViewerActionController _actions;
    private readonly ILogger<ImageViewerWindow> _logger;
    private bool _isSavingState;
    private bool _isClosingAfterStateSave;

    internal ViewerWindowCloseController(
        ImageViewerWindow window,
        ImageViewerSettingsViewModel settings,
        ViewerWindowModeController windowMode,
        ImageViewerActionController actions,
        ILogger<ImageViewerWindow> logger)
    {
        _window = window
            ?? throw new ArgumentNullException(nameof(window));
        _settings = settings
            ?? throw new ArgumentNullException(nameof(settings));
        _windowMode = windowMode
            ?? throw new ArgumentNullException(nameof(windowMode));
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    internal async Task HandleClosingAsync(
        WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (_isClosingAfterStateSave || e.Cancel)
        {
            return;
        }

        e.Cancel = true;

        if (_isSavingState)
        {
            return;
        }

        _isSavingState = true;
        _actions.StopAcceptingCopyRequests();
        Task pendingCopy = _actions.PendingCopy;

        if (!pendingCopy.IsCompleted)
        {
            _window.Hide();
        }

        try
        {
            await PersistStateAsync(CancellationToken.None);

            if (!_settings.HasErrorMessage)
            {
                _logger.LogDebug(
                    "Persisted Pica viewer state before closing");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to save the Pica window position before closing.");
        }

        try
        {
            await pendingCopy;
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Pica clipboard copy was superseded before the window closed.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to complete clipboard copying before closing the Pica viewer.");
        }

        _isClosingAfterStateSave = true;

        if (!_window.IsVisible
            && _window.FocusManager.GetFocusedElement() is InputElement focusedElement
            && !ReferenceEquals(TopLevel.GetTopLevel(focusedElement), _window))
        {
            _window.FocusManager.Focus(focusedElement);
        }

        _window.Close();
    }

    private async Task PersistStateAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _windowMode.CapturePlacement();
        _windowMode.UpdatePlacement();
        await _settings.PersistWindowStateCommand.ExecuteAsync(null);
    }
}
