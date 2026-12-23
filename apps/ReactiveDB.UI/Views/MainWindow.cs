// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Platform;

namespace ReactiveDB.UI.Views;

/// <summary>Desktop window for the main view.</summary>
internal sealed class MainWindow : Window
{
    /// <summary>Initial width.</summary>
    private const double InitialWidth = 1180;

    /// <summary>Initial height.</summary>
    private const double InitialHeight = 760;

    /// <summary>Smallest usable width.</summary>
    private const double SmallestWidth = 640;

    /// <summary>Smallest usable height.</summary>
    private const double SmallestHeight = 420;

    /// <summary>Hosted interface.</summary>
    private readonly MainView _view;

    /// <summary>Whether sources have been closed.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class.</summary>
    /// <param name="view">Hosted interface.</param>
    private MainWindow(MainView view) => _view = view;

    /// <summary>Creates the window.</summary>
    /// <param name="view">Hosted interface.</param>
    /// <returns>The window.</returns>
    internal static MainWindow Create(MainView view)
    {
        using var icon = AssetLoader.Open(new("avares://ReactiveDB.UI/Assets/ReactiveDB.png"));
        return new(view)
        {
            Title = "ReactiveDB",
            Icon = new(icon),
            Width = InitialWidth,
            Height = InitialHeight,
            MinWidth = SmallestWidth,
            MinHeight = SmallestHeight,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = view,
        };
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
        IsEnabled = false;
        _ = CloseAsync();
    }

    /// <summary>Closes every source, then the window.</summary>
    /// <returns>Completion of closing.</returns>
    private async Task CloseAsync()
    {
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
}
