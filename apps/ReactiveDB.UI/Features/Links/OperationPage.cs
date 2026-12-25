// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Authentication;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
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

    /// <summary>Latest run, or null.</summary>
    private QueryRun? _current;

    /// <summary>Stops the attempts to reach the server, or null while there are none.</summary>
    private CancellationTokenSource? _waiting;

    /// <summary>Whether the page was closed.</summary>
    private bool _closed;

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
    public RowsOffer? Offer => _results.Selected is { Rows: not null } outcome ? new(Item.Name, _session, null, Item.Name, outcome.Rows) { IsComplete = outcome.Duration is not null } : null;

    /// <summary>Gets the rows and messages.</summary>
    internal ResultView Results => _results;

    /// <summary>Gets the outcome of the latest run in one line.</summary>
    internal string Status => _status.Text ?? string.Empty;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _closed = true;
        StopWaiting();
        _results.Dispose();
        Title.Dispose();

        // The grid lets go of the rows first. Files and connections are then closed on a worker thread.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        if (_current is not null)
        {
            await _current.DisposeAsync().ConfigureAwait(false);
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

            case Avalonia.Input.Key.Escape when _cancel.IsVisible:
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

        StopWaiting();
        var previous = _current;
        var run = new QueryRun(_session.OpenChannel(), Item.Name, ExecutionOptions.Everything);
        _current = run;
        SetRunning($"Asking {_session.Name}…");
        _ = FinishAsync(run, previous);
    }

    /// <summary>Stops the query or the attempts to connect.</summary>
    private void Cancel()
    {
        _current?.Cancel();
        if (_waiting is null)
        {
            return;
        }

        StopWaiting();
        SetStopped($"{_session.Name} cannot be reached. Run the query again when it is available.");
    }

    /// <summary>Shows the outcome of a run.</summary>
    /// <param name="run">Run.</param>
    /// <param name="previous">Earlier run, whose rows stay visible until the new ones have arrived.</param>
    /// <returns>Completion of the display.</returns>
    private async Task FinishAsync(QueryRun run, QueryRun? previous)
    {
        await run.Completion;
        if (!_closed)
        {
            Show(run, previous is { Outcomes.Count: > 0 });
        }

        if (previous is not null)
        {
            await Task.Run(() => previous.DisposeAsync().AsTask());
        }
    }

    /// <summary>Shows the rows or explains why there are none.</summary>
    /// <param name="run">Completed run.</param>
    /// <param name="keepView">Whether the position and the widths of the columns stay.</param>
    private void Show(QueryRun run, bool keepView)
    {
        _results.Show(run.Outcomes, keepView);
        if (run.Failure is { } failure)
        {
            if (_session.IsReachable.Value)
            {
                SetStopped(RunText.Outcome(run));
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

    /// <summary>Tries to reach the server until it answers, then runs the query again.</summary>
    /// <returns>Completion of the attempts.</returns>
    private async Task WaitAsync()
    {
        var waiting = new CancellationTokenSource();
        _waiting = waiting;
        SetRunning($"{_session.Name} cannot be reached. The query runs again as soon as it answers.");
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
                        SetStopped(failure is AuthenticationException ? $"{_session.Name} refused the connection" : $"{_session.Name} did not answer as expected");
                        _results.ShowError(ErrorText.Describe(failure, null), null);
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
        _run.IsVisible = false;
        _cancel.IsVisible = true;
    }

    /// <summary>Shows an outcome.</summary>
    /// <param name="text">Outcome.</param>
    private void SetStopped(string text)
    {
        _status.Text = text;
        ToolTip.SetTip(_status, text);
        _run.IsVisible = true;
        _cancel.IsVisible = false;
    }

    /// <summary>Creates the line with the actions and the area of the rows.</summary>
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
