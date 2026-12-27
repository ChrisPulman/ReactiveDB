// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Updates;

/// <summary>An update action retained at every toolbar width.</summary>
internal sealed class UpdateButton : UserControl, IDisposable
{
    /// <summary>Maximum release panel width.</summary>
    private const double PanelWidth = 320;

    /// <summary>Full download percentage.</summary>
    private const int Complete = 100;

    /// <summary>Progress indicator height.</summary>
    private const double ProgressHeight = 6;

    /// <summary>Shared application.</summary>
    private readonly AppShell _shell;

    /// <summary>Keyboard accessible action.</summary>
    private readonly Button _button;

    /// <summary>Current update coordinator.</summary>
    private DesktopUpdates? _updates;

    /// <summary>Open release panel.</summary>
    private Flyout? _panel;

    /// <summary>Last manual result shown.</summary>
    private string? _message;

    /// <summary>Initializes a new instance of the <see cref="UpdateButton"/> class.</summary>
    /// <param name="shell">Shared application.</param>
    private UpdateButton(AppShell shell)
    {
        _shell = shell;
        _button = Build.IconAction(StreamGeometry.Parse("M11 3H13V13L17 9 18.4 10.4 12 16.8 5.6 10.4 7 9 11 13ZM4 18H20V21H4Z"), "Update", ShowPanel);
        Content = _button;
        IsVisible = false;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_updates is { } updates)
        {
            updates.Changed -= OnChanged;
            _updates = null;
        }

        _panel?.Hide();
    }

    /// <summary>Creates an update action.</summary>
    /// <param name="shell">Shared application.</param>
    /// <returns>The action.</returns>
    internal static UpdateButton Create(AppShell shell) => new(shell);

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _updates = _shell.Updates;
        if (_updates is { } updates)
        {
            updates.Changed += OnChanged;
        }

        Refresh();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Dispose();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Receives update state changes.</summary>
    /// <param name="sender">Update coordinator.</param>
    /// <param name="e">Event details.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OnChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>Refreshes progress without interrupting the current page.</summary>
    private void Refresh()
    {
        IsVisible = _updates?.Version is not null;
        if (_updates is not { } updates)
        {
            return;
        }

        var detail = updates.Ready ? "Ready to install" : $"{updates.Progress}% downloaded";
        ToolTip.SetTip(_button, $"Update — {updates.Version}: {detail}");
        AutomationProperties.SetHelpText(_button, detail);
        if (updates.Message is { Length: > 0 } message && message != _message)
        {
            _message = message;
            _shell.Work.Report(message);
        }

        if (_panel is { IsOpen: true })
        {
            _panel.Content = PanelContent(updates);
        }
    }

    /// <summary>Opens the short release panel.</summary>
    private void ShowPanel()
    {
        if (_updates is not { } updates)
        {
            return;
        }

        _panel = new Flyout { Content = PanelContent(updates), Placement = PlacementMode.BottomEdgeAlignedRight };
        _panel.ShowAt(_button);
    }

    /// <summary>Creates release details using the current theme.</summary>
    /// <param name="updates">Current update.</param>
    /// <returns>Release details.</returns>
    private StackPanel PanelContent(DesktopUpdates updates)
    {
        var panel = new StackPanel { Spacing = Build.Gap, MaxWidth = PanelWidth };
        panel.Children.Add(Build.Label($"ReactiveDB {updates.Version}"));
        panel.Children.Add(Build.Text(updates.Message ?? (updates.Ready ? "Ready to install. The application will restart after your work is closed." : "Downloading the update…")));
        var progress = new ProgressBar { Minimum = 0, Maximum = Complete, Value = updates.Progress, Height = ProgressHeight };
        AutomationProperties.SetName(progress, "Update download progress");
        panel.Children.Add(progress);
        panel.Children.Add(Build.Action("Release notes", "Read changes in this release", () => _ = OpenReleaseAsync()));
        var install = Build.Action("Install", "Close your work and restart with the update", () =>
        {
            _panel?.Hide();
            updates.RequestInstall();
            if (TopLevel.GetTopLevel(this) is Window window)
            {
                window.Close();
            }
        });
        install.IsEnabled = updates.Ready;
        Build.Emphasize(install);
        panel.Children.Add(Build.Row(install, Build.Action("Later", "Keep working; install when the application closes", () => _panel?.Hide())));
        if (!updates.Ready && updates.Progress == Complete)
        {
            panel.Children.Add(Build.Action("Download page", "Open release downloads", () => _ = OpenReleaseAsync()));
        }

        return panel;
    }

    /// <summary>Opens release notes and downloads.</summary>
    /// <returns>Completion of launching.</returns>
    private async Task OpenReleaseAsync()
    {
        if (_updates?.Version is { } version && TopLevel.GetTopLevel(this) is { } window)
        {
            _ = await window.Launcher.LaunchUriAsync(new($"https://github.com/ChrisPulman/ReactiveDB/releases/tag/v{Uri.EscapeDataString(version)}"));
        }
    }
}
