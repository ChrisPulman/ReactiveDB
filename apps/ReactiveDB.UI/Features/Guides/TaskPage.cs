// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Performs a task: the choices on the left, the answer or the rows before and after a change on the right.</summary>
internal sealed class TaskPage : IPage, IRowsOwner
{
    /// <summary>Largest number of rows of the preview.</summary>
    private const int PreviewRows = 100;

    /// <summary>Text while the first tables are read.</summary>
    private const string Reading = "Reading tables…";

    /// <summary>Space between the description and the fields.</summary>
    private const double PartGap = 12;

    /// <summary>Space around the choices.</summary>
    private static readonly Avalonia.Thickness Padding = new(14, 12, 14, 16);

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Source of the tables.</summary>
    private readonly GuideSource _source;

    /// <summary>Performed task.</summary>
    private readonly GuideTask _task;

    /// <summary>Table or view to start with, or null.</summary>
    private readonly CatalogItem? _start;

    /// <summary>Stops the reads of the page.</summary>
    private readonly CancellationTokenSource _reading = new();

    /// <summary>Holds the choices. The keyboard waits here while the tables are read.</summary>
    private readonly UserControl _choices = new() { Focusable = true, IsTabStop = false, FocusAdorner = null };

    /// <summary>Answer or preview.</summary>
    private readonly AnswerView _answer;

    /// <summary>Holds the choices and the answer.</summary>
    private readonly AskLayout _layout;

    /// <summary>Makes the change.</summary>
    private readonly Button _change;

    /// <summary>Stores the query as a view.</summary>
    private readonly Button _saveView;

    /// <summary>Undoes the latest change.</summary>
    private readonly Button _undo;

    /// <summary>Makes changes.</summary>
    private readonly ChangeRunner _runner;

    /// <summary>Creates what the query needs.</summary>
    private readonly Button _repair;

    /// <summary>Waits while an action is held down.</summary>
    private readonly PressGuard _pressed;

    /// <summary>Creates the fields again after a change of the structure, unless the user holds one down or has its list open.</summary>
    private readonly Rebuilder _renewal;

    /// <summary>Offered tables and columns, or null while they are read.</summary>
    private GuideForm? _form;

    /// <summary>Fields of the task, or null while the tables are read.</summary>
    private FormView? _fields;

    /// <summary>Latest script, or null while the choices are not complete.</summary>
    private GuideScript? _script;

    /// <summary>Text of the button that makes the change.</summary>
    private string _action;

    /// <summary>Whether there is something to change.</summary>
    private bool _isPossible;

    /// <summary>Text of the button that creates what the query needs, or null when nothing is missing.</summary>
    private string? _remedy;

    /// <summary>Statement that has already prepared the source.</summary>
    private string _prepared = string.Empty;

    /// <summary>Stops counting rows when the choices change.</summary>
    private CancellationTokenSource? _counting;

    /// <summary>Ends the wait for changes of the source.</summary>
    private IDisposable? _refreshed;

    /// <summary>Change or repair that the page asks for or makes, so that another one has to wait, or null.</summary>
    private string? _running;

    /// <summary>Course of events of this change or repair, or null.</summary>
    private object? _course;

    /// <summary>Whether the source has changed since the tables were read.</summary>
    private bool _isStale;

    /// <summary>Change of the structure that was made since the tables were read, or null.</summary>
    private string? _made;

    /// <summary>Initializes a new instance of the <see cref="TaskPage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Source.</param>
    /// <param name="task">Task.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="start">Table or view to start with, or null.</param>
    private TaskPage(AppShell shell, GuideSource source, GuideTask task, string key, CatalogItem? start)
    {
        _shell = shell;
        _source = source;
        _task = task;
        _start = start;
        _runner = new(shell, source);
        _action = task.Title;
        Key = key;
        Title = new(new(task.Title, source.Session.Name));
        _answer = AnswerView.Create(source.Session, shell.ResultPanes, shell.Work, PreviewRows);
        _layout = AskLayout.Create(("Choices", _choices), (task.Changes ? "Preview" : "Answer", _answer), "task", shell.Settings);

        // Whoever checks a change compares the exact values.
        if (task.Changes)
        {
            _answer.Results.Grid.Moments.Writer = null;
        }

        _change = Build.Action(task.Title, "Show what will happen and ask before anything changes", () => _ = ChangeAsync());
        _undo = Build.Action("Undo", "Return the changed rows to their earlier values", () => _ = UndoAsync());
        _saveView = Build.Action("Save as view", "Keep the query in the database, where it can be used like a table", () => _ = SaveViewAsync());
        _repair = Build.Action("Create", "Create what the task needs", () => _ = RepairAsync());
        _pressed = PressGuard.Create(_answer.Actions);
        _renewal = Rebuilder.Create(_choices, Focus);
    }

    /// <inheritdoc/>
    public Control View => _layout;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _source.Session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => _layout.IsCompact ? [_layout] : [_choices, _answer];

    /// <inheritdoc/>
    public RowsOffer? Offer => _answer.Sql.Length == 0 || _task.Changes
        ? null
        : new(Title.Value.Text, Session, null, _answer.Sql, _answer.Results.Selected?.Rows) { IsComplete = _answer.IsAnswered && _answer.Results.Selected is { Truncated: false } };

    /// <summary>Gets the answer or the preview.</summary>
    internal AnswerView Answer => _answer;

    /// <summary>Gets the latest script, or null while the choices are not complete.</summary>
    internal GuideScript? Script => _script;

    /// <summary>Gets the completion of the first read of the tables.</summary>
    internal Task Ready { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _refreshed?.Dispose();
        await _reading.CancelAsync();
        _counting?.Dispose();
        _counting = null;
        await Ready;
        _fields?.Dispose();
        await _answer.DisposeAsync();
        _reading.Dispose();
        Title.Dispose();
    }

    /// <inheritdoc/>
    public void Focus()
    {
        if (_fields is null || !FocusFinder.Focus(_fields))
        {
            _ = _choices.Focus();
        }
    }

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (modifiers is not KeyModifiers.None)
        {
            return false;
        }

        if (key is Avalonia.Input.Key.Escape)
        {
            return _answer.Cancel();
        }

        if (key is not Avalonia.Input.Key.F5)
        {
            return false;
        }

        _layout.Reveal(true);
        _answer.Run();
        _isStale = true;
        ReadAgain();
        return true;
    }

    /// <summary>Creates a page and starts to read the tables.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Source.</param>
    /// <param name="task">Task.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="start">Table or view to start with, or null.</param>
    /// <returns>The page.</returns>
    internal static TaskPage Create(AppShell shell, GuideSource source, GuideTask task, string key, CatalogItem? start)
    {
        var page = new TaskPage(shell, source, task, key, start);
        Build.Emphasize(page._change);

        page._change.IsVisible = task.Changes;
        page.ShowActions();
        page._answer.Actions.Children.InsertRange(0, [page._change, page._undo, page._repair]);
        page._answer.Actions.Children.AddRange([Build.Action("Open in editor", "Continue with the SQL in an editor", page.OpenEditor), page._saveView]);
        page._answer.Answered = page.OnAnswered;
        page._answer.Leave = page.Focus;
        page._answer.Wait(task.Title, Reading);
        page._refreshed = shell.Refreshed.Subscribe(page.OnRefreshed);
        page._layout.PropertyChanged += page.OnLayoutChanged;
        page.Ready = page.LoadAsync();
        return page;
    }

    /// <summary>Offers the changed tables in the present fields, so that everything that the user has typed and chosen there stays.</summary>
    /// <param name="fields">Present fields.</param>
    /// <param name="changed">Description of the fields with the changed tables.</param>
    /// <returns>Whether the present fields can stay. They cannot when no table suits, or when the first one does.</returns>
    private static bool OfferTables(FormView fields, IReadOnlyList<FormField> changed)
    {
        var values = fields.Values;
        var offers = new List<(string Id, FormChoice[] Choices)>();
        foreach (var field in changed)
        {
            var chosen = values.Choice<TableModel>(field.Id)?.Item;
            var isOffered = field.Choices is [{ Result: TableModel }, ..];
            if (isOffered != (chosen is not null))
            {
                return false;
            }

            if (chosen is null)
            {
                continue;
            }

            FormChoice[] choices = [.. field.Choices];
            var index = Array.FindIndex(choices, choice => choice.Result is TableModel { Item: var item } && (item.Name, item.Schema, item.Database) == (chosen.Name, chosen.Schema, chosen.Database));
            index = index < 0 ? Math.Max(0, Array.FindIndex(choices, choice => ReferenceEquals(choice.Result, field.Default))) : index;
            choices[index] = choices[index] with { IsChecked = true };
            offers.Add((field.Id, choices));
        }

        foreach (var (id, choices) in offers)
        {
            fields.Offer(id, choices);
        }

        return true;
    }

    /// <summary>Notices a change of the source, such as a new table or key.</summary>
    /// <param name="session">Changed source.</param>
    private void OnRefreshed(IDataSession session)
    {
        if (!ReferenceEquals(session, Session))
        {
            return;
        }

        _isStale = true;
        ReadAgain();
    }

    /// <summary>Catches up when the page is shown again.</summary>
    /// <param name="sender">Content of the page.</param>
    /// <param name="e">Changed property.</param>
    private void OnLayoutChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Avalonia.Visual.IsVisibleProperty)
        {
            ReadAgain();
        }
    }

    /// <summary>Reads the tables again after a change of the source. A hidden page waits until it is shown.</summary>
    private void ReadAgain()
    {
        // A read that runs already starts again by itself.
        if (!_isStale || _running is not null || !_layout.IsVisible || !Ready.IsCompleted)
        {
            return;
        }

        if (_form is null)
        {
            _answer.Wait(_task.Title, Reading);
        }

        Ready = LoadAsync();
    }

    /// <summary>Reads the tables, and shows the fields when the tables are new or have changed. A change that comes during the read can be missing in it, so that they are read again.</summary>
    /// <returns>Completion of the read.</returns>
    private async Task LoadAsync()
    {
        try
        {
            var token = _reading.Token;
            do
            {
                _isStale = false;
                var tables = await Task.Run(() => GuideTables.ReadAsync(_source.Session, token), token);
                if (token.IsCancellationRequested)
                {
                    return;
                }

                ShowTables(tables);
            }
            while (_isStale);
        }
        catch (OperationCanceledException) when (_reading.IsCancellationRequested)
        {
            // The page is closing.
        }
        catch (Exception error)
        {
            _answer.Wait(_task.Title, ErrorText.For(error));
            _shell.Work.Report(error);
        }
    }

    /// <summary>Shows tables that were read, in the present fields when these can stay.</summary>
    /// <param name="tables">Every table and view.</param>
    private void ShowTables(IReadOnlyList<TableModel> tables)
    {
        if (_form is null || _fields is null)
        {
            ShowFields(new(_source, tables, _start));
            return;
        }

        if (_made is { } made)
        {
            _renewal.Run(() => RenewFields(tables, made));
            return;
        }

        RenewTables(tables);
    }

    /// <summary>Shows tables whose structure the page has changed. The same change is not possible again, so its fields start anew. Other choices, also those made during the read, stay.</summary>
    /// <param name="tables">Every table and view.</param>
    /// <param name="made">SQL of the change.</param>
    private void RenewFields(IReadOnlyList<TableModel> tables, string made)
    {
        if (_reading.IsCancellationRequested)
        {
            // The page was closed while the user held something down.
            return;
        }

        _made = null;
        if (Write(out _)?.Change?.Sql != made)
        {
            RenewTables(tables);
            return;
        }

        ReplaceFields(new(_source, tables, _start));
    }

    /// <summary>Offers tables in the present fields when these can stay.</summary>
    /// <param name="tables">Every table and view.</param>
    private void RenewTables(IReadOnlyList<TableModel> tables)
    {
        if (!GuideTables.AreSame(_form!.Tables, tables))
        {
            var form = new GuideForm(_source, tables, _fields!.Values.Choice<TableModel>(GuideForm.Table)?.Item ?? _start);
            if (!OfferTables(_fields, _task.Fields(form)))
            {
                _renewal.Run(() => ReplaceFields(form));
                return;
            }

            _form.Tables = tables;
        }

        _fields!.Reload();
    }

    /// <summary>Creates the fields of the task again.</summary>
    /// <param name="form">Offered tables and columns.</param>
    private void ReplaceFields(GuideForm form)
    {
        if (_reading.IsCancellationRequested)
        {
            return;
        }

        _fields!.Dispose();
        ShowFields(form);
    }

    /// <summary>Creates the fields of the task.</summary>
    /// <param name="form">Offered tables and columns.</param>
    private void ShowFields(GuideForm form)
    {
        var hadFocus = _choices.IsKeyboardFocusWithin;
        var fields = FormView.Create(new(_task.Title, string.Empty, _task.Fields(form)) { Changed = _ => Show() }, _shell.Files, null);
        var title = Build.Text(_task.Title);
        title.FontWeight = FontWeight.SemiBold;
        var panel = new StackPanel { Spacing = PartGap, Margin = Padding };
        panel.Children.AddRange([title, Build.Text(_task.Description, Palette.Muted), fields]);
        _choices.Content = new ScrollViewer { Content = panel };
        _form = form;
        _fields = fields;
        if (hadFocus)
        {
            _choices.UpdateLayout();
            Focus();
        }

        Show();
    }

    /// <summary>Writes the SQL of the current choices and answers it.</summary>
    private void Show()
    {
        if (_form is null || _fields is null)
        {
            return;
        }

        _ = StopCountingAsync();
        _remedy = null;
        _script = Write(out var problem);
        _isPossible = _script is not null;
        _action = _script?.Change is { } change ? $"{ChangeRunner.Describe(change, null)}…" : _action;
        ShowActions();
        if (_script is not { } script)
        {
            _answer.Wait(_task.Title, problem);
            return;
        }

        if (script.Setup != _prepared)
        {
            _ = PrepareAsync(script.Setup);
            return;
        }

        _answer.Ask(script.Meaning, script.Query, GuideTables.AreSmall(script.Reads), script.Text);
        if (_answer.IsAnswered && script.Change is { IsDesign: false } same)
        {
            // The preview is the same as before, so that no new answer starts the count.
            _ = CountAsync(same);
        }
    }

    /// <summary>Shows the actions that are possible now, as soon as none is held down, because a longer text of the first one moves the others.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void ShowActions() => _pressed.Run(() => _answer.KeepKeyboard(() =>
    {
        _change.Content = Build.Shown(_action);
        _change.IsEnabled = _isPossible;
        _undo.IsVisible = _runner.Undoable is not null;
        _repair.Content = _remedy;
        _repair.IsVisible = _remedy is not null;
        _saveView.IsVisible = _source.CanSaveView && _script is { CanBeView: true, Change: null, Setup: "" };
    }));

    /// <summary>Writes the SQL of the current choices.</summary>
    /// <param name="problem">Receives what is missing.</param>
    /// <returns>The script, or null.</returns>
    private GuideScript? Write(out string problem)
    {
        problem = string.Empty;
        try
        {
            return _task.Write(_form!, _fields!.Values);
        }
        catch (ArgumentException error)
        {
            problem = error.Message;
            return null;
        }
    }

    /// <summary>Prepares the source, such as by loading functions, and shows the answer afterwards.</summary>
    /// <param name="setup">Statement that changes no data.</param>
    /// <returns>Completion of the statement.</returns>
    private async Task PrepareAsync(string setup)
    {
        try
        {
            var token = _reading.Token;
            if (setup.Length != 0)
            {
                _ = await Task.Run(() => _source.Session.ExecuteAsync(setup, token).AsTask(), token);
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            _prepared = setup;
            Show();
        }
        catch (OperationCanceledException) when (_reading.IsCancellationRequested)
        {
            // The page is closing.
        }
        catch (Exception error)
        {
            _answer.Wait(_task.Title, ErrorText.For(error));
        }
    }

    /// <summary>Counts the rows of a change after its preview is visible, and offers to create what a failed query needs.</summary>
    /// <param name="run">Finished execution.</param>
    private void OnAnswered(QueryRun run)
    {
        if (_script?.Repair is { } repair)
        {
            var cause = repair.Find(run.Failure?.Message);
            if (cause is { } missing)
            {
                _answer.Explain(missing.Text);
            }

            _remedy = cause?.Action;
            ShowActions();
            return;
        }

        if (run.Phase.Value is RunPhase.Completed && _script?.Change is { IsDesign: false } change)
        {
            _ = CountAsync(change);
        }
    }

    /// <summary>Stops counting.</summary>
    /// <returns>Completion of the request.</returns>
    private async Task StopCountingAsync()
    {
        if (_counting is not { } counting)
        {
            return;
        }

        _counting = null;
        await counting.CancelAsync();
        counting.Dispose();
    }

    /// <summary>Shows on the button how many rows change.</summary>
    /// <param name="change">Change of rows.</param>
    /// <returns>Completion of the query.</returns>
    private async Task CountAsync(GuideChange change)
    {
        var stopping = StopCountingAsync();
        _counting = CancellationTokenSource.CreateLinkedTokenSource(_reading.Token);
        var token = _counting.Token;
        try
        {
            await stopping;
            var count = await Task.Run(() => ChangeRunner.CountAsync(_source.Session, change, token), token);
            if (!token.IsCancellationRequested)
            {
                (_action, _isPossible) = ($"{ChangeRunner.Describe(change, count)}…", count != 0);
                ShowActions();
            }
        }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                _shell.Work.Report(error);
            }
        }
    }

    /// <summary>Reserves the page for a change, or tells the user that an earlier one has not ended. Whoever asks for the same change again waits for it, so its question is not late.</summary>
    /// <param name="work">Identifies the change.</param>
    /// <returns>Whether the change can start.</returns>
    private bool TryBegin(string work)
    {
        if (_running is null)
        {
            (_running, _course) = (work, _shell.Steps.Course);
            return true;
        }

        if (_running == work)
        {
            _shell.Steps.Continue(_course);
        }
        else
        {
            _shell.Work.Report("The earlier change of this page has not ended. Try again when it has.");
        }

        return false;
    }

    /// <summary>Asks the user and makes the change.</summary>
    /// <returns>Completion of the change.</returns>
    private async Task ChangeAsync()
    {
        if (_script?.Change is not { } change || !TryBegin(change.Sql))
        {
            return;
        }

        try
        {
            if (await _runner.RunAsync(change))
            {
                await ReloadAsync(change);
            }
        }
        catch (Exception error)
        {
            if (!_reading.IsCancellationRequested)
            {
                _shell.Work.Report(error);
            }
        }
        finally
        {
            _running = null;
        }
    }

    /// <summary>Creates what the query needs and repeats it.</summary>
    /// <returns>Completion of the script.</returns>
    private async Task RepairAsync()
    {
        if (_script?.Repair is not { } repair || !TryBegin(repair.Sql))
        {
            return;
        }

        try
        {
            var request = new WorkRequest(repair.Title, Session) { Loss = WorkRequest.Repeat };
            var (succeeded, _) = await _shell.Work.RunAsync(request, (_, token) => Task.Run(() => ChangeRunner.ScriptAsync(Session, repair.Sql, token), token));
            if (succeeded && !_reading.IsCancellationRequested)
            {
                await _shell.RefreshAsync(Session);
                _remedy = null;
                ShowActions();
                _answer.Run();
            }
        }
        finally
        {
            _running = null;
        }
    }

    /// <summary>Repeats the preview after a change. A change of the structure needs the definitions again.</summary>
    /// <param name="change">Change that was made.</param>
    /// <returns>Completion of the read.</returns>
    private async Task ReloadAsync(GuideChange change)
    {
        if (_reading.IsCancellationRequested)
        {
            // The page was closed during the change.
            return;
        }

        ShowActions();
        if (change.IsDesign)
        {
            // A read that began before the change does not know it.
            await Ready;
            _made = change.Sql;
            Ready = LoadAsync();
            await Ready;
            return;
        }

        if (change.Before.Length != 0)
        {
            // The change has created a table, which the next one uses.
            var token = _reading.Token;
            _form!.Tables = await Task.Run(() => GuideTables.ReadAsync(_source.Session, token), token);
            Show();
        }

        _fields?.Reload();
        _answer.Run();
    }

    /// <summary>Undoes the latest change and shows the rows again.</summary>
    /// <returns>Completion of the work. A failure is reported.</returns>
    private async Task UndoAsync()
    {
        if (_runner.Undoable is null || !TryBegin(string.Empty))
        {
            return;
        }

        try
        {
            if (await _runner.UndoAsync() && !_reading.IsCancellationRequested)
            {
                ShowActions();
                _fields?.Reload();
                _answer.Run();
            }
        }
        finally
        {
            _running = null;
        }
    }

    /// <summary>Opens the SQL in an editor.</summary>
    private void OpenEditor()
    {
        if (_script is { } script)
        {
            _shell.OpenEditor?.Invoke(Session, script.Text, _task.Title);
        }
    }

    /// <summary>Stores the query as a view.</summary>
    /// <returns>Completion of the dialog.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task SaveViewAsync() => _script is { } script ? ViewForm.SaveAsync(_shell, _source, script.View(_source.Flavor), _task.Id.Replace('-', '_')) : Task.CompletedTask;
}
