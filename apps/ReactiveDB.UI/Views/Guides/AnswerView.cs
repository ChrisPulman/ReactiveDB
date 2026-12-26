// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Runs the query that the choices of the user stand for, and shows its rows, its meaning and its SQL.</summary>
internal sealed class AnswerView : UserControl, IAsyncDisposable
{
    /// <summary>Largest height of the SQL.</summary>
    private const double SqlHeight = 150;

    /// <summary>Largest number of lines of the meaning. The tooltip has all of it.</summary>
    private const int MeaningLines = 3;

    /// <summary>Smallest height of the status, so that the rows do not move when the button beside it appears.</summary>
    private const double StatusHeight = 30;

    /// <summary>Quiet period before changed choices are answered.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    /// <summary>Time between updates while a query runs.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Space around the texts.</summary>
    private static readonly Thickness TextMargin = new(12, 8, 12, 2);

    /// <summary>Space around the actions.</summary>
    private static readonly Thickness BarMargin = new(8, 6);

    /// <summary>Space around the status.</summary>
    private static readonly Thickness StatusMargin = new(12, 1);

    /// <summary>Execution scope of the page.</summary>
    private readonly IQueryChannel _channel;

    /// <summary>Largest number of rows of an answer.</summary>
    private readonly int _limit;

    /// <summary>Describes the answer in words.</summary>
    private readonly TextBlock _meaning = Build.Text(string.Empty);

    /// <summary>Explains why the answer can be wrong.</summary>
    private readonly TextBlock _warning = Build.Text(string.Empty, Palette.Danger);

    /// <summary>Describes the execution.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Written SQL.</summary>
    private readonly TextBox _sql = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        FontFamily = Build.Monospace,
        TextWrapping = TextWrapping.Wrap,
        MaxHeight = SqlHeight,
        BorderThickness = default,
        CornerRadius = default,
        IsVisible = false,
    };

    /// <summary>Waits until the choices stop changing.</summary>
    private readonly DispatcherTimer _delay = new() { Interval = Pause };

    /// <summary>Updates the status while a query runs.</summary>
    private readonly DispatcherTimer _refresh = new() { Interval = RefreshInterval };

    /// <summary>Stops a query. It is after the status, so that neither the actions nor the text move when it appears or disappears.</summary>
    private readonly Button _cancel;

    /// <summary>Waits while this button is held down.</summary>
    private readonly PressGuard _guard;

    /// <summary>Query to run next, or null.</summary>
    private string? _wanted;

    /// <summary>Execution in progress or the latest one.</summary>
    private QueryRun? _current;

    /// <summary>Execution whose rows are visible.</summary>
    private QueryRun? _shown;

    /// <summary>Whether a query runs, so that the next one has to wait.</summary>
    private bool _isBusy;

    /// <summary>Whether the view was closed.</summary>
    private bool _isClosed;

    /// <summary>Completion of all executions.</summary>
    private Task _working = Task.CompletedTask;

    /// <summary>Initializes a new instance of the <see cref="AnswerView"/> class.</summary>
    /// <param name="session">Source.</param>
    /// <param name="limit">Largest number of rows.</param>
    /// <param name="results">Rows of the answer.</param>
    private AnswerView(IDataSession session, int limit, ResultView results)
    {
        _channel = session.OpenChannel();
        _limit = limit;
        Results = results;
        _cancel = Build.Action("Cancel", "Stop the running query (Esc)", () => _ = Cancel());
        _guard = PressGuard.Create(_cancel);
    }

    /// <summary>Gets or sets the action called after the latest query has ended.</summary>
    internal Action<QueryRun>? Answered { get; set; }

    /// <summary>Gets or sets the action that moves the keyboard to the choices, when nothing in this view accepts it any more.</summary>
    internal Action? Leave { get; set; }

    /// <summary>Gets the rows of the answer.</summary>
    internal ResultView Results { get; }

    /// <summary>Gets the actions above the rows. Pages add their own.</summary>
    internal WrapPanel Actions { get; } = new() { Margin = BarMargin, ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Gets the latest query, or an empty string while the choices are not complete.</summary>
    internal string Sql { get; private set; } = string.Empty;

    /// <summary>Gets the latest execution, or null.</summary>
    internal QueryRun? Current => _current;

    /// <summary>Gets a value indicating whether the rows on the screen belong to the latest query.</summary>
    internal bool IsAnswered => !_isBusy && _wanted is null && _shown is { Phase.Value: RunPhase.Completed } shown && shown.Sql == Sql;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _isClosed = true;
        _wanted = null;
        _delay.Stop();
        _refresh.Stop();
        Results.Dispose();
        _current?.Cancel();
        await _working;
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        if (_shown is not null && !ReferenceEquals(_shown, _current))
        {
            await _shown.DisposeAsync().ConfigureAwait(false);
        }

        if (_current is not null)
        {
            await _current.DisposeAsync().ConfigureAwait(false);
        }

        await _channel.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Creates the view.</summary>
    /// <param name="session">Source.</param>
    /// <param name="panes">Views offered beside the grid, such as a chart.</param>
    /// <param name="work">Receives copy results.</param>
    /// <param name="limit">Largest number of rows.</param>
    /// <returns>The view.</returns>
    internal static AnswerView Create(IDataSession session, IReadOnlyList<ResultPane> panes, WorkTracker work, int limit)
    {
        var view = new AnswerView(session, limit, ResultView.Create(session, panes, work.Report));
        view.Results.Grid.Moments.Writer = static (_, value) => CellNumber.Rounded(value);
        view._delay.Tick += (_, _) => view.Start();
        view._refresh.Tick += (_, _) => view.ShowProgress();
        view._meaning.Margin = TextMargin;
        view._meaning.MaxLines = MeaningLines;
        view._meaning.TextTrimming = TextTrimming.CharacterEllipsis;
        view._meaning[!ToolTip.TipProperty] = view._meaning[!TextBlock.TextProperty];
        view._status[!ToolTip.TipProperty] = view._status[!TextBlock.TextProperty];
        view._warning.Margin = TextMargin;
        view._warning.IsVisible = false;
        view._cancel.IsVisible = false;
        AutomationProperties.SetName(view._sql, "SQL of the answer");
        AutomationProperties.SetLiveSetting(view._meaning, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(view._warning, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(view._status, AutomationLiveSetting.Polite);
        var show = new ToggleButton { Content = "Show SQL" };
        ToolTip.SetTip(show, "Show the SQL that produces the answer");
        show.IsCheckedChanged += (_, _) => view._sql.IsVisible = show.IsChecked is true;
        view.Actions.Children.Add(show);

        view._status.VerticalAlignment = VerticalAlignment.Center;
        view.Results.Panel.Summary.VerticalAlignment = VerticalAlignment.Center;
        var status = new DockPanel { Margin = StatusMargin, MinHeight = StatusHeight, HorizontalSpacing = Build.Gap };
        status.Children.AddRange([Build.Docked(view.Results.Panel.Summary, Dock.Right), Build.Docked(view._cancel, Dock.Right), view._status]);
        var line = Build.Paint(new Border { Child = view._sql, BorderThickness = new(0, 1, 0, 1) }, Border.BorderBrushProperty, Palette.Line);
        line[!IsVisibleProperty] = view._sql[!IsVisibleProperty];
        var layout = new DockPanel();
        layout.Children.AddRange(
        [
            Build.Docked(view._meaning, Dock.Top),
            Build.Docked(view._warning, Dock.Top),
            Build.Docked(view.Actions, Dock.Top),
            Build.Docked(status, Dock.Bottom),
            Build.Docked(line, Dock.Bottom),
            view.Results,
        ]);
        view.Content = layout;
        return view;
    }

    /// <summary>Shows why the answer can be wrong, until the next choice.</summary>
    /// <param name="text">Explanation with what to do, or null.</param>
    internal void Warn(string? text)
    {
        _warning.Text = text;
        _warning.IsVisible = text is not null;
    }

    /// <summary>Answers changed choices after a short pause.</summary>
    /// <param name="meaning">What the choices stand for.</param>
    /// <param name="sql">Query that only reads.</param>
    /// <param name="runs">Whether to run the query, instead of waiting for <see cref="Run"/>.</param>
    /// <param name="shown">SQL to show instead of the query, such as the change that the query previews, or null.</param>
    internal void Ask(string meaning, string sql, bool runs = true, string? shown = null)
    {
        _meaning.Text = meaning.Length == 0 ? meaning : $"{char.ToUpper(meaning[0], System.Globalization.CultureInfo.CurrentCulture)}{meaning[1..]}";
        var changed = sql != Sql;
        Sql = sql;
        _sql.Text = shown ?? sql;
        Actions.IsVisible = true;
        if (!runs)
        {
            Hold(changed);
            return;
        }

        if (!changed && _wanted is null && _shown?.Sql == sql)
        {
            return;
        }

        _wanted = sql;
        _current?.Cancel();
        _delay.Stop();
        _delay.Start();
    }

    /// <summary>Explains why there is no answer yet.</summary>
    /// <param name="meaning">What the choices stand for.</param>
    /// <param name="hint">What to choose next.</param>
    internal void Wait(string meaning, string hint)
    {
        _meaning.Text = meaning;
        Sql = string.Empty;
        _sql.Text = string.Empty;
        KeepKeyboard(() => Actions.IsVisible = false);
        Clear(hint);
    }

    /// <summary>Shows what a query needs instead of its failure.</summary>
    /// <param name="text">Explanation with what to do.</param>
    internal void Explain(string text)
    {
        _status.Text = string.Empty;
        KeepKeyboard(() => Results.ShowMessage(text));
    }

    /// <summary>Runs the latest query at once, even when its rows are already visible.</summary>
    internal void Run()
    {
        if (Sql.Length == 0)
        {
            return;
        }

        _wanted = Sql;
        Start();
    }

    /// <summary>Stops a running query.</summary>
    /// <returns>Whether a query was running.</returns>
    internal bool Cancel()
    {
        if (!_isBusy)
        {
            return false;
        }

        _wanted = null;
        _current?.Cancel();
        ShowProgress();
        return true;
    }

    /// <summary>Changes what is visible. When the control with the keyboard cannot be used any more, the rows have it next, or the text that explains why there are none, or the choices.</summary>
    /// <param name="change">Change.</param>
    internal void KeepKeyboard(Action change)
    {
        var hadKeyboard = FocusFinder.IsWithin(this);
        change();
        if (!hadKeyboard || FocusFinder.Current(this) is not (null or TopLevel))
        {
            return;
        }

        UpdateLayout();
        if (!(Results.Grid.IsEffectivelyVisible && Results.Grid.Focus()) && !FocusFinder.Focus(Results) && !FocusFinder.Focus(this))
        {
            Leave?.Invoke();
        }
    }

    /// <summary>Reports whether two answers have the same columns, so that widths and the selected view can stay.</summary>
    /// <param name="run">New answer.</param>
    /// <param name="previous">Earlier answer, or null.</param>
    /// <returns>Whether the names are equal.</returns>
    private static bool HasSameColumns(QueryRun run, QueryRun? previous) =>
        previous?.Rows is { } old && run.Rows is { } rows && rows.Columns.Current.AsSpan().SequenceEqual(old.Columns.Current);

    /// <summary>Hides the button that stops a query, unless another query has started.</summary>
    private void HideCancel()
    {
        if (!_isBusy)
        {
            KeepKeyboard(() => _cancel.IsVisible = false);
        }
    }

    /// <summary>Waits until the user starts a query that can take a while.</summary>
    /// <param name="changed">Whether the visible rows belong to another query.</param>
    private void Hold(bool changed)
    {
        if (changed)
        {
            Clear("The table is large, so the answer can take a while. Press F5 to start.");
        }
    }

    /// <summary>Stops the query and shows a text instead of rows.</summary>
    /// <param name="text">Text.</param>
    private void Clear(string text)
    {
        _delay.Stop();
        _wanted = null;
        _current?.Cancel();
        Explain(text);
        Release();
    }

    /// <summary>Starts the wanted query, after the running one has ended.</summary>
    private void Start()
    {
        _delay.Stop();
        if (_isBusy || _isClosed || _wanted is null)
        {
            return;
        }

        _isBusy = true;
        _working = WorkAsync();
    }

    /// <summary>Runs queries until none is wanted. The view can be used again afterwards, whatever happens.</summary>
    /// <returns>Completion of the queries.</returns>
    private async Task WorkAsync()
    {
        try
        {
            _refresh.Start();
            _cancel.IsVisible = true;
            while (_wanted is { } sql && !_isClosed)
            {
                _wanted = null;
                await AnswerAsync(sql);
            }
        }
        finally
        {
            _refresh.Stop();
            _isBusy = false;
            _guard.Run(HideCancel);
        }
    }

    /// <summary>Runs a query and shows its answer, or why there is none.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Completion of the display.</returns>
    private async Task AnswerAsync(string sql)
    {
        try
        {
            if (_current is { } previous && !ReferenceEquals(previous, _shown))
            {
                await previous.DisposeAsync();
            }

            var run = new QueryRun(_channel, sql, new(_limit));
            _current = run;
            ShowProgress();
            await run.Completion;
            if (_isClosed || _wanted is not null)
            {
                return;
            }

            KeepKeyboard(() => ShowOutcome(run));
            Answered?.Invoke(run);
        }
        catch (Exception error)
        {
            if (!_isClosed)
            {
                Explain(ErrorText.For(error));
            }
        }
    }

    /// <summary>Shows the rows or the failure of a finished query.</summary>
    /// <param name="run">Finished execution.</param>
    private void ShowOutcome(QueryRun run)
    {
        _status.Text = run is { Phase.Value: RunPhase.Completed, Outcomes: [{ Truncated: true }] }
            ? $"The first {StatusText.Rows(_limit)} in {StatusText.Duration(run.Elapsed)}. Open in editor to read all of them."
            : RunText.Outcome(run);
        if (run.Phase.Value is not RunPhase.Completed)
        {
            if (run.Failure is { } failure && run.Phase.Value is RunPhase.Failed)
            {
                Results.ShowError(ErrorText.Describe(failure, run.Sql), null);
            }

            if (run.Phase.Value is RunPhase.Canceled && _shown?.Sql != run.Sql)
            {
                // The visible rows belong to earlier choices.
                Results.ShowMessage("The query was stopped. Press F5 to start it again.");
                Release();
            }

            return;
        }

        var replaced = ReferenceEquals(run, _shown) ? null : _shown;
        _shown = run;
        Results.Show(run.Outcomes, HasSameColumns(run, replaced));
        _ = replaced?.DisposeAsync().AsTask();
    }

    /// <summary>Releases the rows that are no longer visible.</summary>
    private void Release()
    {
        var shown = _shown;
        _shown = null;
        if (shown is not null && !ReferenceEquals(shown, _current))
        {
            _ = shown.DisposeAsync().AsTask();
        }
    }

    /// <summary>Describes the running query.</summary>
    private void ShowProgress()
    {
        if (_isBusy && _current is { } run)
        {
            _status.Text = RunText.Progress(run);
        }
    }
}
