// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Files.Lake;
using ReactiveDB.UI.Data.Files.Reports;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.DataFiles;

/// <summary>Shows what a data file or lake table tells about itself apart from its rows: one list at a time.</summary>
internal sealed class DetailsSection : ISection
{
    /// <summary>Smallest width of the list selector.</summary>
    private const double SelectorWidth = 170;

    /// <summary>Most lines of the text below the grid.</summary>
    private const int MaximumLines = 3;

    /// <summary>Space around the bar.</summary>
    private static readonly Thickness BarMargin = new(8, 6, 8, 6);

    /// <summary>Space around the texts below the grid.</summary>
    private static readonly Thickness NoteMargin = new(8, 3);

    /// <summary>Page and source.</summary>
    private readonly SectionContext _context;

    /// <summary>Session of the file.</summary>
    private readonly FileSession _session;

    /// <summary>Commands for the file, in the order of their buttons.</summary>
    private readonly IReadOnlyList<DetailsButton> _commands;

    /// <summary>Opens a state of a lake table.</summary>
    private readonly Func<CommandTarget, LakePoint, Task> _open;

    /// <summary>Selects a list.</summary>
    private readonly ComboBox _selector = new() { MinWidth = SelectorWidth, VerticalAlignment = VerticalAlignment.Stretch };

    /// <summary>Selector and actions.</summary>
    private readonly WrapPanel _bar = new() { Margin = BarMargin, ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Opens the selected state of a lake table.</summary>
    private readonly Button _openState;

    /// <summary>Stops a read.</summary>
    private readonly Button _stop;

    /// <summary>Progress, or the remark of the list.</summary>
    private readonly TextBlock _note = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Complete text of the current value, which its cell shows only in part.</summary>
    private readonly TextBlock _value = Build.Text(string.Empty);

    /// <summary>Explains why a list could not be read.</summary>
    private readonly ErrorPanel _error = new() { IsVisible = false };

    /// <summary>Grid with the rows.</summary>
    private readonly GridPanel _panel;

    /// <summary>Command buttons with the title of the only list that shows them, or null.</summary>
    private readonly List<(Button Button, AppCommand Command, string? List)> _buttons = [];

    /// <summary>Bar, grid and texts.</summary>
    private readonly DockPanel _view = new();

    /// <summary>Subscriptions to the grid and the session.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Rows in the grid.</summary>
    private RowList _rows = new();

    /// <summary>Stops the present read.</summary>
    private CancellationTokenSource? _loading;

    /// <summary>Description of the file, or null until it was read.</summary>
    private FileReport? _report;

    /// <summary>Visible list, or null.</summary>
    private FileList? _list;

    /// <summary>Positions of the list rows in the order of the grid.</summary>
    private int[] _order = [];

    /// <summary>Sorted column, or null.</summary>
    private GridSort? _sort;

    /// <summary>Whether the selector is being filled.</summary>
    private bool _isFilling;

    /// <summary>Whether the user can see the section.</summary>
    private bool _isVisible;

    /// <summary>Initializes a new instance of the <see cref="DetailsSection"/> class.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="commands">Commands that become buttons.</param>
    /// <param name="open">Opens a state of a lake table.</param>
    private DetailsSection(SectionContext context, IReadOnlyList<DetailsButton> commands, Func<CommandTarget, LakePoint, Task> open)
    {
        _context = context;
        _session = (FileSession)context.Session;
        _commands = commands;
        _open = open;
        _panel = GridPanel.Create(context.Shell.Work.Report);
        _openState = Build.Action("Open selected", "Open the table the way it was, as another entry in the explorer", () => _ = OpenStateAsync());
        _stop = Build.Action("Stop", "Stop reading", Stop);
    }

    /// <inheritdoc/>
    public Control View => _view;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => [_bar, _panel];

    /// <summary>Gets the title of the visible list, or an empty string.</summary>
    internal string Current => _list?.Title ?? string.Empty;

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid => _panel.Grid;

    /// <summary>Gets the remark below the list.</summary>
    internal string Note => _note.Text ?? string.Empty;

    /// <summary>Gets a value indicating whether something is being read.</summary>
    internal bool IsLoading => _loading is not null;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _ = _panel.IsVisible ? _panel.Grid.Focus() : _selector.Focus();

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        _isVisible = isVisible;
        if (isVisible && _report is null && _loading is null)
        {
            _ = LoadAsync();
        }
    }

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is not Key.F5 || modifiers is not KeyModifiers.None)
        {
            return false;
        }

        Reload();
        return true;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        Stop();
        _subscriptions.Dispose();
        _panel.Dispose();
        _rows.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Creates a section.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="commands">Commands that become buttons.</param>
    /// <param name="open">Opens a state of a lake table.</param>
    /// <returns>The section, which reads the file when it is shown.</returns>
    internal static DetailsSection Create(SectionContext context, IReadOnlyList<DetailsButton> commands, Func<CommandTarget, LakePoint, Task> open)
    {
        var section = new DetailsSection(context, commands, open);
        section.CreateLayout();
        section.Subscribe();
        return section;
    }

    /// <summary>Shows a list.</summary>
    /// <param name="title">Title. Nothing happens when the file has no such list.</param>
    internal void Select(string title)
    {
        var index = _report is null ? -1 : Array.FindIndex(_report.All, list => list.Title == title);
        if (index >= 0)
        {
            _selector.SelectedIndex = index;
        }
    }

    /// <summary>Lays out the section.</summary>
    private void CreateLayout()
    {
        AutomationProperties.SetName(_selector, "List");
        AutomationProperties.SetLiveSetting(_note, AutomationLiveSetting.Polite);
        _bar.Children.Add(_selector);
        _bar.Children.Add(_openState);
        CreateCommands();

        // This button comes and goes, so it is the last one and moves no other.
        _bar.Children.Add(_stop);
        _openState.IsVisible = false;
        _stop.IsVisible = false;
        _note.VerticalAlignment = VerticalAlignment.Center;
        _value.Margin = NoteMargin;
        _value.MaxLines = MaximumLines;
        _value.TextTrimming = TextTrimming.CharacterEllipsis;
        _panel.Summary.HorizontalAlignment = HorizontalAlignment.Right;
        var status = new DockPanel { Margin = NoteMargin };
        status.Children.Add(Build.Docked(_panel.Summary, Dock.Right));
        status.Children.Add(_note);
        _view.Children.Add(Build.Docked(_bar, Dock.Top));
        _view.Children.Add(Build.Docked(_error, Dock.Top));
        _view.Children.Add(Build.Docked(status, Dock.Bottom));
        _view.Children.Add(Build.Docked(_value, Dock.Bottom));
        _view.Children.Add(_panel);
        _panel.Grid.Show(_rows);
    }

    /// <summary>Adds a button for every command that suits the file.</summary>
    private void CreateCommands()
    {
        var shell = _context.Shell;
        var target = new CommandTarget(shell, _session, _context.Item);
        foreach (var (id, list) in _commands)
        {
            if (shell.Commands.Find(id) is not { } command)
            {
                continue;
            }

            var button = Build.Action(command.TitleOf(target), command.Tip, () => _ = shell.Commands.RunAsync(command, target));
            _buttons.Add((button, command, list));
            _bar.Children.Add(button);
        }

        UpdateCommands();
    }

    /// <summary>Shows the buttons that suit the file and the visible list.</summary>
    private void UpdateCommands()
    {
        var target = new CommandTarget(_context.Shell, _session, _context.Item);
        foreach (var (button, command, list) in _buttons)
        {
            button.IsVisible = (list is null || (list == Current && _list is { Rows.Length: > 0 })) && command.IsReady(target);
        }
    }

    /// <summary>Connects the controls.</summary>
    private void Subscribe()
    {
        var scheduler = AvaloniaScheduler.For(Dispatcher.UIThread);
        _selector.SelectionChanged += (_, _) => OnSelector();
        _ = _panel.Grid.Selected.Subscribe(_ => OnRow()).DisposeWith(_subscriptions);
        _ = _panel.Grid.Opened.Subscribe(cell => _ = OpenStateAsync()).DisposeWith(_subscriptions);
        _ = _panel.Grid.HeaderPressed.Subscribe(header => OnHeader(header.Column)).DisposeWith(_subscriptions);
        _ = _session.Changed.ObserveOn(scheduler).Subscribe(OnChanged).DisposeWith(_subscriptions);
    }

    /// <summary>Stops the present read.</summary>
    private void Stop()
    {
        _loading?.Cancel();
        _loading?.Dispose();
        _loading = null;
    }

    /// <summary>Reads the file again.</summary>
    private void Reload()
    {
        _report = null;
        Stop();
        _ = LoadAsync();
    }

    /// <summary>Follows changes of the way the file is read.</summary>
    /// <param name="name">Changed entry, or an empty string for all.</param>
    private void OnChanged(string name)
    {
        if (name.Length != 0 && name != _context.Item!.Name)
        {
            return;
        }

        if (_isVisible)
        {
            Reload();
            return;
        }

        _report = null;
    }

    /// <summary>Reads the description of the file.</summary>
    /// <returns>Completion of the update.</returns>
    private async Task LoadAsync()
    {
        var session = _session;
        var item = _context.Item!;
        var report = await RunAsync(async (_, token) =>
        {
            var relation = session.Find(item) ?? throw new InputException($"{item.Name} is no longer in the explorer. Its file was moved or deleted.");
            return await FileReports.ReadAsync(relation, session.Folder, token).ConfigureAwait(false);
        });
        if (report is null)
        {
            if (_loading is null && _list is not null && _panel.IsVisible)
            {
                // The user stopped the read, and the rows of the earlier list are still there.
                Mark(Current);
            }

            return;
        }

        _report = report;
        ShowTitles(Array.ConvertAll(report.All, static list => list.Title));
        await ShowAsync(_selector.SelectedIndex);
    }

    /// <summary>Fills the selector. The list that the user has chosen last stays chosen, also when that happened during the read.</summary>
    /// <param name="titles">Titles of the lists.</param>
    private void ShowTitles(string[] titles)
    {
        // An open selector keeps its entries under the pointer when they are the same.
        if (_selector.ItemsSource is string[] present && present.AsSpan().SequenceEqual(titles))
        {
            return;
        }

        var title = _selector.SelectedItem as string ?? FileReport.OverviewTitle;
        _isFilling = true;
        _selector.ItemsSource = titles;
        _isFilling = false;
        Mark(title);
    }

    /// <summary>Selects a title in the selector. Its list is shown already, or will be shown by the caller.</summary>
    /// <param name="title">Title. The first one takes its place when it is not there.</param>
    private void Mark(string title)
    {
        _isFilling = true;
        _selector.SelectedIndex = Math.Max(0, _selector.Items.IndexOf(title));
        _isFilling = false;
    }

    /// <summary>Runs a read on a worker and shows its progress and errors. A newer read replaces it.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="read">Work.</param>
    /// <returns>The result, or null when the read failed or was stopped.</returns>
    private async Task<T?> RunAsync<T>(Func<IProgress<string>, CancellationToken, Task<T>> read)
        where T : class
    {
        Stop();
        var loading = new CancellationTokenSource();
        var token = loading.Token;
        _loading = loading;
        ShowNote("Reading…");
        _error.IsVisible = false;
        _stop.IsVisible = true;
        var progress = new Progress<string>(text => ShowNote(_loading == loading ? text : Note));
        try
        {
            // A small file can be read before this thread waits. The caller goes on first all the same, so a read never ends in the middle of the event that started it.
            var result = await Task.Run(() => read(progress, token), token).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
            return token.IsCancellationRequested ? null : result;
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // A read that was stopped or whose page closed can also end with the error of a closed source. Nobody waits for it.
            ShowNote(_loading is null ? "Stopped." : Note);
            return null;
        }
        catch (Exception error)
        {
            ShowNote(string.Empty);
            ShowError(error);
            return null;
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                loading.Dispose();
            }

            var hadKeyboard = FocusFinder.IsWithin(_stop);
            _stop.IsVisible = _loading is not null;
            if (hadKeyboard && !_stop.IsVisible)
            {
                // A key that comes a moment late would open the selected version of a lake table in the grid. In the selector it changes nothing.
                _ = _selector.Focus();
            }
        }
    }

    /// <summary>Explains why a list could not be read. It takes the place of the rows.</summary>
    /// <param name="error">Reason.</param>
    private void ShowError(Exception error)
    {
        var hadKeyboard = FocusFinder.IsWithin(_panel);
        _rows.Replace([], []);
        _panel.IsVisible = false;
        _error.Show(ErrorText.Describe(error, null), null);
        _error.IsVisible = true;
        UpdateCommands();
        if (hadKeyboard)
        {
            Focus();
        }
    }

    /// <summary>Shows a list and reads its rows when that has not happened yet.</summary>
    /// <param name="index">Position in the selector.</param>
    /// <returns>Completion of the update.</returns>
    private async Task ShowAsync(int index)
    {
        if (_report is not { } report || (uint)index >= (uint)report.All.Length)
        {
            return;
        }

        var list = report.All[index];
        if (list.Load is { } load)
        {
            // Rows that are only read again stay until the new ones are known.
            if (Current != list.Title)
            {
                _list = list;
                _rows.Replace([], []);
            }

            if (await RunAsync(load) is not { } complete)
            {
                return;
            }

            report.All[index] = complete;
            list = complete;
        }

        ShowList(list);
    }

    /// <summary>Shows a list whose rows are known. When the button with the keyboard does not suit it any more, the selector receives the keyboard.</summary>
    /// <param name="list">List with its rows.</param>
    private void ShowList(FileList list)
    {
        _panel.IsVisible = true;
        _error.IsVisible = false;
        var used = FocusFinder.IsWithin(_bar) ? FocusFinder.Current(_bar) : null;
        ShowRows(list);
        ShowNote(list.Note.Length != 0 || list.Rows.Length != 0 ? list.Note : "There is nothing to show.");
        _openState.IsVisible = list.Points.Count != 0;
        UpdateCommands();
        OnRow();
        if (used is { IsEffectivelyEnabled: false } or { IsEffectivelyVisible: false })
        {
            _ = _selector.Focus();
        }
    }

    /// <summary>Puts a list into the grid. One that was read again keeps its order and its selected rows, because their actions must not apply to other rows.</summary>
    /// <param name="list">List with its rows.</param>
    private void ShowRows(FileList list)
    {
        var earlier = Current == list.Title && _rows.Count != 0 ? _list : null;
        var (anchor, selected) = earlier is null ? (-1, -1) : SelectedIn(list, earlier);
        _sort = earlier is null ? null : SortIn(list, earlier);
        _list = list;
        _order = OrderOf(list);
        var rows = new RowList(list.Columns);
        rows.Replace(Sorted(list));
        _panel.Grid.Show(rows, earlier is not null);
        _rows.Dispose();
        _rows = rows;
        _panel.Grid.Sorts = _sort is { } sort ? [sort] : [];
        if (earlier is null)
        {
            return;
        }

        if (selected < 0)
        {
            _panel.Grid.Release();
            return;
        }

        _panel.Grid.Follow(RowOf(anchor), RowOf(selected));
    }

    /// <summary>Finds the selected rows in a list that was read again.</summary>
    /// <param name="list">List with its rows.</param>
    /// <param name="earlier">The same list as it is shown now.</param>
    /// <returns>Positions of the first selected and of the current row in the list. They are minus one when the current row is gone.</returns>
    private (int Anchor, int Row) SelectedIn(FileList list, FileList earlier)
    {
        if (_panel.Grid.Current is not { } cell)
        {
            return (-1, -1);
        }

        var row = list.Find(earlier, PlaceOf(cell.Row));
        var anchor = row < 0 ? -1 : list.Find(earlier, PlaceOf(_panel.Grid.Range.AnchorRow));
        return (anchor < 0 ? row : anchor, row);
    }

    /// <summary>Finds the sorted column in a list that was read again.</summary>
    /// <param name="list">List with its rows.</param>
    /// <param name="earlier">The same list as it is shown now.</param>
    /// <returns>The order, or null for the one of the file.</returns>
    private GridSort? SortIn(FileList list, FileList earlier)
    {
        if (_sort is not { } sort)
        {
            return null;
        }

        var column = Array.IndexOf(list.Columns, earlier.Columns[sort.Column]);
        return column < 0 ? null : new(column, sort.Descending);
    }

    /// <summary>Finds the row of the list that the grid shows at a place.</summary>
    /// <param name="row">Row of the grid.</param>
    /// <returns>Position in the list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int PlaceOf(int row) => _order.Length == 0 ? row : _order[row];

    /// <summary>Finds the row of the grid that shows a row of the list.</summary>
    /// <param name="place">Position in the list.</param>
    /// <returns>Row of the grid.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int RowOf(int place) => _order.Length == 0 ? place : Array.IndexOf(_order, place);

    /// <summary>Orders the rows of a list by the sorted column.</summary>
    /// <param name="list">List.</param>
    /// <returns>Positions of the rows, or nothing for the original order.</returns>
    private int[] OrderOf(FileList list) =>
        _sort is { } sort ? ValueOrder.Sort(Array.ConvertAll(list.Rows, row => ValueOrder.Key(row[sort.Column])), sort.Descending, CancellationToken.None) : [];

    /// <summary>Lists the rows in the present order.</summary>
    /// <param name="list">List.</param>
    /// <returns>The rows.</returns>
    private object?[][] Sorted(FileList list) => _order.Length == 0 ? list.Rows : Array.ConvertAll(_order, index => list.Rows[index]);

    /// <summary>Shows the progress or a remark, or hides its line.</summary>
    /// <param name="text">Text, or nothing.</param>
    private void ShowNote(string text)
    {
        _note.Text = text;
        _note.IsVisible = text.Length != 0;
    }

    /// <summary>Shows the selected list. While the file is being read again, that read shows it at its end.</summary>
    private void OnSelector()
    {
        if (_isFilling || (_report is null && _loading is not null))
        {
            return;
        }

        if (_report is null)
        {
            _ = LoadAsync();
            return;
        }

        Stop();
        _ = ShowAsync(_selector.SelectedIndex);
    }

    /// <summary>Shows the complete current value.</summary>
    private void OnRow()
    {
        var (row, column) = _panel.Grid.Current ?? (-1, 0);
        var values = _rows.Row(row);
        var value = values is not null && (uint)column < (uint)values.Length ? values[column] : null;
        _value.Text = CellText.Preview(value);
        _value.IsVisible = _value.Text.Length != 0;
        _openState.IsEnabled = values is not null;
    }

    /// <summary>Sorts by a column: ascending, descending, then in the original order.</summary>
    /// <param name="column">Pressed column.</param>
    private void OnHeader(int column)
    {
        if (_list is not { } list || (uint)column >= (uint)list.Columns.Length)
        {
            return;
        }

        _sort = _sort switch
        {
            { } sort when sort.Column == column && sort.Descending => null,
            { } sort when sort.Column == column => new(column, true),
            _ => new(column, false),
        };
        _order = OrderOf(list);
        _panel.Grid.Sorts = _sort is { } shown ? [shown] : [];
        _rows.Replace(Sorted(list));
    }

    /// <summary>Opens the selected state of a lake table.</summary>
    /// <returns>Completion of the command.</returns>
    private async Task OpenStateAsync()
    {
        if (_panel.Grid.Current is not { } cell || _list is not { Points.Count: > 0 } list)
        {
            return;
        }

        try
        {
            await _open(new(_context.Shell, _session, _context.Item), list.Points[PlaceOf(cell.Row)]);
        }
        catch (Exception error)
        {
            _context.Shell.Work.Report(error);
        }
    }
}
