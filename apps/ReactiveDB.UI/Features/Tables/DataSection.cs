// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Shows the rows of a table or view, with filters, order, search and changes. Only the visible part of the table is in memory.</summary>
internal sealed class DataSection : ISection, IRowsOwner
{
    /// <summary>Tells that the rows cannot be read again because of unsaved changes.</summary>
    private const string NewStructure = "The structure of this table changed. Save or discard your changes, and then refresh again.";

    /// <summary>Shortest time between two reactions to changes of the database.</summary>
    private static readonly TimeSpan ChangeInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>What the section shows and how it reaches the application.</summary>
    private readonly SectionContext _context;

    /// <summary>Remembers how tables are shown.</summary>
    private readonly ArrangementMemory _memory;

    /// <summary>Identity of the table.</summary>
    private readonly string _key;

    /// <summary>Conditions of the rows.</summary>
    private readonly FilterBar _filters;

    /// <summary>Changes that are not saved.</summary>
    private readonly EditBar _edits;

    /// <summary>Buttons and menus.</summary>
    private readonly CommandButtons _buttons;

    /// <summary>Everything visible.</summary>
    private readonly TableLayout _view;

    /// <summary>Waits until the user stops typing.</summary>
    private readonly TypedSearch _typing;

    /// <summary>Subscriptions of the section.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Stops every operation when the page closes.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Filters, order and columns.</summary>
    private TableArrangement _arrangement;

    /// <summary>Subscriptions to the present rows.</summary>
    private MultipleDisposable? _following;

    /// <summary>Stops opening the table.</summary>
    private CancellationTokenSource? _opening;

    /// <summary>State of the database when the rows were read, or null when the source has no versions.</summary>
    private long? _version;

    /// <summary>Whether the database changed while the section was hidden or busy.</summary>
    private bool _isStale;

    /// <summary>Whether the commands know a current cell.</summary>
    private bool _hasCell;

    /// <summary>Whether the user can see the section.</summary>
    private bool _isVisible;

    /// <summary>Whether the search text is being changed by the section.</summary>
    private bool _isUpdating;

    /// <summary>Initializes a new instance of the <see cref="DataSection"/> class.</summary>
    /// <param name="context">What the section shows.</param>
    /// <param name="memory">Remembers how tables are shown.</param>
    private DataSection(SectionContext context, ArrangementMemory memory)
    {
        _context = context;
        _memory = memory;
        _key = PageKey.Of(TablesFeature.Kind, context.Session, context.Item);
        _arrangement = memory.Get(_key);
        _buttons = new(context.Shell, () => Target);
        _filters = FilterBar.Create(filters => Apply(Wanted with { Filters = filters }), Check, () => Grid.Focus());
        _edits = EditBar.Create(
            [
                Emphasized(_buttons.Create(TableCommandIds.Save)),
                _buttons.Create(TableCommandIds.Discard, "Discard"),
                _buttons.Create(TableCommandIds.Preview, "Preview SQL"),
                _buttons.Create(TableCommandIds.Undo, "Undo"),
                _buttons.Create(TableCommandIds.Redo, "Redo"),
            ],
            () => Saver?.ShowProblem());
        var form = RowForm.Create(new(
            Move,
            Expand,
            LookUp,
            Links,
            Follow,
            () => ToggleForm(false),
            context.Shell.Work.Report));
        _view = TableLayout.Create(GridPanel.Create(context.Shell.Work.Report), form, _filters, _edits, context.Shell.Settings);

        _typing = new(Grid, isEntered => ApplyFind(!isEntered && Current.HasKeyboard));
    }

    /// <inheritdoc/>
    public Control View => _view;

    /// <inheritdoc/>
    public bool IsChanged => CanSave;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas
    {
        get
        {
            var areas = new List<Control>();
            foreach (var area in (ReadOnlySpan<Control>)[_view.Tools, _filters, Panel, _view.Form, _edits])
            {
                if (area.IsEffectivelyVisible)
                {
                    areas.Add(area);
                }
            }

            return areas;
        }
    }

    /// <inheritdoc/>
    public RowsOffer? Offer
    {
        get
        {
            if (Rows is null)
            {
                return null;
            }

            Remember();
            return new(Item.Name, Session, Item, Sql(), null);
        }
    }

    /// <summary>Gets the source.</summary>
    internal IDataSession Session => _context.Session;

    /// <summary>Gets the table or view.</summary>
    internal CatalogItem Item => _context.Item!;

    /// <summary>Gets the rows, or null before they are opened.</summary>
    internal TableRows? Rows { get; private set; }

    /// <summary>Gets the actions for rows that can be edited, or null.</summary>
    internal RowActions? Actions { get; private set; }

    /// <summary>Gets the editor of the cells, or null.</summary>
    internal CellEditing? Editing { get; private set; }

    /// <summary>Gets the storage of the changes, or null.</summary>
    internal RowSaver? Saver { get; private set; }

    /// <summary>Gets how the rows are shown.</summary>
    internal TableArrangement Arrangement => _arrangement;

    /// <summary>Gets a value indicating whether anything is not saved.</summary>
    internal bool HasChanges => Rows is { HasChanges: true };

    /// <summary>Gets a value indicating whether there is something to save. A value that is being typed and a change that still reads its rows become changes first.</summary>
    internal bool CanSave => HasChanges || Rows is { IsChanging: true } || Editing is { IsOpen: true } || _view.Form.HasInput;

    /// <summary>Gets a value indicating whether rows can be changed now.</summary>
    internal bool CanEdit => Rows is { Edits: not null, IsSaving: false };

    /// <summary>Gets a value indicating whether a cell is current.</summary>
    internal bool HasCell => Rows is not null && Grid.Current is not null;

    /// <summary>Gets the current column of the table, or the first one without rows.</summary>
    internal int CurrentColumn => Grid.Current?.Column ?? 0;

    /// <summary>Gets a value indicating whether a filter, search or order is active.</summary>
    internal bool IsArranged => _arrangement.IsFiltered || _arrangement.Sort.Count != 0;

    /// <summary>Gets a value indicating whether rows are read again whenever the database changes.</summary>
    internal bool RefreshesAutomatically => _memory.RefreshesAutomatically;

    /// <summary>Gets a value indicating whether the current row is shown as a form.</summary>
    internal bool ShowsForm => _view.ShowsForm;

    /// <summary>Gets the text to search for as it is typed now.</summary>
    private string TypedFind => _view.Find.Text?.Trim() ?? string.Empty;

    /// <summary>Gets how the rows are shown together with a search text whose search has not started. A change of the conditions or the order must not remove it.</summary>
    private TableArrangement Wanted => _typing.IsWaiting ? _arrangement with { Find = TypedFind } : _arrangement;

    /// <summary>Gets a value indicating whether other rows must not replace the present ones, because the user has changed a value or is about to, for example in an open list of the form.</summary>
    private bool KeepsRows => IsChanged || (Rows is not null && (_context.Shell.Dialogs.IsOpen || Editing is { IsAsking: true } || _view.Form.IsUsed));

    /// <summary>Gets the grid.</summary>
    private ResultGrid Grid => Panel.Grid;

    /// <summary>Gets the progress and the failures of the rows.</summary>
    private RowsStatus Status => field ??= new(this, _view, CancelLoading);

    /// <summary>Gets the row that the user works with.</summary>
    private CurrentRow Current => field ??= new(this, _view, _edits, Commit, _context.Shell.Work.Report);

    /// <summary>Gets the grid with its scroll bars.</summary>
    private GridPanel Panel => _view.Panel;

    /// <summary>Gets what the commands of the section act on, whatever was used last.</summary>
    private CommandTarget Target => new(_context.Shell, Session, Item, Page);

    /// <summary>Gets the page of the table, or null while it is being created.</summary>
    private IPage? Page => _context.Shell.Pages.Find(_key, Session);

    /// <summary>Gets a value indicating whether replacing the rows would disturb the user.</summary>
    private bool IsBusy => IsChanged || Rows is { IsSaving: true } || _context.Shell.Dialogs.IsOpen || Current.HasManyRows;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_closing.IsCancellationRequested)
        {
            return;
        }

        Remember();
        await _closing.CancelAsync();
        _typing.Stop();
        Status.Stop();
        _following?.Dispose();
        _subscriptions.Dispose();
        _opening?.Dispose();

        // The grid lets go of the rows first.
        Panel.Dispose();
        if (Rows is { } rows)
        {
            Rows = null;
            await rows.DisposeAsync();
        }

        _closing.Dispose();
    }

    /// <inheritdoc/>
    public void Focus()
    {
        if (_view.ShowsOnlyForm)
        {
            _view.Form.FocusField(Grid.Current?.Column ?? -1);
            return;
        }

        _ = Grid.Focus();
    }

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        _isVisible = isVisible;
        UpdateButtons();
        if (!isVisible)
        {
            Commit();
            Remember();
        }
        else if (_isStale)
        {
            OnDatabaseChanged();
        }
    }

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        var shell = _context.Shell;
        if (TableKeys.Find(key, modifiers, FocusFinder.Current(_view) is TextBox) is not { } id || shell.Commands.Find(id) is not { } command)
        {
            return false;
        }

        if (Refuses(id))
        {
            return true;
        }

        // Without changes, the keys that save a query elsewhere must not ask for an editor.
        if (id == TableCommandIds.Save || command.IsReady(Target))
        {
            _ = shell.Commands.RunAsync(command, Target);
            return true;
        }

        if (Rows is not null || _opening is null)
        {
            return false;
        }

        // The key would otherwise be ignored without a word until the table is open.
        shell.Work.Report("The rows are still loading. Try again in a moment.");
        return true;
    }

    /// <inheritdoc/>
    public ValueTask<bool> CanCloseAsync()
    {
        Commit();
        return Saver?.CanCloseAsync(SaveAsync) ?? ValueTask.FromResult(true);
    }

    /// <summary>Creates the section and starts to open the table.</summary>
    /// <param name="context">What the section shows.</param>
    /// <param name="memory">Remembers how tables are shown.</param>
    /// <returns>The section.</returns>
    internal static DataSection Create(SectionContext context, ArrangementMemory memory)
    {
        var section = new DataSection(context, memory);
        section.CreateTools();
        section.Connect();
        _ = section.OpenAsync();
        return section;
    }

    /// <summary>Shows the statement that the rows come from.</summary>
    /// <returns>A query without a row limit, with the visible columns in their order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Sql() => Session.Dialect.Select(RowOrder.Complete(_arrangement.ShownQuery(Rows!.Table)));

    /// <summary>Opens the query of the rows in an editor.</summary>
    internal void ShowSql()
    {
        Remember();
        _context.Shell.OpenEditor?.Invoke(Session, Sql(), $"Rows of {Item.Name}");
    }

    /// <summary>Reads the rows again and keeps the position. A table whose structure changed is opened again.</summary>
    /// <returns>Completion of the request.</returns>
    internal async Task RefreshAsync()
    {
        Commit();
        if (Rows is not { } rows)
        {
            await OpenAsync();
            return;
        }

        var isCurrent = await rows.IsCurrentAsync(_closing.Token);
        if (!ReferenceEquals(rows, Rows))
        {
            return;
        }

        if (isCurrent)
        {
            Reload();
            return;
        }

        if (rows.HasChanges)
        {
            _context.Shell.Work.Report(NewStructure);
            return;
        }

        Remember();
        await OpenAsync();
    }

    /// <summary>Turns automatic refreshing on or off for every table.</summary>
    /// <param name="isOn">New state.</param>
    internal void RefreshAutomatically(bool isOn)
    {
        _memory.RefreshesAutomatically = isOn;
        _context.Shell.Work.Report(isOn ? "Rows are read again whenever the database changes." : "Rows are read again only when you ask for it.");
        if (!isOn || !_view.Notice.IsVisible || IsBusy)
        {
            return;
        }

        _view.Notice.Hide();
        _ = _context.Shell.Commands.RunAsync(TableCommandIds.Refresh, Target);
    }

    /// <summary>Opens the form for a new condition on the current column.</summary>
    /// <param name="column">Column of the table, or -1 for the current one.</param>
    internal void AddFilter(int column = -1)
    {
        Commit();
        ShowRows();
        _filters.Open(column >= 0 ? column : CurrentColumn);
    }

    /// <summary>Filters by the current value.</summary>
    /// <param name="comparison">Whether to show or to hide the rows with it.</param>
    internal void FilterByValue(FilterOperator comparison)
    {
        if (Rows is not { } rows || Grid.Current is not { } cell)
        {
            return;
        }

        var values = rows.Rows.Loaded(cell.Row);
        if (values is null || values[cell.Column] is DefaultValue or RejectedText)
        {
            _context.Shell.Work.Report(values is null ? EditBuffer.Loading : "Save this value before you filter by it.");
            return;
        }

        var condition = FilterParser.FromValue(rows.Table.Columns[cell.Column], rows.Format(cell.Column), values[cell.Column], comparison);
        if (Check(condition) is { } problem)
        {
            _context.Shell.Work.Report(problem);
            return;
        }

        Apply(Wanted with { Filters = [.. _arrangement.Filters, condition] });
    }

    /// <summary>Shows only rows that meet conditions, for example those that belong to a row of another table.</summary>
    /// <param name="conditions">Conditions.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowOnly(IReadOnlyList<FilterCondition> conditions) => Apply(_arrangement with { Filters = conditions, Find = string.Empty });

    /// <summary>Removes the conditions, the search and the order.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowAll() => Apply(_arrangement with { Filters = [], Find = string.Empty, Sort = [] });

    /// <summary>Orders the rows by one column.</summary>
    /// <param name="column">Column of the table.</param>
    /// <param name="descending">Whether the largest value comes first, or null to leave the column out.</param>
    /// <param name="adds">Whether the present sort keys stay.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Sort(int column, bool? descending, bool adds) => Apply(Wanted.SortedBy(Rows!.Table.Columns[column].Name, descending, adds));

    /// <summary>Moves the keyboard to the search text.</summary>
    internal void FocusFind()
    {
        ShowRows();
        _ = _view.Find.Focus(NavigationMethod.Tab);
        _view.Find.SelectAll();
    }

    /// <summary>Adds an empty row and moves the keyboard to its first value.</summary>
    internal void AddRow()
    {
        if (Actions!.Refuses())
        {
            return;
        }

        Commit();
        Actions.Add();
    }

    /// <summary>Changes many rows. While they are being read, nothing else changes them, and saving waits.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Completion of the change.</returns>
    internal async Task ChangeAsync(Func<RowActions, Task> change)
    {
        // Text that was typed before belongs to the state that is changed.
        Commit();
        if (!Current.IsReady())
        {
            return;
        }

        var before = FocusFinder.Current(_view);
        var running = Actions!.RunAsync(change);
        await (running.IsCompleted ? running : LockAsync(running, before));
    }

    /// <summary>Takes the last edit back.</summary>
    internal void Undo()
    {
        Actions!.Undo();
        ShowState();
    }

    /// <summary>Shows or hides the current row as a form.</summary>
    /// <param name="isShown">Whether it is shown.</param>
    internal void ToggleForm(bool isShown)
    {
        Commit();
        _view.ShowForm(isShown);
        ShowRow();
        UpdateButtons();
        if (isShown)
        {
            _view.Form.FocusField(Grid.Current?.Column ?? -1);
        }
        else
        {
            _ = Grid.Focus();
        }
    }

    /// <summary>Chooses the visible columns, their order and the frozen ones.</summary>
    /// <returns>Completion of the dialog.</returns>
    internal async Task ChooseColumnsAsync()
    {
        if (Rows is not { } rows)
        {
            return;
        }

        Commit();
        var columns = Grid.Columns;
        var states = new List<ColumnState>(columns.All);
        foreach (var column in columns.Order)
        {
            var model = rows.Table.Columns[column];
            states.Add(new(column, model.Name, model.Type, !columns.StateOf(column).IsHidden));
        }

        var chooser = ColumnChooser.Create(states, columns.LastFrozen);
        var isAccepted = await _context.Shell.Dialogs.ShowAsync($"Columns of {Item.Name}", chooser, "Apply", _ => chooser.HasShown
            ? Task.CompletedTask
            : throw new InputException("Show at least one column."));
        Focus();
        if (!isAccepted || !ReferenceEquals(rows, Rows))
        {
            return;
        }

        var order = new List<int>(chooser.Columns.Count);
        var hidden = new HashSet<int>();
        foreach (var column in chooser.Columns)
        {
            order.Add(column.Index);
            _ = !column.IsShown && hidden.Add(column.Index);
        }

        Grid.ArrangeColumns(order, hidden, chooser.Frozen);
        Remember();
        Status.Update();
        ShowRow();
    }

    /// <summary>Stores the changes.</summary>
    /// <returns>Whether everything is stored now.</returns>
    internal async Task<bool> SaveAsync()
    {
        while (Rows is { IsChanging: true } rows)
        {
            // Pasted rows that are still being read belong to the changes.
            await rows.Changing;
        }

        if (_closing.IsCancellationRequested)
        {
            return false;
        }

        Commit();
        if (Saver is not { } saver)
        {
            return false;
        }

        // Saving can change the key by which the current row is found afterwards.
        ShowRow();
        var before = FocusFinder.Current(_view);
        var saving = saver.SaveAsync();
        try
        {
            await LockAsync(saving, before);
        }
        finally
        {
            if (_isStale && !_closing.IsCancellationRequested)
            {
                // Somebody else changed the database during the work.
                OnDatabaseChanged();
            }
        }

        return await saving;
    }

    /// <summary>Opens the current value in a larger window.</summary>
    /// <returns>Completion of the dialog.</returns>
    internal Task OpenValueAsync()
    {
        ShowRow();
        return Grid.Current is not { } cell ? Task.CompletedTask : Editing?.ExpandAsync(cell.Row, cell.Column) ?? InspectAsync(cell.Row, cell.Column);
    }

    /// <summary>Lists the rows to which the current row refers. The key of the current column comes first.</summary>
    /// <returns>The links.</returns>
    internal List<RowLink> Outgoing()
    {
        if (Rows is not { } rows || Grid.Current is not { } cell || rows.Rows.Loaded(cell.Row) is not { } values)
        {
            return [];
        }

        var links = RelatedRows.Outgoing(rows.Table, values);
        if (RelatedRows.KeyOf(rows.Table, rows.Table.Columns[cell.Column].Name) is { } key && links.Find(link => link.Item == key.Target) is { } first)
        {
            _ = links.Remove(first);
            links.Insert(0, first);
        }

        return links;
    }

    /// <summary>Lists the rows that refer to the current row.</summary>
    /// <returns>The links.</returns>
    internal List<RowLink> Incoming() =>
        Rows is { } rows && Grid.Current is { } cell && rows.Rows.Loaded(cell.Row) is { } values ? RelatedRows.Incoming(rows.Table, rows.Referring, values) : [];

    /// <summary>Opens related rows.</summary>
    /// <param name="link">Related rows.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Follow(RowLink link)
    {
        if (_context.Shell.OpenTable(Session, link.Item, SectionIds.Data)?.Current is DataSection section)
        {
            section.ShowOnly(link.Conditions);
        }
    }

    /// <summary>Marks the button that matters most.</summary>
    /// <param name="button">Button.</param>
    /// <returns>The same button.</returns>
    private static Button Emphasized(Button button)
    {
        Build.Emphasize(button);
        return button;
    }

    /// <summary>Creates the tools above the rows.</summary>
    private void CreateTools()
    {
        var more = Build.IconAction(Icons.More, "More commands for these rows", static () => { });
        more.Click += (_, _) => new MenuFlyout
        {
            ItemsSource = _buttons.Menu(
                TableCommandIds.Duplicate,
                TableCommandIds.FillDown,
                TableCommandIds.Paste,
                TableCommandIds.Revert,
                string.Empty,
                TableCommandIds.ShowAll,
                TableCommandIds.Automatic,
                TableCommandIds.ShowSql,
                CommandIds.Export,
                CommandIds.Import,
                string.Empty,
                TableCommandIds.UndoSaved,
                TableCommandIds.History),
            Placement = PlacementMode.BottomEdgeAlignedLeft,
        }.ShowAt(more);
        _view.Tools.Children.AddRange(
        [
            _buttons.Create(TableCommandIds.Add),
            _buttons.Create(TableCommandIds.Delete, "Delete"),
            _buttons.Create(TableCommandIds.Filter),
            _buttons.Create(TableCommandIds.Columns, "Columns…"),
            _buttons.Create(TableCommandIds.Form, "Form"),
            _buttons.Create(TableCommandIds.Refresh, "Refresh"),
            more,
            _view.Find,
        ]);
        _view.Find.TextChanging += (_, _) =>
        {
            if (_isUpdating)
            {
                _typing.Stop();
                return;
            }

            _typing.Restart();
        };
        _view.Find.KeyDown += (_, e) => OnFindKey(e);
    }

    /// <summary>Follows the grid and the source.</summary>
    private void Connect()
    {
        var menus = new TableMenus(this, _buttons);
        Panel.Commands = menus.Create;
        Panel.OffersValue = false;
        Panel.Prepare = request => Current.IsReady(false) ? request with { Table = Names.Of(Session, Item), Dialect = Session.Dialect } : null;
        _ = Grid.HeaderPressed.Subscribe(OnHeaderPressed).DisposeWith(_subscriptions);
        _ = Grid.EditRequested.Subscribe(Current.Edit).DisposeWith(_subscriptions);
        _ = Grid.Opened.Subscribe(_ => _context.Shell.Commands.RunAsync(TableCommandIds.OpenValue, Target)).DisposeWith(_subscriptions);
        _ = Grid.Selected.Subscribe(_ => OnSelected()).DisposeWith(_subscriptions);
        Grid.AddHandler(InputElement.KeyDownEvent, OnGridKey, RoutingStrategies.Tunnel);

        Grid.PointerMoved += (_, e) => ShowErrorTip(e);
        if (Session.Changes is { } changes)
        {
            _ = changes.Sample(ChangeInterval).ObserveOn(AvaloniaScheduler.For(Dispatcher.UIThread)).Subscribe(_ => OnDatabaseChanged()).DisposeWith(_subscriptions);
        }
    }

    /// <summary>Opens the table and shows its rows. Another call replaces a running one.</summary>
    /// <returns>Completion of the display.</returns>
    private async Task OpenAsync()
    {
        if (_opening is { } running)
        {
            await running.CancelAsync();
        }

        using var opening = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _opening = opening;
        Status.Start();
        try
        {
            Seen();
            var arrangement = _arrangement;
            var rows = await TableRows.OpenAsync(Session, Item, arrangement, opening.Token, RowFollower.ApplyAsync);
            if (Rows is not null)
            {
                // The earlier rows stay until the current one can be looked for in the new ones.
                await CellPlace.ArriveAsync(rows, Grid, opening.Token);
            }

            if (opening.IsCancellationRequested)
            {
                await rows.DisposeAsync();
                opening.Token.ThrowIfCancellationRequested();
            }

            if (_typing.IsWaiting)
            {
                // The rows would replace a search text that is still being typed.
                ApplyFind(Current.HasKeyboard);
            }

            if (KeepsRows)
            {
                // The earlier rows stay until the changes are saved or discarded.
                await rows.DisposeAsync();
                (_isStale, _version) = (true, null);
                _context.Shell.Work.Report(NewStructure);
                Status.Update();
                return;
            }

            var isChosen = Rows is not null && Current.IsChosen;
            await AttachAsync(rows);
            if (!arrangement.HasSameRows(_arrangement))
            {
                // Conditions of a related row, or another order, arrived while the table was being opened.
                Apply(_arrangement, isChosen);
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested || !ReferenceEquals(_opening, opening))
        {
            return;
        }
        catch (Exception error)
        {
            Status.ShowFailure(error, Build.Action("Try again", "Load the rows again", () => _ = OpenAsync()));
        }
        finally
        {
            if (ReferenceEquals(_opening, opening))
            {
                _opening = null;
            }
        }
    }

    /// <summary>Shows other rows and releases the earlier ones.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Completion of the release.</returns>
    private async Task AttachAsync(TableRows rows)
    {
        var previous = Rows;
        var place = previous is null ? null : CellPlace.Of(previous, Grid);
        if (previous is not null)
        {
            // Widths and the form can have changed while the table was being opened.
            Remember();
        }

        _following?.Dispose();
        Rows = rows;
        Actions = rows.Edits is null ? null : new(_context.Shell, rows, Grid, FocusValue, _closing.Token);
        Editing = Actions is { } actions ? new(_context.Shell, rows, actions, Grid) : null;
        Saver = Actions is { } saved ? new(_context.Shell, rows, saved, Current.GoTo, Reload) : null;
        Grid.IsEditable = Editing is not null;
        Grid.Marks = rows.Edits is { } marked ? new EditMarks(marked) : null;
        Grid.Show(rows.Rows);
        Arrange(rows);
        ShowRestriction(rows.Table);
        ShowArrangement();
        if (_arrangement.ShowsForm != _view.ShowsForm)
        {
            _view.ShowForm(_arrangement.ShowsForm);
        }

        Current.Return(rows, place);
        ShowRow();
        Status.Update();
        _following = Watch(rows);
        UpdateButtons();
        _ = FindReferringAsync(rows);
        if (previous is not null)
        {
            await previous.DisposeAsync();
        }
    }

    /// <summary>Offers the rows of other tables as soon as they are known.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Completion of the search.</returns>
    private async Task FindReferringAsync(TableRows rows)
    {
        try
        {
            await rows.FindReferringAsync(_closing.Token);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error)
        {
            _context.Shell.Work.Report(error);
            return;
        }

        if (!ReferenceEquals(rows, Rows))
        {
            return;
        }

        ShowRow();
        UpdateButtons();
    }

    /// <summary>Explains why the rows cannot be changed.</summary>
    /// <param name="table">Table.</param>
    private void ShowRestriction(TableModel table)
    {
        _view.Restriction.Text = table.ReadOnlyReason;
        _view.Restriction.IsVisible = table.ReadOnlyReason is not null;
    }

    /// <summary>Displays the progress and the changes of rows as they happen.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Subscriptions that end when other rows are shown.</returns>
    private MultipleDisposable Watch(TableRows rows)
    {
        var ui = AvaloniaScheduler.For(Dispatcher.UIThread);
        var following = new MultipleDisposable();
        _ = rows.Pages.Status.ObserveOn(ui).Subscribe(_ => Status.Update()).DisposeWith(following);
        _ = rows.Edits?.Summary.ObserveOn(ui).Subscribe(OnEdited).DisposeWith(following);
        _ = rows.Rows.Changed?.ObserveOn(ui).Subscribe(_ => ShowRow()).DisposeWith(following);
        return following;
    }

    /// <summary>Reads the rows again without asking whether the table is still the same.</summary>
    private void Reload()
    {
        Seen();
        Rows!.Pages.Refresh();
    }

    /// <summary>Remembers which state of the database is about to be read, and removes the notice about an earlier change.</summary>
    private void Seen()
    {
        _isStale = false;
        _version = CurrentVersion();
        _view.Notice.Hide();
    }

    /// <summary>Gets the state of the database that holds the table.</summary>
    /// <returns>The version, or null when the source has none.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private long? CurrentVersion() => NativeDatabases.StoreOf(Session, Item)?.Current.Version;

    /// <summary>Finds out whether the database is still in the state that was read.</summary>
    /// <returns>True when nothing was committed since then. False when something was, or when the source has no versions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsUpToDate() => CurrentVersion() is { } version && version == _version;

    /// <summary>Restores the columns.</summary>
    /// <param name="rows">Rows whose columns are shown.</param>
    private void Arrange(TableRows rows)
    {
        var columns = Grid.Columns;
        if (columns.All != rows.Columns || columns.All == 0)
        {
            return;
        }

        foreach (var (name, width) in _arrangement.Widths)
        {
            var column = rows.IndexOf(name);
            if (column < 0)
            {
                continue;
            }

            columns.Resize(columns.PositionOf(column), width);
            columns.StateOf(column).Measured = int.MaxValue;
        }

        var (order, hidden) = _arrangement.Columns(rows.Table);
        Grid.ArrangeColumns(order, hidden, _arrangement.LastFrozen is { } frozen ? rows.IndexOf(frozen) : -1);
    }

    /// <summary>Stores how the rows are shown.</summary>
    private void Remember()
    {
        if (Rows is { } rows && Grid.Columns is { All: > 0 } columns && columns.All == rows.Columns)
        {
            var names = new List<string>(columns.All);
            var hidden = new HashSet<string>(StringComparer.Ordinal);
            var widths = new Dictionary<string, double>(StringComparer.Ordinal);
            var isMoved = false;
            foreach (var column in columns.Order)
            {
                isMoved |= column != names.Count;
                var name = rows.Table.Columns[column].Name;
                var state = columns.StateOf(column);
                names.Add(name);
                _ = state.IsHidden && hidden.Add(name);
                if (state.Measured == int.MaxValue)
                {
                    widths[name] = state.Width;
                }
            }

            _arrangement = _arrangement with
            {
                // Columns in the order of the table follow it when its structure changes.
                Order = isMoved ? names : [],
                Hidden = hidden,
                Widths = widths,
                LastFrozen = columns.LastFrozen < 0 ? null : rows.Table.Columns[columns.LastFrozen].Name,
                ShowsForm = _view.ShowsForm,
            };
        }

        _memory.Set(_key, _arrangement);
    }

    /// <summary>Writes the text that is being typed into its row.</summary>
    private void Commit()
    {
        Editing?.Commit();
        _view.Form.Commit();
    }

    /// <summary>Stops the source. Rows that were about to be replaced stay with their conditions and order.</summary>
    private void CancelLoading()
    {
        if (_opening is { } opening)
        {
            _ = opening.CancelAsync();
            return;
        }

        if (Rows is { } rows && rows.Pages.Cancel() && Status.Shown is { } shown)
        {
            _arrangement = _arrangement with { Filters = shown.Filters, Find = shown.Find, Sort = shown.Sort };
            ShowArrangement();
            UpdateButtons();
            Remember();
        }

        Focus();
    }

    /// <summary>Shows other rows of the table.</summary>
    /// <param name="arrangement">Conditions and order.</param>
    /// <param name="keepsRow">Whether the user works with a row already, which stays the current one as long as it is shown. Otherwise the first row becomes it.</param>
    private void Apply(TableArrangement arrangement, bool keepsRow = false)
    {
        Commit();
        _arrangement = arrangement;
        if (Rows is not { } rows)
        {
            return;
        }

        Seen();
        ShowArrangement();
        Current.Replace(rows, arrangement.Query(rows.Table), keepsRow);
        UpdateButtons();
        Remember();
    }

    /// <summary>Shows the conditions, the search text and the sort marks.</summary>
    private void ShowArrangement()
    {
        _filters.Show(Rows!, _arrangement.Filters);
        var sorts = new List<GridSort>(_arrangement.Sort.Count);
        foreach (var key in _arrangement.Sort)
        {
            var column = Rows!.IndexOf(key.Column);
            if (column >= 0)
            {
                sorts.Add(new(column, key.Descending, sorts.Count + 1));
            }
        }

        Grid.Sorts = sorts;
        if (TypedFind == _arrangement.Find)
        {
            return;
        }

        _isUpdating = true;
        _view.Find.Text = _arrangement.Find;
        _isUpdating = false;
    }

    /// <summary>Asks the source whether it can use a condition.</summary>
    /// <param name="condition">Condition.</param>
    /// <returns>What is wrong, or null.</returns>
    private string? Check(FilterCondition condition)
    {
        try
        {
            _ = Session.Dialect.Count(new(Rows!.Table, [condition.Filter], [], null));
            return null;
        }
        catch (ArgumentException error)
        {
            return error.Message;
        }
    }

    /// <summary>Searches for the typed text.</summary>
    /// <param name="keepsRow">Whether the user went on to a row before the search started.</param>
    private void ApplyFind(bool keepsRow = false)
    {
        _typing.Stop();
        if (TypedFind != _arrangement.Find)
        {
            Apply(_arrangement with { Find = TypedFind }, keepsRow);
        }
    }

    /// <summary>Handles the keys of the search text.</summary>
    /// <param name="e">Key details.</param>
    private void OnFindKey(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
            {
                ApplyFind();
                break;
            }

            case Key.Down:
            {
                ApplyFind();
                Focus();
                break;
            }

            case Key.Escape:
            {
                _view.Find.Text = string.Empty;
                ApplyFind();
                Focus();
                break;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }

    /// <summary>Handles keys that the grid would use for something else, or not at all.</summary>
    /// <param name="sender">Grid.</param>
    /// <param name="e">Key details.</param>
    private void OnGridKey(object? sender, KeyEventArgs e)
    {
        if (!ReferenceEquals(e.Source, Grid))
        {
            return;
        }

        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.Alt } or { Key: Key.F2, KeyModifiers: KeyModifiers.Shift })
        {
            e.Handled = HandleKey(e.Key, e.KeyModifiers);
        }
        else if (e.Key is Key.Escape && _view.Cancel.IsVisible)
        {
            CancelLoading();
            e.Handled = true;
        }
        else if (Rows is { Edits: not null })
        {
            e.Handled = HasCell ? EditByKey(e) : (Gestures.IsDelete(e.Key) || ValueInput.IsOpening(e)) && Current.AsksForRow();
        }
    }

    /// <summary>
    /// Says why the key of a command does nothing now, because it would be ignored without a word: while the changes are being stored, and while no row is selected.
    /// </summary>
    /// <param name="id">Command identifier.</param>
    /// <returns>Whether there is a reason.</returns>
    private bool Refuses(string id) => (Rows is { IsSaving: true } && TableKeys.Changes(id) && Actions!.Refuses()) || (TableKeys.NeedsRow(id) && Current.AsksForRow());

    /// <summary>Handles the keys that change the current cell without a command of their own.</summary>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the key was used.</returns>
    private bool EditByKey(KeyEventArgs e)
    {
        if (Gestures.IsDelete(e.Key) && e.KeyModifiers is KeyModifiers.None)
        {
            if (!Actions!.Refuses())
            {
                _ = _context.Shell.Commands.RunAsync(Actions.SelectsRows ? TableCommandIds.Delete : TableCommandIds.SetNull, Target);
            }

            return true;
        }

        if (e is { Key: Key.Tab, KeyModifiers: KeyModifiers.None or KeyModifiers.Shift })
        {
            return Editing!.Skip(e.KeyModifiers is KeyModifiers.None ? 1 : -1);
        }

        if (!ValueInput.IsOpening(e))
        {
            return false;
        }

        Current.OpenChoices();
        return true;
    }

    /// <summary>Orders the rows by a pressed column: ascending, then descending, then not at all.</summary>
    /// <param name="press">Column, and whether the present sort keys stay.</param>
    private void OnHeaderPressed((int Column, bool Add) press)
    {
        if (Rows is not { } rows)
        {
            return;
        }

        var name = rows.Table.Columns[press.Column].Name;
        bool? descending = false;
        foreach (var key in _arrangement.Sort)
        {
            if (key.Column == name && (press.Add || _arrangement.Sort.Count == 1))
            {
                descending = key.Descending ? null : true;
            }
        }

        Sort(press.Column, descending, press.Add);
        _ = Grid.Focus();
    }

    /// <summary>Tells that the database changed, or reads the rows again.</summary>
    private void OnDatabaseChanged()
    {
        if (Rows is not { } rows || _closing.IsCancellationRequested || IsUpToDate())
        {
            return;
        }

        if (!_isVisible || rows.IsSaving)
        {
            _isStale = true;
            return;
        }

        // Unsaved changes come first. The rows are read again when there are none.
        _isStale = _memory.RefreshesAutomatically && IsBusy;
        if (_memory.RefreshesAutomatically && !_isStale)
        {
            _ = _context.Shell.Commands.RunAsync(TableCommandIds.Refresh, Target);
            return;
        }

        if (!_view.Notice.IsVisible)
        {
            AnnounceChange();
        }
    }

    /// <summary>Offers to read the rows again.</summary>
    private void AnnounceChange()
    {
        var automatic = new CheckBox { Content = Build.Label("Refresh automatically"), IsChecked = _memory.RefreshesAutomatically };
        Avalonia.Automation.AutomationProperties.SetName(automatic, "Refresh automatically");
        automatic.IsCheckedChanged += (_, _) => RefreshAutomatically(automatic.IsChecked is true);
        _view.Notice.Show(
            "The database changed since these rows were read.",
            Build.Action("Refresh", "Read the rows again and keep the position (F5)", () => _ = _context.Shell.Commands.RunAsync(TableCommandIds.Refresh, Target)),
            automatic);
    }

    /// <summary>Shows in the form and in the buttons whether the rows can be changed now.</summary>
    private void ShowState()
    {
        ShowRow();
        UpdateButtons();
    }

    /// <summary>Locks the inputs until the rows are saved or changed. Buttons and lists that cannot be used meanwhile lose the keyboard, and receive it again.</summary>
    /// <param name="work">Running work.</param>
    /// <param name="before">Control that had the keyboard before, or null.</param>
    /// <returns>Completion of the work.</returns>
    private async Task LockAsync(Task work, InputElement? before)
    {
        ShowState();
        var during = FocusFinder.Current(_view);
        try
        {
            await work;
        }
        finally
        {
            if (!_closing.IsCancellationRequested)
            {
                // The rows can have been counted meanwhile. A new row that is not stored stays selected.
                ShowState();
                if (!ReferenceEquals(before, during) && ReferenceEquals(FocusFinder.Current(_view), during) && before?.Focus() is not true)
                {
                    Focus();
                }
            }
        }
    }

    /// <summary>Reads the names and conditions of the commands again.</summary>
    private void UpdateButtons()
    {
        _hasCell = HasCell;
        _buttons.Update();
    }

    /// <summary>Follows the current cell, which is missing while there are no rows.</summary>
    private void OnSelected()
    {
        ShowRow();
        if (_hasCell != HasCell)
        {
            UpdateButtons();
            _context.Update();
        }

        if (_isStale && !IsBusy)
        {
            // Many selected rows kept the present ones in their places.
            OnDatabaseChanged();
        }
    }

    /// <summary>Shows the numbers of changes.</summary>
    /// <param name="summary">Changes.</param>
    private void OnEdited(EditSummary summary)
    {
        Rows?.Pages.Hold(summary.Added != 0);
        var isLeft = summary.Total == 0 && FocusFinder.IsWithin(_edits);
        _edits.Show(summary);
        if (isLeft)
        {
            Focus();
        }

        UpdateButtons();
        _context.Update();
        Status.Update();
        ShowRow();
        if (summary.Total == 0 && _isStale)
        {
            OnDatabaseChanged();
        }
    }

    /// <summary>Moves the keyboard to a value of the current row, in the form when that is where the user works.</summary>
    /// <param name="column">Column of the table, or -1 for the first one.</param>
    private void FocusValue(int column)
    {
        if (_view.ShowsOnlyForm || FocusFinder.IsWithin(_view.Form))
        {
            _view.Form.FocusField(column);
        }
        else
        {
            _ = Grid.Focus();
        }
    }

    /// <summary>Closes the form when it has taken the place of the rows and the tools that belong to them.</summary>
    private void ShowRows()
    {
        if (_view.ShowsOnlyForm)
        {
            ToggleForm(false);
        }
    }

    /// <summary>Shows the current row in the form, and its mistake.</summary>
    private void ShowRow()
    {
        if (Rows is { } rows && !_closing.IsCancellationRequested)
        {
            Current.Show(rows);
        }
    }

    /// <summary>Opens a value of the row in the form in a larger window.</summary>
    /// <param name="column">Column of the table.</param>
    private void Expand(int column)
    {
        ShowRow();
        if (Grid.Current is { } cell)
        {
            _ = Editing?.ExpandAsync(cell.Row, column) ?? InspectAsync(cell.Row, column);
        }
    }

    /// <summary>Chooses the row of another table for a value of the row in the form.</summary>
    /// <param name="column">Column of the table.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void LookUp(int column) => Current.LookUp(column);

    /// <summary>Shows another row in the form.</summary>
    /// <param name="distance">Number of rows from the present one.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Move(int distance) => Current.Move(distance);

    /// <summary>Lists what is related to a row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The links.</returns>
    private IReadOnlyList<RowLink> Links(int row) =>
        Rows is { } rows && rows.Rows.Loaded(row) is { } values ? [.. RelatedRows.Outgoing(rows.Table, values), .. RelatedRows.Incoming(rows.Table, rows.Referring, values)] : [];

    /// <summary>Shows a value that cannot be edited.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task InspectAsync(int row, int column)
    {
        if (Rows is not { } rows)
        {
            return;
        }

        if (rows.Rows.Row(row) is not { } values)
        {
            _context.Shell.Work.Report(EditBuffer.Loading);
            return;
        }

        var value = values[column];
        var text = value is null ? string.Empty : await Task.Run(() => ValueText.For(value, rows.Format(column)));
        await ValueDialog.ShowAsync(_context.Shell, new(rows.Table.Columns[column].Name, rows.Format(column), rows.Table.ReadOnlyReason), value, text, static _ => { });
    }

    /// <summary>Explains the mistake below the pointer.</summary>
    /// <param name="e">Pointer details.</param>
    private void ShowErrorTip(PointerEventArgs e)
    {
        var error = Rows?.Edits is { } edits && Grid.CellAt(e.GetPosition(Grid)) is { } cell ? edits.Error(cell.Row, cell.Column) : null;
        if (Equals(ToolTip.GetTip(Grid), error))
        {
            return;
        }

        ToolTip.SetTip(Grid, error);
        ToolTip.SetIsOpen(Grid, error is not null);
    }
}
