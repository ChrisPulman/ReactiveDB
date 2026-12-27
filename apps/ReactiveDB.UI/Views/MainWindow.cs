// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Desktop window for the main view.</summary>
internal sealed class MainWindow : Window, IDisposable
{
    /// <summary>Width of the first run.</summary>
    private const double InitialWidth = 1180;

    /// <summary>Height of the first run.</summary>
    private const double InitialHeight = 760;

    /// <summary>Smallest usable width.</summary>
    private const double SmallestWidth = 640;

    /// <summary>Smallest usable height.</summary>
    private const double SmallestHeight = 420;

    /// <summary>Hosted interface.</summary>
    private readonly MainView _view;

    /// <summary>Desktop updates, kept alive until the confirmed close.</summary>
    private readonly Updates.DesktopUpdates _updates = new();

    /// <summary>One while the window asks about unsaved work or closes its sources.</summary>
    private int _closing;

    /// <summary>Whether sources have been closed.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class.</summary>
    /// <param name="view">Hosted interface.</param>
    private MainWindow(MainView view)
    {
        _view = view;
        view.Shell.Updates = _updates;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _updates.Dispose();

    /// <summary>Creates the window with the size of the previous run.</summary>
    /// <param name="view">Hosted interface.</param>
    /// <returns>The window.</returns>
    internal static MainWindow Create(MainView view)
    {
        using var icon = AssetLoader.Open(new("avares://ReactiveDB.UI/Assets/ReactiveDB.png"));
        var layout = view.Shell.Settings.State.Value.Window;
        var window = new MainWindow(view)
        {
            Title = "ReactiveDB",
            Icon = new(icon),
            MinWidth = SmallestWidth,
            MinHeight = SmallestHeight,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = view,
        };

        var frame = window.FrameSize is { } outer ? outer - window.ClientSize : default;
        var size = SizeFor(layout, window.Screens.Primary is { } screen ? screen.WorkingArea.Size.ToSize(screen.Scaling) : Size.Infinity, frame);
        window.Width = size.Width;
        window.Height = size.Height;
        window.WindowState = layout.IsMaximized ? WindowState.Maximized : WindowState.Normal;
        return window;
    }

    /// <summary>Selects the size of the content. The previous run may have used a larger screen.</summary>
    /// <param name="layout">Size of the previous run, or zero.</param>
    /// <param name="space">Part of the screen that windows can use.</param>
    /// <param name="frame">Size of the title bar and the borders. A window that is higher than the screen starts with its title bar above the screen.</param>
    /// <returns>The size without the title bar and the borders.</returns>
    internal static Size SizeFor(WindowLayout layout, Size space, Size frame) => new(
        Math.Clamp(layout.Width == 0 ? InitialWidth : layout.Width, SmallestWidth, Math.Max(SmallestWidth, space.Width - frame.Width)),
        Math.Clamp(layout.Height == 0 ? InitialHeight : layout.Height, SmallestHeight, Math.Max(SmallestHeight, space.Height - frame.Height)));

    /// <inheritdoc/>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _updates.OnOpened();
        _updates.Start(_view.Shell.Settings.State.Value.AutomaticUpdates);
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _updates.OnClosed();
        Dispose();
    }

    /// <inheritdoc/>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closed || e.Cancel)
        {
            return;
        }

        // Databases finish their writes before the process ends, while the window stays responsive.
        e.Cancel = true;
        if (Interlocked.Exchange(ref _closing, 1) == 0)
        {
            _ = CloseAsync(e.CloseReason is WindowCloseReason.OSShutdown);
        }
    }

    /// <summary>Asks about unsaved work, closes every source, then closes the window.</summary>
    /// <param name="forced">Whether the system is shutting down and will not wait for an answer.</param>
    /// <returns>Completion of closing.</returns>
    private async Task CloseAsync(bool forced)
    {
        if (!forced && !await CanCloseAsync())
        {
            _updates.CancelInstall();
            _ = Interlocked.Exchange(ref _closing, 0);
            return;
        }

        StoreLayout();
        IsEnabled = false;
        try
        {
            await _view.DisposeAsync();
        }
        finally
        {
            _closed = true;
            Close();
        }
    }

    /// <summary>Asks about unsaved work. When a question fails, the window stays open and can be closed again.</summary>
    /// <returns>Whether the window can close.</returns>
    private async Task<bool> CanCloseAsync()
    {
        try
        {
            return await _view.Shell.CanCloseAsync();
        }
        catch (Exception error)
        {
            _view.Shell.Work.Report(error);
            return false;
        }
    }

    /// <summary>Remembers the window size.</summary>
    private void StoreLayout()
    {
        var maximized = WindowState is WindowState.Maximized or WindowState.FullScreen;
        var size = ClientSize;
        _view.Shell.Settings.Update(current => current with
        {
            Layout = maximized
                ? current.Window with { IsMaximized = true }
                : current.Window with { IsMaximized = false, Width = size.Width, Height = size.Height },
        });
    }
}
