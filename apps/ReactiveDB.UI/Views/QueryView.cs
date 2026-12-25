// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views;

/// <summary>A SQL editor with its results.</summary>
internal sealed class QueryView : UserControl, IAsyncDisposable
{
    /// <summary>Space around the status.</summary>
    private static readonly Thickness StatusMargin = new(12, 5);

    /// <summary>Space around the actions.</summary>
    private static readonly Thickness BarMargin = new(8, 6);

    /// <summary>Row limits offered by the editor. Zero fetches every row.</summary>
    private static readonly int[] Limits = [Settings.DefaultRowLimit, 10_000, 100_000, 0];

    /// <summary>Time between updates while rows arrive.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(80);

    /// <summary>Quiet period before a changed database is queried again.</summary>
    private static readonly TimeSpan LiveDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Data source.</summary>
    private readonly IDataSession _session;

    /// <summary>User preferences.</summary>
    private readonly SettingsStore _settings;

    /// <summary>SQL editor.</summary>
    private readonly TextBox _editor = new()
    {
        AcceptsReturn = true,
        AcceptsTab = true,
        FontFamily = Build.Monospace,
        FontSize = 13.5,
        TextWrapping = TextWrapping.NoWrap,
        VerticalContentAlignment = VerticalAlignment.Top,
        BorderThickness = default,
        CornerRadius = default,
        Padding = new(12, 10),
        PlaceholderText = "Write a statement, then press F5",
    };

    /// <summary>Outcome text.</summary>
    private readonly TextBlock _status = Build.Label("Ready", Palette.Muted);

    /// <summary>Subscriptions owned by the view.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Updates rows and time while a query runs.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = RefreshInterval };

    /// <summary>Starts a query.</summary>
    private Button? _run;

    /// <summary>Stops a query.</summary>
    private Button? _cancel;

    /// <summary>Repeats the query after changes.</summary>
    private ToggleSwitch? _live;

    /// <summary>Current or latest execution.</summary>
    private QueryRun? _current;

    /// <summary>Rows already attached to the grid.</summary>
    private ResultBuffer? _shown;

    /// <summary>Initializes a new instance of the <see cref="QueryView"/> class.</summary>
    /// <param name="session">Data source.</param>
    /// <param name="settings">Preferences.</param>
    /// <param name="results">Result view owned by this view.</param>
    private QueryView(IDataSession session, SettingsStore settings, ResultView results)
    {
        _session = session;
        _settings = settings;
        Results = results;
    }

    /// <summary>Gets the data source.</summary>
    internal IDataSession Session => _session;

    /// <summary>Gets the results.</summary>
    internal ResultView Results { get; }

    /// <summary>Gets or sets the script.</summary>
    internal string Sql
    {
        get => _editor.Text ?? string.Empty;
        set => _editor.Text = value;
    }

    /// <summary>Gets the latest execution.</summary>
    internal QueryRun? Current => _current;

    /// <summary>Gets or sets the action that refreshes the explorer after a catalog change.</summary>
    internal Action? CatalogChanged { get; set; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _timer.Stop();
        _subscriptions.Dispose();
        Results.Dispose();
        await (_current?.DisposeAsync() ?? ValueTask.CompletedTask);
    }

    /// <summary>Creates an editor.</summary>
    /// <param name="session">Data source.</param>
    /// <param name="settings">Preferences.</param>
    /// <param name="work">Receives copy results.</param>
    /// <param name="actions">Delegated actions.</param>
    /// <returns>The view.</returns>
    internal static QueryView Create(IDataSession session, SettingsStore settings, WorkTracker work, QueryActions actions)
    {
        var view = new QueryView(session, settings, ResultView.Create(work.Report));
        view.Content = view.CreateLayout(actions);
        _ = view.Results.Grid.Opened.Subscribe(cell => actions.Inspect(cell.Name, CellText.Format(cell.Value))).DisposeWith(view._subscriptions);
        view._timer.Tick += (_, _) => view.ShowProgress();
        view._editor.AddHandler(KeyDownEvent, view.OnEditorKey, RoutingStrategies.Tunnel);
        AutomationProperties.SetName(view._editor, "SQL editor");
        if (session.Changes is { } changes)
        {
            _ = changes.Throttle(LiveDelay).ObserveOn(AvaloniaScheduler.Instance).Subscribe(_ => view.RunLive()).DisposeWith(view._subscriptions);
        }

        return view;
    }

    /// <summary>Runs the selection, or the whole script. A running query is left to finish or be canceled first.</summary>
    internal void Run()
    {
        var sql = string.IsNullOrWhiteSpace(_editor.SelectedText) ? Sql : _editor.SelectedText;
        Start(sql);
    }

    /// <summary>Requests cancellation and says so at once.</summary>
    internal void Cancel()
    {
        if (_current is not { Phase.Value: RunPhase.Running } run)
        {
            return;
        }

        run.Cancel();
        _status.Text = "Canceling…";
    }

    /// <summary>Moves the keyboard to the editor.</summary>
    internal void FocusEditor() => _ = _editor.Focus();

    /// <summary>Describes a row limit.</summary>
    /// <param name="limit">Rows, or zero.</param>
    /// <returns>Display text.</returns>
    private static string LimitText(int limit) => limit == 0 ? "All rows" : $"First {limit:N0}";

    /// <summary>Formats a duration.</summary>
    /// <param name="elapsed">Duration.</param>
    /// <returns>Milliseconds or seconds.</returns>
    private static string TimeText(TimeSpan elapsed) => elapsed.TotalSeconds < 1 ? $"{elapsed.TotalMilliseconds:N0} ms" : $"{elapsed.TotalSeconds:N1} s";

    /// <summary>Describes a finished execution.</summary>
    /// <param name="run">Execution.</param>
    /// <returns>Status text.</returns>
    private static string Outcome(QueryRun run)
    {
        var time = TimeText(run.Elapsed);
        return run switch
        {
            { Phase.Value: RunPhase.Failed } => $"Failed after {time}",
            { Phase.Value: RunPhase.Canceled } => $"Canceled after {time}, {run.Buffer?.Count ?? 0:N0} rows received",
            { Buffer: null } => $"{run.Affected:N0} rows changed in {time}",
            { Truncated: true } => $"First {run.Buffer.Count:N0} rows in {time}. More are available: raise the limit or export.",
            _ => $"{run.Buffer.Count:N0} rows in {time}",
        };
    }

    /// <summary>Starts an execution and shows it immediately.</summary>
    /// <param name="sql">Script.</param>
    private void Start(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql) || _current is { Phase.Value: RunPhase.Running })
        {
            return;
        }

        if (_current is { } previous)
        {
            _ = previous.DisposeAsync().AsTask();
        }

        _shown = null;
        var run = new QueryRun(_session, sql, _settings.State.Value.RowLimit);
        _current = run;
        SetRunning(true);
        ShowProgress();
        _timer.Start();
        _ = FinishAsync(run);
    }

    /// <summary>Repeats the latest read after a commit.</summary>
    private void RunLive()
    {
        if (_live is { IsChecked: true } && _current is { } run && SqlScript.IsReadOnly(run.Sql))
        {
            Start(run.Sql);
        }
    }

    /// <summary>Shows the outcome when the worker finishes.</summary>
    /// <param name="run">Execution.</param>
    /// <returns>Completion of the update.</returns>
    private async Task FinishAsync(QueryRun run)
    {
        await run.Completion;
        if (!ReferenceEquals(run, _current))
        {
            return;
        }

        _timer.Stop();
        SetRunning(false);
        ShowRows(run);
        _status.Text = Outcome(run);
        if (run.Phase.Value is RunPhase.Failed)
        {
            Results.ShowMessage(run.Error ?? string.Empty, true);
        }
        else if (run.Buffer is null or { Columns.Current.Length: 0 })
        {
            Results.ShowMessage(run.Buffer is null ? _status.Text : "The query returned no rows.", false);
        }

        if (run.Phase.Value is RunPhase.Completed && SqlScript.ChangesCatalog(run.Sql))
        {
            CatalogChanged?.Invoke();
        }
    }

    /// <summary>Updates the running status and displays new rows.</summary>
    private void ShowProgress()
    {
        if (_current is not { } run)
        {
            return;
        }

        ShowRows(run);
        var action = run.IsCanceling ? "Canceling" : "Running";
        _status.Text = $"{action}… {run.Buffer?.Count ?? 0:N0} rows, {TimeText(run.Elapsed)}";
    }

    /// <summary>Attaches or extends the displayed rows. Earlier results stay visible until new rows arrive.</summary>
    /// <param name="run">Execution.</param>
    private void ShowRows(QueryRun run)
    {
        if (run.Buffer is not { Columns.Current.Length: > 0 } buffer)
        {
            return;
        }

        if (ReferenceEquals(buffer, _shown))
        {
            Results.Grid.Update();
            return;
        }

        _shown = buffer;
        Results.Show(buffer);
    }

    /// <summary>Changes which actions are available.</summary>
    /// <param name="running">Whether a query is running.</param>
    private void SetRunning(bool running)
    {
        _run!.IsEnabled = !running;
        _cancel!.IsEnabled = running;
    }

    /// <summary>Handles editor shortcuts.</summary>
    /// <param name="sender">Editor.</param>
    /// <param name="e">Key details.</param>
    private void OnEditorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0)
        {
            return;
        }

        Run();
        e.Handled = true;
    }

    /// <summary>Arranges the editor above its results.</summary>
    /// <param name="actions">Delegated actions.</param>
    /// <returns>The layout.</returns>
    private Grid CreateLayout(QueryActions actions)
    {
        const int splitterRow = 2;
        const int resultRow = 3;
        const int statusRow = 4;
        var layout = new Grid { RowDefinitions = new("Auto,2*,4,3*,Auto") };
        layout.Children.Add(CreateBar(actions));
        layout.Children.Add(Build.Placed(_editor, 1, 0));
        layout.Children.Add(Build.Placed(Build.Paint(new GridSplitter { ResizeDirection = GridResizeDirection.Rows }, BackgroundProperty, Palette.Line), splitterRow, 0));
        layout.Children.Add(Build.Placed(Results, resultRow, 0));
        _status.Margin = StatusMargin;
        layout.Children.Add(Build.Placed(_status, statusRow, 0));
        return layout;
    }

    /// <summary>Creates the actions above the editor.</summary>
    /// <param name="actions">Delegated actions.</param>
    /// <returns>The bar.</returns>
    private WrapPanel CreateBar(QueryActions actions)
    {
        _run = Build.Action("Run", "Run the selection or the whole script (F5)", Run);
        _run.Classes.Add("accent");
        _cancel = Build.Action("Cancel", "Stop the running query (Esc)", Cancel);
        _cancel.IsEnabled = false;
        var selected = Math.Max(0, Array.IndexOf(Limits, _settings.State.Value.RowLimit));
        var limit = new ComboBox { VerticalAlignment = VerticalAlignment.Stretch, ItemsSource = Array.ConvertAll(Limits, LimitText), SelectedIndex = selected };
        AutomationProperties.SetName(limit, "Row limit");
        ToolTip.SetTip(limit, "Rows fetched into the grid. Exports always contain every row.");
        limit.SelectionChanged += (_, _) => _settings.Update(settings => settings with { RowLimit = Limits[limit.SelectedIndex] });
        var bar = new WrapPanel { Margin = BarMargin, ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        bar.Children.AddRange([_run, _cancel, limit, Build.Action("Export…", "Save every row of this query to a file", () => actions.Export(this))]);
        if (_session.CanImport)
        {
            bar.Children.Add(Build.Action("Import…", "Create a table from a data file", actions.Import));
        }

        if (_session.Changes is not null)
        {
            _live = new() { OnContent = "Live", OffContent = "Live" };
            ToolTip.SetTip(_live, "Run the query again whenever the database changes");
            bar.Children.Add(_live);
        }

        return bar;
    }
}
