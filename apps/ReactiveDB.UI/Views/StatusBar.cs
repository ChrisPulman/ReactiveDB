// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views;

/// <summary>Shows running work and the latest outcome.</summary>
internal sealed class StatusBar : UserControl, IDisposable
{
    /// <summary>Width of the progress indicator.</summary>
    private const double ProgressWidth = 120;

    /// <summary>Smallest height, which prevents movement when work starts.</summary>
    private const double LineHeight = 24;

    /// <summary>Space around the content.</summary>
    private static readonly Thickness ContentMargin = new(12, 4);

    /// <summary>Subscriptions to the tracker.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscriptions.Dispose();

    /// <summary>Creates the bar.</summary>
    /// <param name="work">Tracked operations.</param>
    /// <returns>The control.</returns>
    internal static StatusBar Create(WorkTracker work)
    {
        var bar = new StatusBar();
        var progress = new ProgressBar { IsIndeterminate = true, MinWidth = ProgressWidth, Width = ProgressWidth };
        var activity = Build.Label(string.Empty);
        var running = Build.Row(progress, activity, Build.Action("Cancel", "Stop this operation", work.Cancel));
        var notice = Build.Label(string.Empty, Palette.Muted);
        notice.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        var dismiss = Build.IconAction(Icons.Close, "Dismiss message", () => work.Report(string.Empty));
        var layout = new DockPanel { Margin = ContentMargin, MinHeight = LineHeight, HorizontalSpacing = Build.Gap };
        layout.Children.Add(Build.Docked(running, Dock.Right));
        layout.Children.Add(Build.Docked(dismiss, Dock.Right));
        layout.Children.Add(notice);
        bar.Content = layout;
        _ = work.Activity.Subscribe(text =>
        {
            running.IsVisible = text.Length != 0;
            activity.Text = text;
        }).DisposeWith(bar._subscriptions);
        _ = work.Latest.Subscribe(latest =>
        {
            notice.Text = latest.Text;
            dismiss.IsVisible = latest.Text.Length != 0;
            _ = Build.Paint(notice, TextBlock.ForegroundProperty, latest.IsError ? Palette.Danger : Palette.Muted);
        }).DisposeWith(bar._subscriptions);
        return bar;
    }
}
