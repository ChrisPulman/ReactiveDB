// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Authentication;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Shows the rows of a query that another computer shares. It runs again by itself after an interruption.</summary>
internal sealed class OperationPage : IPage, IRowsOwner
{
    /// <summary>Kind of the page.</summary>
    internal const string Kind = "operation";

    /// <summary>Space around the line above the rows.</summary>
    private const double Margins = 8;

    /// <summary>Command of another feature that stores rows in a source.</summary>
    private const string CopyCommand = "copy-to";

    /// <summary>Time between two attempts to reach the server again.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(3);

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Remote database.</summary>
    private readonly LinkSession _session;

    /// <summary>Rows and messages.</summary>
    private readonly ResultView _results;

    /// <summary>Outcome of the latest run.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Runs the query.</summary>
    private readonly Button _run;

    /// <summary>Stops the query or the attempts to connect.</summary>
    private readonly Button _cancel;

    /// <summary>Updates the displayed connection lifecycle.</summary>
    private readonly IDisposable? _connectionState;

    /// <summary>Latest run, or null.</summary>
    private QueryRun? _current;

    /// <summary>Run whose rows are shown, which can be an earlier one while the server cannot be reached, or null.</summary>
    private QueryRun? _shown;

    /// <summary>Stops the attempts to reach the server, or null while there are none.</summary>
    private CancellationTokenSource? _waiting;

    /// <summary>Whether the page was closed.</summary>
    private bool _closed;

    /// <summary>Ends the active push observation.</summary>
    private CancellationTokenSource? _liveStop;

    /// <summary>Description of the live rows that are shown, or null before the first ones.</summary>
    private string? _liveStatus;

    /// <summary>Tracks observation completion before page disposal.</summary>
    private Task _liveTask = Task.CompletedTask;

    /// <summary>Initializes a new instance of the <see cref="OperationPage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Remote database.</param>
    /// <param name="item">Query.</param>
    /// <param name="key">Page identity.</param>
    internal OperationPage(AppShell shell, LinkSession session, CatalogItem item, string key)
    {
        _shell = shell;
        _session = session;
        Item = item;
        Key = key;
        Title = new(new(item.Name, session.Name));
        _results = ResultView.Create(session, shell.ResultPanes, shell.Work.Report);
        _run = Build.Action("Run again", "Ask for the rows again (F5)", Run);
        _cancel = Build.Action("Cancel", "Stop waiting for the answer (Esc)", Cancel);
        View = CreateLayout();
        _connectionState = session.ConnectionState?.Subscribe(state => Dispatcher.UIThread.Post(
            static payload =>
            {
                var (page, connectionState) = ((OperationPage, DatabaseLinkConnectionState))payload!;
                page.ShowConnectionState(connectionState);
            },
            (this, state)));
    }

    /// <inheritdoc/>
    public Control View { get; }

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public CatalogItem Item { get; }

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => [_results, _run];

    /// <inheritdoc/>
    public RowsOffer? Offer => _results.Selected is { Rows: not null } outcome ? new(Item.Name, _session, null, Item.Name, outcome.Rows) { IsComplete = outcome.IsWhole } : null;

    /// <summary>Gets the rows and messages.</summary>
    internal ResultView Results => _results;

    /// <summary>Gets the outcome of the latest run in one line.</summary>
    internal string Status => _status.Text ?? string.Empty;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _closed = true;
        _connectionState?.Dispose();
        StopWaiting();
        if (_liveStop is not null)
        {
            await _liveStop.CancelAsync();
        }

        await _liveTask;
        _liveStop?.Dispose();
        _results.Dispose();
        Title.Dispose();

        // The grid lets go of the rows first. Files and connections are then closed on a worker thread.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        if (_current is not null)
        {
            await _current.DisposeAsync().ConfigureAwait(false);
        }

        if (_shown is not null && !ReferenceEquals(_shown, _current))
        {
            await _shown.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _ = _results.Grid.IsEffectivelyVisible ? _results.Grid.Focus() : _run.Focus();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        switch (key)
        {
            case Avalonia.Input.Key.F5 when modifiers == KeyModifiers.None:
            {
                Run();
                return true;
            }

            case Avalonia.Input.Key.Escape when _cancel.IsEnabled:
            {
                Cancel();
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Asks the server for the rows, unless it is being asked already. A new page waits for this call.</summary>
    internal void Run()
    {
        if (_closed || _current is { Completion.IsCompleted: false })
        {
            return;
        }

        if (!_liveTask.IsCompleted)
        {
            return;
        }

        if (_session.CanWatch(Item.Name))
        {
            _liveStop?.Dispose();
            _liveStop = new();
            _liveStatus = null;
            _liveTask = WatchAsync(_liveStop.Token);
            return;
        }

        StopWaiting();
        var previous = _current;

        // This also runs without a click after an interruption, so it must never run a command.
        var run = new QueryRun(LinkSession.OpenQueries(_session), Item.Name, ExecutionOptions.Everything);
        _current = run;
        SetRunning($"Asking {_session.Name}…");
        _ = FinishAsync(run, previous);
    }

    /// <summary>Shows a connection interruption while keeping the last complete result visible.</summary>
    /// <param name="state">Current transport state. It can arrive later than the rows of the same connection.</param>
    internal void ShowConnectionState(DatabaseLinkConnectionState state)
    {
        if (_closed || _liveStop is not { IsCancellationRequested: false } || _liveTask.IsCompleted)
        {
            return;
        }

        if (state != DatabaseLinkConnectionState.Connected)
        {
            SetRunning($"Live query · {state}. Earlier rows remain visible.");
        }
        else if (_liveStatus is not null)
        {
            SetRunning(_liveStatus);
        }
    }

    /// <summary>Describes a run. A name that does not mean a query any more was not run.</summary>
    /// <param name="run">Run that has ended.</param>
    /// <returns>Text for the status.</returns>
    private static string Outcome(QueryRun run) => run.Failure is InputException ? "Not run" : RunText.Outcome(run);

    /// <summary>Shows each pushed snapshot through the existing result view.</summary>
    /// <param name="cancellationToken">Stops the live query.</param>
    /// <returns>The observation lifetime.</returns>
    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        SetRunning($"Connecting to {_session.Name} for live results…");
        try
        {
            await foreach (var observation in _session.WatchQueryAsync(Item.Name, cancellationToken))
            {
                if (_closed || cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                var previous = _current;
                var run = new QueryRun(new LinkSnapshotChannel(observation, _session.Find(Item.Name)?.Columns ?? []), Item.Name, ExecutionOptions.Everything);
                _current = run;
                await FinishAsync(run, previous);
                if (_closed || cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                _liveStatus = $"Live · version {observation.Version} · {RunText.Outcome(run)}";
                SetRunning(_liveStatus);
            }

            ShowEnd();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The user stopped the live query or closed the page.
        }
        catch (Exception exception)
        {
            if (!_closed && !cancellationToken.IsCancellationRequested)
            {
                KeepKeyboard(() =>
                {
                    SetStopped(ErrorText.For(exception));
                    _results.Show([], false);
                    _results.ShowError(ErrorText.Describe(exception, null), null);
                });
            }
        }
    }

    /// <summary>Tells the user that the server ended the live query, so that the rows are not taken for current ones.</summary>
    private void ShowEnd()
    {
        if (!_closed)
        {
            SetStopped("The shared query ended. Run again to resume.");
        }
    }

    /// <summary>Stops the query or the attempts to connect.</summary>
    private void Cancel()
    {
        _liveStop?.Cancel();
        _current?.Cancel();
        if (!_liveTask.IsCompleted || _session.CanWatch(Item.Name))
        {
            SetStopped("Live query stopped. Run again to resume.");
            return;
        }

        if (_waiting is null)
        {
            return;
        }

        StopWaiting();
        SetStopped($"{_session.Name} cannot be reached. Run the query again when it is available.");
    }

    /// <summary>Shows the outcome of a run.</summary>
    /// <param name="run">Run.</param>
    /// <param name="previous">Earlier run, or null.</param>
    /// <returns>Completion of the display.</returns>
    private async Task FinishAsync(QueryRun run, QueryRun? previous)
    {
        await run.Completion;
        var shown = _shown;
        if (!_closed)
        {
            KeepKeyboard(() => Show(run));
        }

        // The rows on the screen need their run. It ends with the page or after newer rows.
        foreach (var earlier in (QueryRun?[])[previous, ReferenceEquals(shown, previous) ? null : shown])
        {
            if (earlier is not null && !ReferenceEquals(earlier, _shown))
            {
                await Task.Run(() => earlier.DisposeAsync().AsTask());
            }
        }
    }

    /// <summary>Shows the rows or explains why there are none. While the server cannot be reached, the earlier rows stay as the user left them.</summary>
    /// <param name="run">Completed run.</param>
    private void Show(QueryRun run)
    {
        var hasRows = _shown is { Outcomes.Count: > 0 };
        if (hasRows && run.Failure is not null && !_session.IsReachable.Value)
        {
            _ = WaitAsync();
            return;
        }

        _shown = run;
        _results.Show(run.Outcomes, hasRows);
        if (run.Failure is { } failure)
        {
            if (_session.IsReachable.Value)
            {
                SetStopped(Outcome(run));
                _results.ShowError(ErrorText.Describe(failure, null), null);
                return;
            }

            _results.ShowMessage(ErrorText.For(failure));
            _ = WaitAsync();
            return;
        }

        var isLimited = run.Rows is { Count: > 0 } rows && rows.Count == _session.Find(Item.Name)?.Rows;
        SetStopped(isLimited ? $"{RunText.Outcome(run)}. The owner limits the rows of this query, so there may be more." : RunText.Outcome(run));
        if (run.Outcomes.Count == 0)
        {
            _results.ShowMessage(Status);
        }
    }

    /// <summary>Changes what is shown. A message can take the place of the rows, and then the keyboard goes from them to the first button.</summary>
    /// <param name="change">Change.</param>
    private void KeepKeyboard(Action change)
    {
        var hadKeyboard = FocusFinder.IsWithin(View);
        change();
        if (hadKeyboard && !FocusFinder.IsWithin(View))
        {
            Focus();
        }
    }

    /// <summary>Tries to reach the server until it answers, then runs the query again if it is still one.</summary>
    /// <returns>Completion of the attempts.</returns>
    private async Task WaitAsync()
    {
        var waiting = new CancellationTokenSource();
        _waiting = waiting;
        SetRunning($"{_session.Name} cannot be reached. The query runs again as soon as it answers.{(_shown is { Outcomes.Count: > 0 } ? " Until then, you see the earlier rows." : string.Empty)}");
        using var timer = new PeriodicTimer(RetryInterval);
        var wasRefused = false;
        try
        {
            while (await timer.WaitForNextTickAsync(waiting.Token))
            {
                switch (await Task.Run(() => TryAsync(waiting.Token), waiting.Token))
                {
                    case null:
                    {
                        StopWaiting();
                        Run();
                        await _shell.RefreshAsync(_session);
                        return;
                    }

                    case IOException:
                    {
                        break;
                    }

                    // A server that is just starting can close a connection too, so one refusal is not enough.
                    case AuthenticationException when !wasRefused:
                    {
                        wasRefused = true;
                        break;
                    }

                    case { } failure:
                    {
                        StopWaiting();
                        KeepKeyboard(() =>
                        {
                            SetStopped(failure is AuthenticationException ? $"{_session.Name} refused the connection" : $"{_session.Name} did not answer as expected");
                            _results.ShowError(ErrorText.Describe(failure, null), null);
                        });
                        return;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The user stopped waiting, or the page was closed.
        }
    }

    /// <summary>Tries to reach the server once.</summary>
    /// <param name="cancellationToken">Stops the attempt.</param>
    /// <returns>The failure, or null when the server answered.</returns>
    private async Task<Exception?> TryAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _session.ReconnectAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return error;
        }
    }

    /// <summary>Ends the attempts to reach the server.</summary>
    private void StopWaiting()
    {
        _waiting?.Cancel();
        _waiting?.Dispose();
        _waiting = null;
    }

    /// <summary>Shows that something is going on.</summary>
    /// <param name="text">What it is.</param>
    private void SetRunning(string text)
    {
        _status.Text = text;
        ToolTip.SetTip(_status, text);
        _cancel.IsEnabled = true;
    }

    /// <summary>Shows an outcome.</summary>
    /// <param name="text">Outcome.</param>
    private void SetStopped(string text)
    {
        _status.Text = text;
        ToolTip.SetTip(_status, text);
        var hadKeyboard = FocusFinder.IsWithin(_cancel);
        _cancel.IsEnabled = false;
        if (hadKeyboard)
        {
            Focus();
        }
    }

    /// <summary>
    /// Creates the line with the actions and the area of the rows. Both buttons always keep their places, so that a click or a key that comes a moment late cannot start what was just stopped.
    /// While the server is asked, "Run again" does nothing.
    /// </summary>
    /// <returns>The content.</returns>
    private DockPanel CreateLayout()
    {
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var actions = Build.Row(_run, _cancel);
        if (_shell.Commands.Find(CopyCommand) is { } copy)
        {
            actions.Children.Add(Build.Action("Save in a source…", "Store the rows in a table of any open source", () => _ = _shell.Commands.RunAsync(copy, new(_shell, _session, Item, this))));
        }

        var line = new DockPanel { HorizontalSpacing = Margins, Margin = new(Margins) };
        line.Children.Add(Build.Docked(actions, Dock.Left));
        line.Children.Add(_status);
        var top = new StackPanel();
        top.Children.Add(line);
        if (_session.Find(Item.Name)?.Description is { Length: > 0 } description)
        {
            top.Children.Add(new Border { Child = Build.Text(description, Palette.Muted), Padding = new(Margins, 0, Margins, Margins) });
        }

        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(top, Dock.Top));
        layout.Children.Add(_results);
        return layout;
    }
}
