// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views.Code;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>A SQL editor with its results.</summary>
internal sealed class QueryView : UserControl, IAsyncDisposable
{
    /// <summary>Rows kept while a query runs again after every change.</summary>
    internal const int MaximumLiveRows = 10_000;

    /// <summary>Longest value shown in full.</summary>
    internal const int MaximumValueLength = 100_000;

    /// <summary>Opacity of earlier results while a script runs that has returned nothing yet.</summary>
    private const double EarlierOpacity = 0.45;

    /// <summary>Status after a script was stopped before it started.</summary>
    private const string NotStarted = "Not started";

    /// <summary>Space around the status.</summary>
    private static readonly Thickness StatusMargin = new(12, 5);

    /// <summary>Time between updates while rows arrive.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(80);

    /// <summary>Time without a row before the earlier results look out of date. Fast queries replace them without this change.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(400);

    /// <summary>Shortest time between two live runs, however often the database changes.</summary>
    private static readonly TimeSpan LiveInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>Delegated actions.</summary>
    private readonly QueryActions _actions;

    /// <summary>SQL editor with its find bar.</summary>
    private readonly CodePanel _code;

    /// <summary>Finds and marks the statement at the caret.</summary>
    private readonly CodeStatementMarker _marker;

    /// <summary>Outcome text.</summary>
    private readonly TextBlock _status = Build.Label("Ready", Palette.Muted);

    /// <summary>Subscriptions owned by the view.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Updates rows and time while a query runs.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = RefreshInterval };

    /// <summary>Ends questions of the application when the view closes.</summary>
    private readonly CancellationTokenSource _ending = new();

    /// <summary>Ignores a key that was meant for a button or for rows that have just disappeared.</summary>
    private readonly KeyGuard _keys;

    /// <summary>Text of the current or latest execution.</summary>
    private QueryScript _script = new(string.Empty, -1);

    /// <summary>Execution whose results are displayed. It stays until the next one has something to show.</summary>
    private QueryRun? _shown;

    /// <summary>What is running, or null for a whole script.</summary>
    private string? _part;

    /// <summary>End of other work in the execution scope, which runs one thing at a time.</summary>
    private Task _using = Task.CompletedTask;

    /// <summary>Stops a script that did not start yet, or null while none is prepared.</summary>
    private CancellationTokenSource? _stopping;

    /// <summary>Course of events of the script that is prepared, or null.</summary>
    private object? _preparing;

    /// <summary>Repetition that makes room for a script of the user. Its outcome is not shown.</summary>
    private QueryRun? _replaced;

    /// <summary>Whether the database changed while a query was running.</summary>
    private bool _changed;

    /// <summary>Whether the present execution repeats the latest one after a change.</summary>
    private bool _repeating;

    /// <summary>One after the view was closed.</summary>
    private int _closed;

    /// <summary>Initializes a new instance of the <see cref="QueryView"/> class.</summary>
    /// <param name="session">Data source.</param>
    /// <param name="settings">Preferences for new editors.</param>
    /// <param name="results">Result view owned by this view.</param>
    /// <param name="actions">Delegated actions.</param>
    private QueryView(IDataSession session, SettingsStore settings, ResultView results, QueryActions actions)
    {
        Session = session;
        Results = results;
        RowLimit = settings.State.Value.RowLimit;
        _actions = actions;
        Channel = session.OpenChannel();
        _code = CodePanel.Create(CodeSyntax.For(session), settings);
        _marker = CodeStatementMarker.Create(_code.Editor);
        Assistant = CodeAssistant.Create(_code.Editor, session, () => Schema);
        _code.AddPopups(Assistant.Views);
        _keys = KeyGuard.Create(this);
    }

    /// <summary>Gets the data source.</summary>
    internal IDataSession Session { get; }

    /// <summary>Gets the SQL editor.</summary>
    internal CodeEditor Editor => _code.Editor;

    /// <summary>Gets the help while SQL is written.</summary>
    internal CodeAssistant Assistant { get; }

    /// <summary>Gets or sets the time that people need to notice that the keyboard has moved away from a button that cannot be used any more.</summary>
    internal TimeSpan ReactionTime
    {
        get => _keys.ReactionTime;
        set => _keys.ReactionTime = value;
    }

    /// <summary>Gets the results.</summary>
    internal ResultView Results { get; }

    /// <summary>Gets or sets the rows fetched from each result by this editor, or zero for all.</summary>
    internal int RowLimit { get; set; }

    /// <summary>Gets or sets the script. A new script can be undone like other changes.</summary>
    internal string Sql
    {
        get => Editor.Buffer.Text.ToString();
        set => Editor.Buffer.Replace(default, Editor.Buffer.Text.End, value);
    }

    /// <summary>Gets the current or latest execution.</summary>
    internal QueryRun? Current { get; private set; }

    /// <summary>Gets the selected part of the script, or the whole script.</summary>
    internal string Statement => Editor.Buffer.Selected is { } selected && !string.IsNullOrWhiteSpace(selected) ? selected : Sql;

    /// <summary>Gets a signal raised after the outcome of a script was shown.</summary>
    internal Signal<QueryRun> Finished { get; } = new();

    /// <summary>Gets or sets the schema in which names are searched, or null for the default one.</summary>
    internal string? Schema { get; set; }

    /// <summary>Gets the execution scope of this editor. It runs one script at a time.</summary>
    internal IQueryChannel Channel { get; }

    /// <summary>Gets the actions above the editor.</summary>
    internal QueryBar Bar => field ??= new(this, _actions);

    /// <summary>Gets the latest script as it was written, without the values of its parameters.</summary>
    internal string LastSql => _script.Sql;

    /// <summary>Gets the values of the parameters of the latest script, or null.</summary>
    internal IReadOnlyDictionary<string, object?>? Parameters => _script.Parameters;

    /// <summary>Gets a value indicating whether the latest script was repeated because the data changed.</summary>
    internal bool IsRepeating => _repeating;

    /// <summary>Gets a value indicating whether changes of this editor wait for the end of its transaction.</summary>
    internal bool InTransaction => Transaction.View.IsVisible;

    /// <summary>Gets a value indicating whether the application uses the execution scope for something else than a script.</summary>
    internal bool IsBusy => !_using.IsCompleted;

    /// <summary>Gets a value indicating whether a script runs or is prepared, so that it can be canceled.</summary>
    internal bool CanCancel => _stopping is not null || Current is { Phase.Value: RunPhase.Running };

    /// <summary>Gets a value indicating whether the script that is prepared will not start any more, so that no question about it is of use.</summary>
    internal bool IsStopping => IsClosed || _stopping is { IsCancellationRequested: true };

    /// <summary>Gets a value indicating whether the latest script is a text of the editor and not a statement of the application.</summary>
    internal bool IsWritten => _script.Origin >= 0;

    /// <summary>Gets or sets the action that refreshes the explorer after a catalog change.</summary>
    internal Action? CatalogChanged { get; set; }

    /// <summary>Gets the strip that ends an open transaction.</summary>
    private TransactionStrip Transaction => field ??= new(sql => _ = RunAsync(new(sql, -1), null));

    /// <summary>Gets a value indicating whether the view was closed.</summary>
    private bool IsClosed => Volatile.Read(ref _closed) != 0;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        _timer.Stop();
        _subscriptions.Dispose();
        Finished.Dispose();
        Assistant.Dispose();
        _marker.Dispose();
        _code.Dispose();

        // The grid lets go of the rows first. Files and connections are then closed on a worker thread.
        Results.Dispose();
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        await _ending.CancelAsync().ConfigureAwait(false);
        await _using.ConfigureAwait(false);
        _stopping?.Dispose();
        if (_shown is not null && !ReferenceEquals(_shown, Current))
        {
            await _shown.DisposeAsync().ConfigureAwait(false);
        }

        if (Current is not null)
        {
            await Current.DisposeAsync().ConfigureAwait(false);
        }

        await Channel.DisposeAsync().ConfigureAwait(false);
        _ending.Dispose();
    }

    /// <summary>Creates an editor.</summary>
    /// <param name="session">Data source.</param>
    /// <param name="settings">Preferences for new editors.</param>
    /// <param name="work">Receives copy results.</param>
    /// <param name="actions">Delegated actions.</param>
    /// <returns>The view.</returns>
    internal static QueryView Create(IDataSession session, SettingsStore settings, WorkTracker work, QueryActions actions)
    {
        var view = new QueryView(session, settings, ResultView.Create(session, actions.Panes, work.Report), actions);
        view.Content = view.CreateLayout();
        _ = view.Results.Grid.Opened.Subscribe(cell => _ = InspectAsync(cell.Name, cell.Value, actions)).DisposeWith(view._subscriptions);
        view._timer.Tick += (_, _) => view.ShowProgress();
        view.Editor.KeyFilter = view.OnEditorKey;
        _ = view.Editor.Buffer.Changed.Subscribe(_ => view.ForgetMarks()).DisposeWith(view._subscriptions);
        AutomationProperties.SetName(view.Editor, "SQL editor");
        AutomationProperties.SetLiveSetting(view._status, AutomationLiveSetting.Polite);
        view._status[!ToolTip.TipProperty] = view._status[!TextBlock.TextProperty];
        if (session.Changes is { } changes)
        {
            // A sample also passes when changes never pause, which would keep a throttled view out of date for ever.
            _ = changes.Sample(LiveInterval).ObserveOn(AvaloniaScheduler.For(Dispatcher.UIThread)).Subscribe(_ => view.RunLive()).DisposeWith(view._subscriptions);
        }

        return view;
    }

    /// <summary>Runs the whole script, whatever is selected.</summary>
    internal void RunAll() => _ = RunAsync(new(Sql, 0), null);

    /// <summary>Runs the selection, or the whole script. A running query is left to finish or be canceled first, but a repetition makes room.</summary>
    internal void Run()
    {
        var (buffer, selection) = (Editor.Buffer, Editor.Buffer.Selection);
        _ = string.IsNullOrWhiteSpace(buffer.Selected)
            ? RunAsync(new(Sql, 0), null)
            : RunAsync(new(buffer.Selected, buffer.Text.Offset(selection.Start)), "the selection");
    }

    /// <summary>Runs the selection, or the statement at the caret.</summary>
    /// <returns>Completion of the start.</returns>
    internal async Task RunStatementAsync()
    {
        if (!string.IsNullOrWhiteSpace(Editor.Buffer.Selected))
        {
            Run();
            return;
        }

        if (await _marker.FindAsync() is var (start, sql) && !IsClosed)
        {
            await RunAsync(new(sql, start), $"the statement at line {Editor.Buffer.Text.Position(start).Line + 1:N0}");
        }
    }

    /// <summary>Runs one statement of the application in the scope of this editor without changing the displayed results.</summary>
    /// <param name="sql">Statement, such as the selection of a schema.</param>
    /// <param name="waits">Whether a running script is awaited instead of refusing the statement.</param>
    /// <returns>The first value of the first row, or the reason why there is none.</returns>
    internal async Task<QueryAnswer> AskAsync(string sql, bool waits = false)
    {
        try
        {
            return await UseAsync((channel, token) => QueryAnswer.ReadAsync(channel, sql, token), waits);
        }
        catch (InputException error)
        {
            return new(null, error.Message);
        }
    }

    /// <summary>Uses the execution scope of this editor on a worker thread. Scripts wait for the end of the work.</summary>
    /// <typeparam name="T">Result of the work.</typeparam>
    /// <param name="work">Work, which stops when the editor closes.</param>
    /// <param name="waits">Whether the work follows a running script. The scope is reserved at once, so that no later script or repetition comes first.</param>
    /// <returns>The result.</returns>
    /// <exception cref="InputException">The editor runs a script or was closed.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<T> UseAsync<T>(Func<IQueryChannel, CancellationToken, Task<T>> work, bool waits = false) => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        const string closed = "The editor was closed.";
        while (IsBusy)
        {
            await _using;
        }

        var running = !IsClosed && Current is { Phase.Value: RunPhase.Running } run ? run.Completion : Task.CompletedTask;
        if (IsClosed || (!waits && !running.IsCompleted))
        {
            throw new InputException(IsClosed ? closed : "Wait until the running query is finished.");
        }

        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _using = ended.Task;
        try
        {
            return await Task.Run(() => WorkAsync(ended));
        }
        finally
        {
            RepeatChanged();
        }

        async Task<T> WorkAsync(TaskCompletionSource end)
        {
            try
            {
                // Closing waits for this work before it cancels the script.
                await running.WaitAsync(_ending.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                if (IsClosed)
                {
                    throw new InputException(closed);
                }

                return await work(Channel, _ending.Token).ConfigureAwait(false);
            }
            finally
            {
                end.SetResult();
            }
        }
    });

    /// <summary>Shows a message of the application in the status.</summary>
    /// <param name="text">Message.</param>
    internal void Report(string text) => _status.Text = text;

    /// <summary>Opens the find bar of the editor.</summary>
    /// <param name="replace">Whether to show the inputs that replace text.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowFind(bool replace) => _code.ShowFind(replace);

    /// <summary>Requests cancellation and says so at once. A script that did not start yet is not started any more.</summary>
    internal void Cancel()
    {
        if (!CanCancel)
        {
            return;
        }

        _status.Text = "Canceling…";
        if (_stopping is not null)
        {
            _ = _stopping.CancelAsync();
            return;
        }

        _changed = false;
        Current!.Cancel();
    }

    /// <summary>Shows a first text, which counts as saved.</summary>
    /// <param name="sql">Script.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Load(string sql) => Editor.Buffer.Load(sql);

    /// <summary>Moves the keyboard to the editor.</summary>
    internal void FocusEditor() => _ = Editor.Focus();

    /// <summary>Writes the values of its parameters into the present statement, and asks for them when they are not known.</summary>
    /// <returns>The statement without parameters, or null when the user canceled.</returns>
    internal async Task<string?> BindAsync()
    {
        const int nowhere = -1;
        var script = new QueryScript(Statement, nowhere);
        var ready = _script.Parameters is not null && _script.Sql == script.Sql ? _script : script;
        if (ready.Parameters is null && _actions.Prepare is { } prepare)
        {
            ready = await prepare(this, script);
        }

        return ready is null ? null : CodeValues.Write(Session, ready.Sent, ready.Parameters);
    }

    /// <summary>Formats a value on a worker and shows it. A very long one is cut, because a text control cannot display it.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="value">Value.</param>
    /// <param name="actions">Delegated actions.</param>
    /// <returns>Completion of the display.</returns>
    private static async Task InspectAsync(string name, object? value, QueryActions actions)
    {
        var text = await Task.Run(() => CellText.Format(value, MaximumValueLength + 1));
        if (text.Length > MaximumValueLength)
        {
            text = $"{text.AsSpan(0, MaximumValueLength)}…{Environment.NewLine}{Environment.NewLine}These are the first {MaximumValueLength:N0} characters. Export the result to read all of it.";
        }

        actions.Inspect(name, text);
    }

    /// <summary>Reports whether there is something to show, so that earlier results stay until then.</summary>
    /// <param name="outcomes">Outcomes so far.</param>
    /// <returns>Whether a row or a finished statement exists.</returns>
    private static bool HasContent(IReadOnlyList<QueryOutcome> outcomes) => outcomes is [{ Duration: not null }, ..] or [{ Rows.Count: > 0 }, ..];

    /// <summary>Says that the editor searches names in another database than the explorer shows.</summary>
    /// <param name="database">Database of the editor.</param>
    /// <returns>Display text.</returns>
    private static string Elsewhere(string database) => $"A USE statement moved this editor to the database {database}.";

    /// <summary>Starts a script after the owner of the editor asked what it needs to know.</summary>
    /// <param name="script">Script.</param>
    /// <param name="part">What is running, or null for a whole script.</param>
    /// <returns>Completion of the start.</returns>
    private async Task RunAsync(QueryScript script, string? part)
    {
        if (IsClosed || string.IsNullOrWhiteSpace(script.Sql))
        {
            return;
        }

        if (_stopping is not null)
        {
            KeepPreparing();
            return;
        }

        if (Current is { Completion.IsCompleted: true } ended)
        {
            // The key can come before the outcome of a script that has just ended is shown, and both must not get lost.
            _ = EndAsync(ended);
        }

        if (Bar.IsRunning && !_repeating)
        {
            return;
        }

        Assistant.Close();
        var ready = await PrepareAsync(script);
        if (IsClosed)
        {
            return;
        }

        if (ready is null)
        {
            RepeatChanged();
            return;
        }

        _part = part;
        Start(ready, false);
    }

    /// <summary>Tells why a second script does not start. Whoever starts a script again waits for the questions about the first one, so they are not late.</summary>
    private void KeepPreparing()
    {
        _actions.Steps?.Continue(_preparing);
        _status.Text = IsStopping ? "The earlier script is still being stopped. Try again in a moment." : "Another script is about to start. Press Esc to stop it, then try again.";
    }

    /// <summary>Lets the owner of the editor ask what it needs to know, and waits for other work in the execution scope.</summary>
    /// <param name="script">Script.</param>
    /// <returns>The script to run, or null when it must not run.</returns>
    private async Task<QueryScript?> PrepareAsync(QueryScript script)
    {
        using var stopping = new CancellationTokenSource();
        var token = stopping.Token;
        _stopping = stopping;
        _preparing = _actions.Steps?.Course;
        Bar.SetPreparing(true);
        QueryScript? ready = null;
        try
        {
            var preparing = _actions.Prepare?.Invoke(this, script) ?? Task.FromResult<QueryScript?>(script);
            if (!preparing.IsCompleted)
            {
                _status.Text = "Checking the script…";
            }

            ready = await preparing;
            if (ready is not null && !stopping.IsCancellationRequested)
            {
                await MakeRoomAsync(token);
            }

            ready = stopping.IsCancellationRequested ? null : ready;
            _status.Text = ready is null ? NotStarted : _status.Text;
            return ready;
        }
        catch (Exception error)
        {
            ready = null;
            _status.Text = $"{NotStarted}. {ErrorText.For(error)}";
            return null;
        }
        finally
        {
            _stopping = null;
            Bar.SetPreparing(ready is not null);
            if (stopping.IsCancellationRequested)
            {
                KeepKeyboard();
            }
        }
    }

    /// <summary>Stops a repetition and waits for other work, so that a script of the user can start.</summary>
    /// <param name="token">Ends the wait.</param>
    /// <returns>Completion when the execution scope is free, or the wait was canceled.</returns>
    private async Task MakeRoomAsync(CancellationToken token)
    {
        const ConfigureAwaitOptions quiet = ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing;
        if (!IsClosed && Current is { Phase.Value: RunPhase.Running } repetition)
        {
            // The query repeats later when the script does not start after all.
            _changed = true;
            _replaced = repetition;
            repetition.Cancel();
            await repetition.Completion.WaitAsync(token).ConfigureAwait(quiet);
        }

        while (IsBusy && !token.IsCancellationRequested)
        {
            _status.Text = "Waiting for other work of this editor…";
            await _using.WaitAsync(token).ConfigureAwait(quiet);
        }
    }

    /// <summary>Starts an execution and shows it immediately.</summary>
    /// <param name="script">Script.</param>
    /// <param name="repeating">Whether it repeats the latest one after a change.</param>
    private void Start(QueryScript script, bool repeating)
    {
        // A failed execution was never displayed as rows, but it is displayed as a message, which needs no storage.
        if (Current is { } previous && !ReferenceEquals(previous, _shown))
        {
            _ = previous.DisposeAsync().AsTask();
        }

        var limit = repeating && RowLimit is 0 or > MaximumLiveRows ? MaximumLiveRows : RowLimit;
        var run = new QueryRun(Channel, script.Sent, new(limit, script.Parameters), _actions.Storage?.Invoke(), script.Track);
        Current = run;
        _replaced = null;
        _script = script;
        _repeating = repeating;
        _changed = false;
        Mark(script);

        // Cancel stays usable from the first check to the end of the script, so that a press on it is not lost when the script starts.
        Bar.SetRunning(true, repeating);
        Bar.SetPreparing(false);
        Transaction.View.IsEnabled = repeating && Transaction.View.IsEnabled;
        KeepKeyboard();
        ShowProgress();
        _timer.Start();
        _ = FinishAsync(run);
    }

    /// <summary>Marks the lines that run.</summary>
    /// <param name="script">Script.</param>
    private void Mark(QueryScript script)
    {
        Editor.Error = null;
        Editor.Ran = Place(script) is { } start ? new(Editor.Buffer.Text.Position(start), Editor.Buffer.Text.Position(start + script.Sql.Length)) : null;
    }

    /// <summary>Moves the keyboard to the editor when the button that had it cannot be used any more. A key that was meant for the button does not replace the selected text there.</summary>
    private void KeepKeyboard()
    {
        if (TopLevel.GetTopLevel(this) is null || FocusFinder.Current(this) is not null)
        {
            return;
        }

        _keys.Renew();
        FocusEditor();
    }

    /// <summary>Removes marks that no longer belong to the text.</summary>
    private void ForgetMarks()
    {
        Editor.Error = null;
        Editor.Ran = null;
    }

    /// <summary>Repeats the latest read after a commit, once the present execution is finished.</summary>
    private void RunLive()
    {
        if (!Bar.IsLive || Current is not { } run || IsClosed || !SqlScript.IsReadOnly(run.Sql))
        {
            return;
        }

        if (_stopping is not null || IsBusy || Bar.IsRunning)
        {
            _changed = true;
            return;
        }

        Start(_script, true);
    }

    /// <summary>Repeats the latest read when the data changed while something else was running.</summary>
    private void RepeatChanged()
    {
        if (_changed)
        {
            RunLive();
        }
    }

    /// <summary>Shows the outcome when the worker finishes.</summary>
    /// <param name="run">Execution.</param>
    /// <returns>Completion of the update.</returns>
    private async Task FinishAsync(QueryRun run)
    {
        await run.Completion;
        await EndAsync(run);
    }

    /// <summary>Shows the outcome of an execution once.</summary>
    /// <param name="run">Execution that has ended.</param>
    /// <returns>Completion of the update.</returns>
    private async Task EndAsync(QueryRun run)
    {
        if (IsClosed || !Bar.IsRunning || !ReferenceEquals(run, Current))
        {
            return;
        }

        _timer.Stop();
        if (Bar.End(run.IsCanceling || run.Phase.Value is RunPhase.Canceled))
        {
            _keys.Renew();
        }

        if (ReferenceEquals(run, _replaced))
        {
            _replaced = null;
            _status.Text = _stopping is null ? NotStarted : _status.Text;
        }
        else
        {
            await ShowFinishedAsync(run);
        }

        RepeatChanged();
    }

    /// <summary>Shows the outcome of a script.</summary>
    /// <param name="run">Finished execution.</param>
    /// <returns>Completion of the update.</returns>
    private async Task ShowFinishedAsync(QueryRun run)
    {
        ShowTransaction(run);
        KeepKeyboard();
        ShowOutcomes(run);
        _status.Text = Outcome(run);
        Finished.OnNext(run);
        if (run.Phase.Value is RunPhase.Failed && run.Failure is { } failure)
        {
            await ShowFailureAsync(run, failure);
        }
        else if (run.Outcomes.Count == 0)
        {
            Results.ShowMessage(_status.Text);
            KeepKeyboard();
        }

        // Only ReactiveDB lists exact numbers of rows. The estimates of servers do not follow each change.
        if (SqlScript.ChangesCatalog(run.Sql) || (Session is NativeSession && SqlScript.ChangesCounts(run.Sql)))
        {
            CatalogChanged?.Invoke();
        }
    }

    /// <summary>Describes a finished execution, and the database of the editor when it is another one than the explorer shows.</summary>
    /// <param name="run">Finished execution.</param>
    /// <returns>Display text.</returns>
    private string Outcome(QueryRun run)
    {
        var outcome = RunText.Outcome(run, Channel.InTransaction, Editor.Syntax);
        return Channel.OtherDatabase is { } other ? $"{outcome.TrimEnd('.')}. {Elsewhere(other)}" : outcome;
    }

    /// <summary>Shows whether changes wait for a commit.</summary>
    /// <param name="run">Finished execution.</param>
    private void ShowTransaction(QueryRun run)
    {
        Transaction.Show(Channel.InTransaction);
        if (run.Phase.Value is not RunPhase.Completed && InTransaction && Editor.Syntax.Language is CodeLanguage.PostgreSql)
        {
            _ = CheckTransactionAsync(run);
            return;
        }

        Transaction.View.IsEnabled = true;
    }

    /// <summary>Finds out whether a failure broke the open transaction. PostgreSQL then refuses every statement until it is undone.</summary>
    /// <param name="run">Execution that failed.</param>
    /// <returns>Completion of the display.</returns>
    private async Task CheckTransactionAsync(QueryRun run)
    {
        var answer = await AskAsync("SELECT 1");
        if (IsClosed || !ReferenceEquals(run, Current))
        {
            return;
        }

        Transaction.Show(Channel.InTransaction, answer.Problem is not null);
        Transaction.View.IsEnabled = true;
    }

    /// <summary>Explains a failure at once, and completes the advice when the names of the source are known.</summary>
    /// <param name="run">Execution.</param>
    /// <param name="failure">Failure.</param>
    /// <returns>Completion of the advice.</returns>
    private async Task ShowFailureAsync(QueryRun run, Exception failure)
    {
        var details = ErrorText.Describe(failure, run.Sql);
        ShowError(details);
        if (!details.CanSuggest)
        {
            return;
        }

        // The known names belong to the database of the explorer.
        if (Channel.OtherDatabase is { } other)
        {
            ShowError(details with { Hint = $"{Elsewhere(other)} Return with USE, or write the database before the name." });
            return;
        }

        var names = await Task.Run(() => KnownNames.ReadAsync(Session, run.Sql));
        if (IsClosed || !ReferenceEquals(run, Current) || names.Count == 0)
        {
            return;
        }

        ShowError(ErrorText.Describe(failure, run.Sql, names));
    }

    /// <summary>Shows a mistake below the editor and marks its place.</summary>
    /// <param name="details">Explanation with the place.</param>
    private void ShowError(ErrorDetails details)
    {
        var script = _script;
        Editor.Error = FindMistake(script, details);
        Results.ShowError(details, details.Position < 0 || script.Origin < 0 ? null : () => SelectMistake(script, details));
        KeepKeyboard();
    }

    /// <summary>Finds a mistake in the editor. The script can have moved, but not changed, since it ran.</summary>
    /// <param name="script">Executed text.</param>
    /// <param name="details">Place of the mistake.</param>
    /// <returns>The place, or null when it is not known.</returns>
    private CodeRange? FindMistake(QueryScript script, ErrorDetails details)
    {
        if (details.Position < 0 || Place(script) is not { } start)
        {
            return null;
        }

        var text = Editor.Buffer.Text;
        return new(text.Position(start + script.Original(details.Position)), text.Position(start + script.Original(details.Position + details.Length)));
    }

    /// <summary>Selects a mistake in the editor.</summary>
    /// <param name="script">Executed text.</param>
    /// <param name="details">Place of the mistake.</param>
    private void SelectMistake(QueryScript script, ErrorDetails details)
    {
        if (FindMistake(script, details) is not { } range)
        {
            _status.Text = "The script was changed after it ran. Run it again to find the mistake.";
            return;
        }

        _ = Editor.Focus();
        Editor.Select(range);
    }

    /// <summary>Finds executed text in the editor.</summary>
    /// <param name="script">Executed text.</param>
    /// <returns>The offset of its start, or null when the text was changed or is not part of the editor.</returns>
    private int? Place(QueryScript script)
    {
        if (script.Origin < 0)
        {
            return null;
        }

        var start = string.CompareOrdinal(Sql, script.Origin, script.Sql, 0, script.Sql.Length) == 0 ? script.Origin : Sql.IndexOf(script.Sql, StringComparison.Ordinal);
        return start < 0 ? null : start;
    }

    /// <summary>Updates the running status and displays new rows.</summary>
    private void ShowProgress()
    {
        if (Current is not { } run)
        {
            return;
        }

        // A repeated query replaces the rows when it is complete, so that the grid does not flicker.
        if (!_repeating && HasContent(run.Outcomes))
        {
            ShowOutcomes(run);
        }
        else if (!_repeating && run.Elapsed > Patience)
        {
            // Earlier results stay readable, but nobody should take them for those of the running script.
            Results.Opacity = EarlierOpacity;
        }

        // While the next script is prepared, the status belongs to it and not to a repetition.
        _status.Text = _stopping is null ? RunText.Progress(run, _part) : _status.Text;
    }

    /// <summary>Attaches or extends the displayed results, and releases the ones they replace.</summary>
    /// <param name="run">Execution.</param>
    private void ShowOutcomes(QueryRun run)
    {
        var replaced = ReferenceEquals(run, _shown) ? null : _shown;
        _shown = run;
        Results.Opacity = 1;
        Results.Parameters = _script.Parameters;
        Results.Show(run.Outcomes, replaced is null || replaced.Sql == run.Sql);

        // The keyboard can have been in rows that are not shown any more.
        KeepKeyboard();
        if (replaced is not null)
        {
            _ = replaced.DisposeAsync().AsTask();
        }
    }

    /// <summary>Handles editor shortcuts.</summary>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the key was used.</returns>
    private bool OnEditorKey(KeyEventArgs e)
    {
        if (e.Key is not Key.Enter || !Gestures.IsCommand(e.KeyModifiers))
        {
            return Assistant.HandleKey(e.Key, e.KeyModifiers);
        }

        _ = RunStatementAsync();
        return true;
    }

    /// <summary>Arranges the editor above its results.</summary>
    /// <returns>The layout.</returns>
    private Grid CreateLayout()
    {
        const int splitterRow = 2;
        const int resultRow = 3;
        const int statusRow = 4;
        var layout = new Grid { RowDefinitions = new("Auto,2*,4,3*,Auto") };
        var results = new DockPanel();
        results.Children.Add(Build.Docked(Transaction.View, Dock.Top));
        results.Children.Add(Results);
        layout.Children.Add(Bar);
        layout.Children.Add(Build.Placed(_code, 1, 0));
        layout.Children.Add(Build.Placed(Build.Paint(new GridSplitter { ResizeDirection = GridResizeDirection.Rows }, BackgroundProperty, Palette.Line), splitterRow, 0));
        layout.Children.Add(Build.Placed(results, resultRow, 0));
        var status = new DockPanel { Margin = StatusMargin, HorizontalSpacing = Build.Gap };
        status.Children.Add(Build.Docked(Results.Panel.Summary, Dock.Right));
        status.Children.Add(_status);
        layout.Children.Add(Build.Placed(status, statusRow, 0));
        return layout;
    }
}
