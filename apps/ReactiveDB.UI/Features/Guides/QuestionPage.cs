// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Guides;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Builds a query from choices and answers it at once.</summary>
internal sealed class QuestionPage : IPage, IRowsOwner, IQuestionEditor
{
    /// <summary>Tab text of a question without a name.</summary>
    internal const string Untitled = "Question";

    /// <summary>Largest number of rows of the preview.</summary>
    private const int PreviewRows = 100;

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Source of the tables.</summary>
    private readonly GuideSource _source;

    /// <summary>Saved questions.</summary>
    private readonly QuestionStore _store;

    /// <summary>Stops reading the tables.</summary>
    private readonly CancellationTokenSource _reading = new();

    /// <summary>Parts of the question.</summary>
    private readonly QuestionView _choices;

    /// <summary>Preview of the answer.</summary>
    private readonly AnswerView _answer;

    /// <summary>Holds the parts and the answer.</summary>
    private readonly AskLayout _layout;

    /// <summary>Steps of the question.</summary>
    private QuestionHistory _history = new(new([]));

    /// <summary>Question as it was saved, or null.</summary>
    private Question? _saved;

    /// <summary>Every table of the source.</summary>
    private IReadOnlyList<TableModel> _database = [];

    /// <summary>Definitions by the names within the question.</summary>
    private Dictionary<string, TableModel> _tables = [];

    /// <summary>Whether a form of this page is open.</summary>
    private bool _isAsking;

    /// <summary>One while the question is repeated after the present read of the tables.</summary>
    private int _refreshing;

    /// <summary>Initializes a new instance of the <see cref="QuestionPage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Source.</param>
    /// <param name="store">Saved questions.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="name">Tab text.</param>
    private QuestionPage(AppShell shell, GuideSource source, QuestionStore store, string key, string name)
    {
        _shell = shell;
        _source = source;
        _store = store;
        Key = key;
        Title = new(new(name, source.Session.Name));
        _choices = QuestionView.Create(this);
        _answer = AnswerView.Create(source.Session, shell.ResultPanes, shell.Work, PreviewRows);
        _layout = AskLayout.Create(("Question", _choices), ("Answer", _answer), "question", shell.Settings);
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
    public RowsOffer? Offer => _answer.Sql.Length == 0
        ? null
        : new(Title.Value.Text, Session, null, _answer.Sql, _answer.Results.Selected?.Rows) { IsComplete = _answer.IsAnswered && _answer.Results.Selected is { Truncated: false } };

    /// <summary>Gets the question.</summary>
    internal Question Question => _history.Current;

    /// <summary>Gets the preview of the answer.</summary>
    internal AnswerView Answer => _answer;

    /// <summary>Gets the completion of the first read of the tables.</summary>
    internal Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the columns that the question can use.</summary>
    private QuestionColumns Columns => new(_source, Question, _tables);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _reading.CancelAsync();
        await Ready;
        await _answer.DisposeAsync();
        _reading.Dispose();
        Title.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _choices.FocusFirst();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        switch (key, Gestures.Common(modifiers))
        {
            case (Avalonia.Input.Key.F5, KeyModifiers.None):
            {
                _layout.Reveal(true);
                _ = RefreshAsync();
                return true;
            }

            case (Avalonia.Input.Key.Escape, KeyModifiers.None):
            {
                return _answer.Cancel();
            }

            case (Avalonia.Input.Key.S, KeyModifiers.Control):
            {
                _ = SaveAsync();
                return true;
            }

            case (Avalonia.Input.Key.Z, KeyModifiers.Control):
            {
                return Step(-1);
            }

            case (Avalonia.Input.Key.Y, KeyModifiers.Control) or (Avalonia.Input.Key.Z, KeyModifiers.Control | KeyModifiers.Shift):
            {
                return Step(1);
            }

            default:
            {
                return false;
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask<bool> CanCloseAsync() => !Title.Value.IsChanged || await _shell.Dialogs.ConfirmAsync(
        $"Discard the changes in {Title.Value.Text}?",
        Gestures.Local("The question is not saved. Save it with Ctrl+S if you need it again."),
        "Discard changes",
        true);

    /// <inheritdoc/>
    public void Change(Question question)
    {
        _history.Add(question);
        Show();
    }

    /// <inheritdoc/>
    public void Choose(TableModel table)
    {
        var item = table.Item;
        Change(new([new(RelationHints.Alias(Question, item.Name), item.Name, item.Schema, item.Database)]));
    }

    /// <inheritdoc/>
    public void AddColumns() => _ = AskAsync(() => new FieldForm(Question, Columns).AddColumnsAsync(_shell));

    /// <inheritdoc/>
    public void EditField(int index, TotalKind total) => _ = AskAsync(() => new FieldForm(Question, Columns).EditAsync(_shell, index, total));

    /// <inheritdoc/>
    public void EditFilter(int index) => _ = AskAsync(() => new FilterForm(_source, Question, Columns).EditAsync(_shell, index));

    /// <inheritdoc/>
    public void EditSort(int index) => _ = AskAsync(() => new JoinForm(Question, Columns).SortAsync(_shell, index));

    /// <inheritdoc/>
    public void Join() => _ = AskAsync(() => new JoinForm(Question, Columns).JoinAsync(_shell, _database));

    /// <summary>Creates a page and starts to read the tables.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Source.</param>
    /// <param name="store">Saved questions.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="saved">Saved question to open, or null.</param>
    /// <returns>The page.</returns>
    internal static QuestionPage Create(AppShell shell, GuideSource source, QuestionStore store, string key, SavedQuestion? saved)
    {
        var page = new QuestionPage(shell, source, store, key, saved?.Name ?? Untitled);
        page._answer.Actions.Children.AddRange(
            [
                Build.Action("Open in editor", "Continue with the SQL in an editor", page.OpenEditor),
                Build.Action("Save question", "Keep this question to open it again (Ctrl+S)", () => _ = page.SaveAsync()),
            ]);
        if (source.CanSaveView)
        {
            page._answer.Actions.Children.Add(Build.Action("Save as view", "Keep the question in the database, where it can be used like a table", () => _ = page.SaveViewAsync()));
        }

        page._answer.Leave = page.Focus;
        page._answer.Wait("Ask a question", "Choose a table to begin. The answer appears here while you build the question.");
        if (saved is not null)
        {
            page._history = new(saved.Question);
            page._saved = saved.Question;
        }

        page.Ready = page.LoadAsync();
        return page;
    }

    /// <summary>Starts a question about a table when the page has none.</summary>
    /// <param name="item">Table or view.</param>
    /// <returns>Completion after the tables were read.</returns>
    internal async Task StartAsync(CatalogItem item)
    {
        await Ready;
        if (Question.Tables.Count != 0)
        {
            return;
        }

        if (RelationHints.Model(new(string.Empty, item.Name, item.Schema, item.Database), _database) is { } table)
        {
            Choose(table);
        }
    }

    /// <summary>Saves the question under a name.</summary>
    /// <returns>Completion of the dialog.</returns>
    internal async Task SaveAsync()
    {
        const string name = "name";
        if (_isAsking || Question.Tables.Count == 0)
        {
            return;
        }

        _isAsking = true;
        try
        {
            var question = Question;
            var current = Title.Value.Text;
            var spec = new FormSpec("Save question", "Save", [FormField.Text(name, "Name", _saved is null ? string.Empty : current) with { IsRequired = true }])
            {
                Text = "Saved questions are listed on the page Guided tasks and can be opened again at any time.",
                Submit = (values, _, _) => _store.SaveAsync(new(values.Text(name), Session.Name, Session.Location, question)),
                Validate = values => _store.Find(values.Text(name)) is { } other && (_saved is null || other.Name != current)
                    ? $"A question named {other.Name} exists already. Choose another name."
                    : null,
            };
            if (await FormDialog.ShowAsync(_shell, spec) is not { } result)
            {
                return;
            }

            _saved = question;
            Title.Value = Title.Value with { Text = result.Text(name), IsChanged = !ReferenceEquals(Question, question) };
        }
        finally
        {
            _isAsking = false;
        }
    }

    /// <summary>Describes the missing table of a question.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The explanation.</returns>
    private static string Missing(QuestionTable table) => $"This source has no table named {table.Name}. Remove it from the question, or open the source for which the question was saved.";

    /// <summary>Asks for a part of the question.</summary>
    /// <param name="ask">Shows a form and returns the changed question, or null.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task AskAsync(Func<Task<Question?>> ask)
    {
        if (_isAsking || _tables.Count != Question.Tables.Count)
        {
            return;
        }

        _isAsking = true;
        try
        {
            if (await ask() is { } question)
            {
                Change(question);
            }
        }
        finally
        {
            _isAsking = false;
        }
    }

    /// <summary>Moves to an earlier or later step.</summary>
    /// <param name="offset">Steps.</param>
    /// <returns>Whether the question changed.</returns>
    private bool Step(int offset)
    {
        if (!_history.Move(offset))
        {
            return false;
        }

        Show();
        return true;
    }

    /// <summary>Reads the tables of the source.</summary>
    /// <returns>Completion of the read.</returns>
    private async Task LoadAsync()
    {
        try
        {
            var token = _reading.Token;
            _database = await Task.Run(() => GuideTables.ReadAsync(_source.Session, token), token);
            if (!token.IsCancellationRequested)
            {
                Show();
            }
        }
        catch (OperationCanceledException) when (_reading.IsCancellationRequested)
        {
            // The page is closing.
        }
        catch (Exception error)
        {
            if (_database.Count == 0)
            {
                // Without tables there are no choices. Those of an earlier read stay usable.
                _choices.ShowProblem(error);
            }

            _shell.Work.Report(error);
        }
    }

    /// <summary>Reads the tables again and repeats the question. A read that runs already is enough.</summary>
    /// <returns>Completion of the read.</returns>
    private async Task RefreshAsync()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) != 0)
        {
            return;
        }

        if (Ready.IsCompleted)
        {
            Ready = LoadAsync();
        }

        await Ready;
        _ = Interlocked.Exchange(ref _refreshing, 0);
        if (!_reading.IsCancellationRequested)
        {
            _answer.Run();
        }
    }

    /// <summary>Marks a question whose loss the user would notice.</summary>
    private void MarkChanged()
    {
        var changed = !ReferenceEquals(Question, _saved) && Question is not ({ Tables.Count: 0 } or { Tables.Count: 1, Fields.Count: 0, Filters.Count: 0 });
        if (Title.Value.IsChanged != changed)
        {
            Title.Value = Title.Value with { IsChanged = changed };
        }
    }

    /// <summary>Finds the tables of the question.</summary>
    /// <returns>The explanation of a missing table, or null.</returns>
    private string? FindTables()
    {
        _tables = [];
        string? problem = null;
        foreach (var table in Question.Tables)
        {
            if (RelationHints.Model(table, _database) is { } model)
            {
                _tables.Add(table.Alias, model);
            }
            else
            {
                problem ??= Missing(table);
            }
        }

        return problem;
    }

    /// <summary>Shows the current question and its answer.</summary>
    private void Show()
    {
        var question = Question;
        MarkChanged();
        var problem = FindTables();
        _choices.Show(question, _database);
        if (question.Tables.Count == 0)
        {
            _answer.Wait("Ask a question", "Choose a table to begin. The answer appears here while you build the question.");
            return;
        }

        var meaning = QuestionText.Describe(question);
        _answer.Warn(problem is null ? RepeatedRows.Describe(question, _tables) : null);
        if (problem is null && Write(false, out problem) is { } sql)
        {
            // The first rows of one table arrive quickly. Totals, joins and other orders read everything first.
            var isStream = question is { HasTotals: false, IsDistinct: false, Tables.Count: 1, Sorts.Count: 0 };
            _answer.Ask(meaning, sql, isStream || GuideTables.AreSmall(_tables.Values));
            return;
        }

        _answer.Wait(meaning, problem!);
    }

    /// <summary>Writes the question as SQL.</summary>
    /// <param name="isView">Whether the statement becomes a view.</param>
    /// <param name="problem">Receives the reason when the parts do not fit together.</param>
    /// <returns>The statement, or null.</returns>
    private string? Write(bool isView, out string? problem)
    {
        problem = null;
        try
        {
            return QuestionSql.Write(_source, Question, _tables, isView);
        }
        catch (ArgumentException error)
        {
            problem = error.Message;
            return null;
        }
    }

    /// <summary>Opens the SQL in an editor.</summary>
    private void OpenEditor()
    {
        if (_answer.Sql.Length != 0)
        {
            _shell.OpenEditor?.Invoke(Session, $"{_answer.Sql};", Title.Value.Text);
        }
    }

    /// <summary>Stores the question as a view.</summary>
    /// <returns>Completion of the dialog.</returns>
    private async Task SaveViewAsync()
    {
        if (_answer.Sql.Length == 0 || Write(true, out _) is not { } sql)
        {
            return;
        }

        await ViewForm.SaveAsync(_shell, _source, sql, _saved is null ? "my_question" : Title.Value.Text);
    }
}
