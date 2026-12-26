// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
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

    /// <summary>Height with and without a message. Two lines of text and the buttons fit.</summary>
    private const double BarHeight = 34;

    /// <summary>Width below which a message gets a line of its own while something runs.</summary>
    private const double NarrowWidth = 1100;

    /// <summary>Largest height of the operation list.</summary>
    private const double ListHeight = 260;

    /// <summary>Largest width of the operation list without its border. Names give way when their row is wider.</summary>
    private const double ListWidth = 556;

    /// <summary>Space around the content.</summary>
    private static readonly Thickness ContentMargin = new(12, 0);

    /// <summary>Time between progress updates.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Time before an operation appears, so that fast ones do not flicker.</summary>
    private static readonly TimeSpan QuietTime = TimeSpan.FromMilliseconds(80);

    /// <summary>Tracked operations.</summary>
    private readonly WorkTracker _work;

    /// <summary>Subscriptions to the tracker.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Updates progress and hides old messages.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = RefreshInterval };

    /// <summary>Running operations beside the message: their number and the newest one.</summary>
    private readonly DockPanel _running = new() { HorizontalSpacing = Build.Gap, HorizontalAlignment = HorizontalAlignment.Right, IsVisible = false };

    /// <summary>Changes the running operations, but never while a button of them is held.</summary>
    private readonly Rebuilder _runningButtons;

    /// <summary>Ignores a click that was meant for what the bar showed a moment before, such as an operation that has just ended.</summary>
    private readonly AimGuard _aim;

    /// <summary>Ignores a key that was meant for a button of the bar that has just disappeared or changed. The keyboard can be in the page then.</summary>
    private readonly KeyGuard _keys;

    /// <summary>Newest operation, or the one whose Cancel button the user has reached.</summary>
    private readonly WorkRow _newest;

    /// <summary>Operation list, with one row for each operation.</summary>
    private readonly StackPanel _list = new() { Spacing = Build.Gap };

    /// <summary>Changes the rows of the list, but never while a button of them is held.</summary>
    private readonly Rebuilder _rows;

    /// <summary>Ignores a click that was meant for a row that has just moved.</summary>
    private readonly AimGuard _rowsAim;

    /// <summary>Ignores a key that was meant for a row that has just ended. The open list is a window of its own.</summary>
    private readonly KeyGuard _rowKeys;

    /// <summary>Shows the operation list. The rows can only be in one list, so the same one opens every time.</summary>
    private readonly Flyout _overview;

    /// <summary>Opens the operation list.</summary>
    private readonly Button _all;

    /// <summary>Latest message.</summary>
    private readonly TextBlock _notice = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Actions for a message.</summary>
    private readonly StackPanel _actions;

    /// <summary>Changes the message, but never while one of its buttons is held.</summary>
    private readonly Rebuilder _messages;

    /// <summary>Actions for a failure.</summary>
    private readonly StackPanel _errors;

    /// <summary>Displayed message. It can be older than the latest one while one of its buttons is held.</summary>
    private Notice _shown = new(string.Empty, false);

    /// <summary>Whether the bar shows a message or running work.</summary>
    private bool _isUsed;

    /// <summary>Time of the latest message.</summary>
    private long _noticed;

    /// <summary>Initializes a new instance of the <see cref="StatusBar"/> class.</summary>
    /// <param name="work">Tracked operations.</param>
    /// <param name="details">Shows a complete message.</param>
    /// <param name="leave">Moves the keyboard on when the button that had it disappears.</param>
    private StatusBar(WorkTracker work, Action<string> details, Action leave)
    {
        _work = work;
        _overview = new() { Content = new ScrollViewer { Content = _list, MaxWidth = ListWidth, MaxHeight = ListHeight }, Placement = PlacementMode.TopEdgeAlignedRight };
        _all = Build.TipAbove(Build.Action(string.Empty, "Show every running operation", ShowAll));
        _newest = WorkRow.Create(Cancel);
        _running.Children.AddRange([Build.Docked(_all, Dock.Left), _newest]);
        (_runningButtons, _rows) = (Rebuilder.Create(_running, leave), Rebuilder.Create(_list, LeaveList));
        (_rowsAim, _rowKeys) = (AimGuard.Create(_list), KeyGuard.Create(_list));
        _aim = AimGuard.Create(this);
        _keys = KeyGuard.Create(this);
        _errors = Build.Row(
            Build.TipAbove(Build.Action("Details", "Show the complete message", () => details(_shown.Text))),
            Build.TipAbove(Build.Action("Copy", "Copy the complete message", () => CopyAsync().Watch())));
        _actions = Build.Row(_errors, Build.TipAbove(Build.IconAction(Icons.Close, "Dismiss message", Dismiss)));
        _messages = Rebuilder.Create(_actions, leave);

        void LeaveList()
        {
            _overview.Hide();
            if (!_all.Focus())
            {
                leave();
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the empty bar keeps its place, so that a message moves nothing. A small window needs the place for its page.</summary>
    internal bool KeepsPlace
    {
        get;
        set
        {
            field = value;
            IsVisible = value || _isUsed;
        }
    }
    = true;

    /// <summary>Gets or sets the time after which the message of a successful action disappears.</summary>
    internal TimeSpan NoticeTime { get; set; } = TimeSpan.FromSeconds(NoticeSeconds);

    /// <summary>Gets or sets the time that people need to notice that a button belongs to another operation or message.</summary>
    internal TimeSpan ReactionTime
    {
        get => _aim.ReactionTime;
        set => (_aim.ReactionTime, _keys.ReactionTime, _rowsAim.ReactionTime, _rowKeys.ReactionTime) = (value, value, value, value);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _timer.Stop();
        _subscriptions.Dispose();
    }

    /// <summary>Creates the bar.</summary>
    /// <param name="work">Tracked operations.</param>
    /// <param name="details">Shows a complete message.</param>
    /// <param name="leave">Moves the keyboard on when the button that had it disappears.</param>
    /// <returns>The control.</returns>
    internal static StatusBar Create(WorkTracker work, Action<string> details, Action leave)
    {
        var bar = new StatusBar(work, details, leave);

        // The theme would let the user scroll to the parts that do not fit.
        bar.Resources["FlyoutThemeMaxWidth"] = double.PositiveInfinity;
        bar._notice.TextWrapping = TextWrapping.Wrap;
        bar._notice.MaxLines = MessageLines;
        AutomationProperties.SetLiveSetting(bar._notice, AutomationLiveSetting.Polite);
        var layout = new DockPanel { Margin = ContentMargin, HorizontalSpacing = Build.Gap };
        layout.Children.Add(Build.Docked(bar._running, Dock.Right));
        layout.Children.Add(Build.Docked(bar._actions, Dock.Right));
        layout.Children.Add(bar._notice);
        bar.Content = layout;
        bar.MinHeight = BarHeight;
        bar._timer.Tick += (_, _) => bar.Update();
        _ = work.Items.Subscribe(_ => bar.Update()).DisposeWith(bar._subscriptions);
        _ = work.Latest.Subscribe(_ => bar.ShowNotice()).DisposeWith(bar._subscriptions);
        return bar;
    }

    /// <summary>Reports whether an operation is running.</summary>
    /// <param name="items">Running operations.</param>
    /// <param name="wanted">Operation.</param>
    /// <returns>Whether it is one of them.</returns>
    private static bool Contains(IReadOnlyList<WorkItem> items, WorkItem? wanted)
    {
        foreach (var item in items)
        {
            if (ReferenceEquals(item, wanted))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Displays the latest message, as soon as no button of the earlier one is held.</summary>
    private void ShowNotice()
    {
        _noticed = Stopwatch.GetTimestamp();
        _messages.Run(() =>
        {
            if (_actions.IsVisible && _shown != _work.Latest.Value)
            {
                _aim.Renew();
                _keys.Renew(_actions);
            }

            _shown = _work.Latest.Value;
            _notice.Text = _shown.Text;
            ToolTip.SetTip(_notice, _shown.Text.Length == 0 ? null : _shown.Text);
            _ = Build.Paint(_notice, TextBlock.ForegroundProperty, _shown.IsError ? Palette.Danger : Palette.Muted);
            _errors.IsVisible = _shown.IsError;
            _actions.IsVisible = _shown.Text.Length != 0;
            Update();
        });
    }

    /// <summary>Displays progress and hides an old message.</summary>
    private void Update()
    {
        var isPassing = _work.Latest.Value is { IsError: false, Text.Length: > 0 };
        if (isPassing && Stopwatch.GetElapsedTime(_noticed) >= NoticeTime)
        {
            // Clearing the message calls this method again.
            _work.Report(string.Empty);
            return;
        }

        _timer.IsEnabled = isPassing || _work.Items.Value.Count != 0;
        _runningButtons.Run(ShowRunning);
        _rows.Run(FillList);
    }

    /// <summary>Displays the number of running operations and the newest one. The one whose Cancel button the user has reached stays while it runs.</summary>
    private void ShowRunning()
    {
        var items = _work.Items.Value;
        var newest = items.Count == 0 ? null : items[^1];
        var shown = _newest.IsAimedAt && Contains(items, _newest.Item) ? _newest.Item : newest;
        var isVisible = items.Count != 0 && items[0].Elapsed >= QuietTime;
        RenewRunning(shown is not null && !ReferenceEquals(shown, _newest.Item), isVisible, items.Count > 1);
        _running.IsVisible = isVisible;
        _all.IsVisible = items.Count > 1;
        _all.Content = $"{items.Count:N0} running";
        if (shown is not null)
        {
            _newest.Show(shown);
        }

        Arrange(_shown.Text.Length != 0);
    }

    /// <summary>Notices that the buttons of the running operations are about to change.</summary>
    /// <param name="isOther">Whether another operation is shown.</param>
    /// <param name="isVisible">Whether an operation is shown.</param>
    /// <param name="hasMore">Whether there are others that the list shows.</param>
    private void RenewRunning(bool isOther, bool isVisible, bool hasMore)
    {
        if (isOther || !isVisible)
        {
            _keys.Renew(_newest);
        }

        if (!hasMore)
        {
            _keys.Renew(_all);
        }

        // What appears in an empty bar takes the place of nothing. Otherwise, the buttons of the operation or of the message move.
        if (_running.IsVisible ? isOther || !isVisible : isVisible && _actions.IsVisible)
        {
            _aim.Renew();
        }
    }

    /// <summary>Puts the running operations beside the message, or above it when the window is too narrow for both.</summary>
    /// <param name="hasNotice">Whether there is a message.</param>
    private void Arrange(bool hasNotice)
    {
        var isStacked = hasNotice && _running.IsVisible && TopLevel.GetTopLevel(this)?.ClientSize.Width < NarrowWidth;
        DockPanel.SetDock(_running, isStacked ? Dock.Top : Dock.Right);
        Height = isStacked ? double.NaN : BarHeight;
        _isUsed = _running.IsVisible || hasNotice;
        IsVisible = KeepsPlace || _isUsed;
    }

    /// <summary>Opens the operation list.</summary>
    private void ShowAll()
    {
        FillList();
        _overview.ShowAt(_all);
    }

    /// <summary>Displays every operation in the list, newest first. Each one keeps its row.</summary>
    private void FillList()
    {
        var items = _work.Items.Value;
        for (var index = _list.Children.Count - 1; index >= 0; index--)
        {
            var row = (WorkRow)_list.Children[index];
            if (Contains(items, row.Item))
            {
                continue;
            }

            _rowsAim.Renew();
            RenewKeys(row);
            _list.Children.RemoveAt(index);
        }

        // New operations are always the last ones.
        while (_list.Children.Count < items.Count)
        {
            _rowsAim.Renew();
            var row = WorkRow.Create(Cancel);
            row.Show(items[_list.Children.Count]);
            _list.Children.Insert(0, row);
        }

        foreach (var child in _list.Children)
        {
            var row = (WorkRow)child;
            row.Show(row.Item!);
        }
    }

    /// <summary>Stops an operation. Its button cannot be used again, so the keyboard moves to another place, where a second press of the key must do nothing.</summary>
    /// <param name="row">Row of the operation.</param>
    private void Cancel(WorkRow row)
    {
        row.Item?.Cancel();
        RenewKeys(row);
        Update();
    }

    /// <summary>Notices that a row is about to give the keyboard away, to another row or to the window of the bar.</summary>
    /// <param name="row">Row of an operation.</param>
    private void RenewKeys(WorkRow row)
    {
        _keys.Renew(row);
        _rowKeys.Renew(row);
    }

    /// <summary>Removes the displayed message. One that has arrived while the button was held stays.</summary>
    private void Dismiss()
    {
        if (_work.Latest.Value == _shown)
        {
            _work.Report(string.Empty);
        }
    }

    /// <summary>Copies the message.</summary>
    /// <returns>Completion of the copy.</returns>
    private Task CopyAsync() => TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? clipboard.SetTextAsync(_shown.Text) : Task.CompletedTask;
}
