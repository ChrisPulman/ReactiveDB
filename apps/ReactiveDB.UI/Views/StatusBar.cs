// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views;

/// <summary>Shows running operations and the latest outcome. It takes no space while there is nothing to say.</summary>
internal sealed class StatusBar : UserControl, IDisposable
{
    /// <summary>Seconds after which the message of a successful action disappears.</summary>
    private const int NoticeSeconds = 8;

    /// <summary>Lines of a message before it is shortened.</summary>
    private const int MessageLines = 2;

    /// <summary>Smallest height, which prevents movement when work starts beside a message.</summary>
    private const double LineHeight = 26;

    /// <summary>Largest height of the operation list.</summary>
    private const double ListHeight = 260;

    /// <summary>Space around the content.</summary>
    private static readonly Thickness ContentMargin = new(12, 4);

    /// <summary>Time between progress updates.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Time before an operation appears, so that fast ones do not move the layout.</summary>
    private static readonly TimeSpan QuietTime = TimeSpan.FromMilliseconds(80);

    /// <summary>Tracked operations.</summary>
    private readonly WorkTracker _work;

    /// <summary>Shows a complete message.</summary>
    private readonly Action<string> _details;

    /// <summary>Subscriptions to the tracker.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Updates progress and hides old messages.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = RefreshInterval };

    /// <summary>Newest operation.</summary>
    private readonly WorkRow _newest = WorkRow.Create();

    /// <summary>Rows of the operation list.</summary>
    private readonly StackPanel _list = new() { Spacing = Build.Gap };

    /// <summary>Opens the operation list.</summary>
    private readonly Button _all;

    /// <summary>Latest message.</summary>
    private readonly TextBlock _notice = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Actions for a message.</summary>
    private readonly StackPanel _actions;

    /// <summary>Actions for a failure.</summary>
    private readonly StackPanel _errors;

    /// <summary>Time of the latest message.</summary>
    private long _noticed;

    /// <summary>Initializes a new instance of the <see cref="StatusBar"/> class.</summary>
    /// <param name="work">Tracked operations.</param>
    /// <param name="details">Shows a complete message.</param>
    private StatusBar(WorkTracker work, Action<string> details)
    {
        _work = work;
        _details = details;
        _all = Build.TipAbove(Build.Action(string.Empty, "Show every running operation", ShowAll));
        _errors = Build.Row(
            Build.TipAbove(Build.Action("Details", "Show the complete message", () => _details(_work.Latest.Value.Text))),
            Build.TipAbove(Build.Action("Copy", "Copy the complete message", () => _ = CopyAsync())));
        _actions = Build.Row(_errors, Build.TipAbove(Build.IconAction(Icons.Close, "Dismiss message", () => _work.Report(string.Empty))));
    }

    /// <summary>Gets or sets the time after which the message of a successful action disappears.</summary>
    internal TimeSpan NoticeTime { get; set; } = TimeSpan.FromSeconds(NoticeSeconds);

    /// <inheritdoc/>
    public void Dispose()
    {
        _timer.Stop();
        _subscriptions.Dispose();
    }

    /// <summary>Creates the bar.</summary>
    /// <param name="work">Tracked operations.</param>
    /// <param name="details">Shows a complete message.</param>
    /// <returns>The control.</returns>
    internal static StatusBar Create(WorkTracker work, Action<string> details)
    {
        var bar = new StatusBar(work, details);
        bar._notice.TextWrapping = TextWrapping.Wrap;
        bar._notice.MaxLines = MessageLines;
        AutomationProperties.SetLiveSetting(bar._notice, AutomationLiveSetting.Polite);
        var running = Build.Row(bar._all, bar._newest);
        running.IsVisible = false;
        var layout = new DockPanel { Margin = ContentMargin, MinHeight = LineHeight, HorizontalSpacing = Build.Gap };
        layout.Children.Add(Build.Docked(running, Dock.Right));
        layout.Children.Add(Build.Docked(bar._actions, Dock.Right));
        layout.Children.Add(bar._notice);
        bar.Content = layout;
        bar.IsVisible = false;
        bar._timer.Tick += (_, _) => bar.Update(running);
        _ = work.Items.Subscribe(_ => bar.Update(running)).DisposeWith(bar._subscriptions);
        _ = work.Latest.Subscribe(notice => bar.Show(notice, running)).DisposeWith(bar._subscriptions);
        return bar;
    }

    /// <summary>Displays a message.</summary>
    /// <param name="notice">Message.</param>
    /// <param name="running">Panel of the running operations.</param>
    private void Show(Notice notice, StackPanel running)
    {
        _noticed = Stopwatch.GetTimestamp();
        _notice.Text = notice.Text;
        ToolTip.SetTip(_notice, notice.Text.Length == 0 ? null : notice.Text);
        _ = Build.Paint(_notice, TextBlock.ForegroundProperty, notice.IsError ? Palette.Danger : Palette.Muted);
        _errors.IsVisible = notice.IsError;
        _actions.IsVisible = notice.Text.Length != 0;
        Update(running);
    }

    /// <summary>Displays progress and hides an old message.</summary>
    /// <param name="running">Panel of the running operations.</param>
    private void Update(StackPanel running)
    {
        var items = _work.Items.Value;
        var notice = _work.Latest.Value;
        if (notice is { IsError: false, Text.Length: > 0 } && Stopwatch.GetElapsedTime(_noticed) >= NoticeTime)
        {
            // Clearing the message calls this method again.
            _work.Report(string.Empty);
            return;
        }

        running.IsVisible = items.Count != 0 && items[0].Elapsed >= QuietTime;
        _all.IsVisible = items.Count > 1;
        _all.Content = $"{items.Count:N0} running";
        if (items.Count != 0)
        {
            _newest.Show(items[^1]);
        }

        IsVisible = running.IsVisible || notice.Text.Length != 0;
        FillList(items);
        _timer.IsEnabled = items.Count != 0 || notice is { IsError: false, Text.Length: > 0 };
    }

    /// <summary>Opens the operation list.</summary>
    private void ShowAll()
    {
        FillList(_work.Items.Value);
        new Flyout { Content = new ScrollViewer { Content = _list, MaxHeight = ListHeight }, Placement = PlacementMode.TopEdgeAlignedRight }.ShowAt(_all);
    }

    /// <summary>Displays every operation in the list, newest first.</summary>
    /// <param name="items">Running operations.</param>
    private void FillList(IReadOnlyList<WorkItem> items)
    {
        while (_list.Children.Count > items.Count)
        {
            _list.Children.RemoveAt(_list.Children.Count - 1);
        }

        while (_list.Children.Count < items.Count)
        {
            _list.Children.Add(WorkRow.Create());
        }

        for (var index = 0; index < items.Count; index++)
        {
            ((WorkRow)_list.Children[index]).Show(items[items.Count - index - 1]);
        }
    }

    /// <summary>Copies the message.</summary>
    /// <returns>Completion of the copy.</returns>
    private Task CopyAsync() => TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? clipboard.SetTextAsync(_work.Latest.Value.Text) : Task.CompletedTask;
}
