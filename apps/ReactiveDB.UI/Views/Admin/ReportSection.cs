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
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Admin;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>A section that shows one of several lists about a source, with a filter, sorting and actions.</summary>
internal sealed class ReportSection : ISection
{
    /// <summary>Width of the filter.</summary>
    private const double FilterWidth = 170;

    /// <summary>Smallest width of a selector.</summary>
    private const double SelectorWidth = 130;

    /// <summary>Most lines of the text of the selected row.</summary>
    private const int MaximumLines = 3;

    /// <summary>Largest width of a selector.</summary>
    private const double LargestSelectorWidth = 260;

    /// <summary>Space around the bars.</summary>
    private static readonly Thickness BarMargin = new(8, 6, 8, 0);

    /// <summary>Space around the status line.</summary>
    private static readonly Thickness StatusMargin = new(8, 3);

    /// <summary>Page and source.</summary>
    private readonly SectionContext _context;

    /// <summary>Available lists.</summary>
    private readonly IReadOnlyList<AdminReport> _reports;

    /// <summary>Selects a list.</summary>
    private readonly ComboBox _selector = new() { MinWidth = SelectorWidth, MaxWidth = LargestSelectorWidth };

    /// <summary>Selects the subject of a list, such as a table.</summary>
    private readonly ComboBox _choice = new() { MinWidth = SelectorWidth, MaxWidth = LargestSelectorWidth };

    /// <summary>Offered subjects.</summary>
    private readonly EntryList<FormChoice> _choices;

    /// <summary>Text that rows contain.</summary>
    private readonly TextBox _filter = new() { Width = FilterWidth, PlaceholderText = "Filter" };

    /// <summary>Reads the list again.</summary>
    private readonly Button _refresh;

    /// <summary>Turns the timer on and off.</summary>
    private readonly CheckBox _automatic = new() { VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Selectors, filter and actions.</summary>
    private readonly WrapPanel _bar = new() { Margin = BarMargin, ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Explains the list.</summary>
    private readonly TextBlock _text = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Tells that the list has no rows.</summary>
    private readonly TextBlock _empty = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Explains why the list could not be read.</summary>
    private readonly ErrorPanel _error = new();

    /// <summary>Number of rows and time of the last refresh.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Long text of the selected row, which its cell shows only in part.</summary>
    private readonly TextBlock _detail = Build.Text(string.Empty);

    /// <summary>Grid with the rows.</summary>
    private readonly GridPanel _panel;

    /// <summary>Bars and grid.</summary>
    private readonly DockPanel _view = new();

    /// <summary>Refreshes a visible list.</summary>
    private readonly DispatcherTimer _timer = new();

    /// <summary>Subscriptions to the grid.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Tells when the list can be out of date.</summary>
    private readonly SectionWatch _watch;

    /// <summary>Filtered and sorted rows.</summary>
    private readonly AdminRows _rows = new();

    /// <summary>Buttons of the visible list with their actions.</summary>
    private readonly List<(Button Button, AdminAction Action)> _actions = [];

    /// <summary>Rows that the grid shows.</summary>
    private RowList _list = new();

    /// <summary>Stops the present read.</summary>
    private CancellationTokenSource? _loading;

    /// <summary>Row that the user has selected, or null. It is remembered while a read finds no rows, because the next one can find it again.</summary>
    private AdminRow? _selected;

    /// <summary>Row where the selected cells begin, or null.</summary>
    private AdminRow? _anchor;

    /// <summary>Visible list, or null before the first one is shown.</summary>
    private AdminReport? _report;

    /// <summary>Number of the state of the source that the visible list was read from.</summary>
    private long _version;

    /// <summary>Choice to select when the choices have been read, or null to keep the present one.</summary>
    private object? _wanted;

    /// <summary>Whether rows of the visible list and subject were shown. After that, a read selects no row that the user has not selected.</summary>
    private bool _wasRead;

    /// <summary>Whether controls are being changed by the section itself.</summary>
    private bool _updating;

    /// <summary>Whether the section was closed.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="ReportSection"/> class.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="reports">Available lists, at least one.</param>
    private ReportSection(SectionContext context, IReadOnlyList<AdminReport> reports)
    {
        _context = context;
        _reports = reports;
        _refresh = Build.Action("Refresh", "Read the list again (F5)", Refresh);
        _panel = GridPanel.Create(context.Shell.Work.Report);
        _panel.Grid.WidensLast = true;
        _panel.Grid.Moments.Writer = _rows.Write;
        _watch = SectionWatch.Create(context, _view, Update);
        _choices = EntryList<FormChoice>.Create(_choice, static choice => choice.Result, OnChoice, CompleteChoices);
    }

    /// <inheritdoc/>
    public Control View => _view;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => [_bar, _panel];

    /// <summary>Gets the identity of the visible list, or an empty string.</summary>
    internal string Current => _report?.Id ?? string.Empty;

    /// <summary>Gets the visible rows.</summary>
    internal IReadOnlyList<AdminRow> Rows => _rows.Visible;

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid => _panel.Grid;

    /// <summary>Gets a value indicating whether a read is running.</summary>
    internal bool IsLoading => _loading is not null;

    /// <summary>Gets the row that actions work on, or null.</summary>
    private AdminRow? Selected => _rows.Visible.Count == 0 ? null : _selected;

    /// <summary>Gets a value indicating whether the source has changed since the visible list was read.</summary>
    private bool IsOutdated => _watch.IsStale || (_report?.Version is { } version && version() != _version);

    /// <inheritdoc/>
    public void Focus()
    {
        if (_panel.IsVisible)
        {
            _ = _panel.Grid.Focus();
        }
        else
        {
            _ = (_reports.Count > 1 ? _selector : (Control)_refresh).Focus();
        }
    }

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        _watch.Select(isVisible);
        if (isVisible && _report is null)
        {
            Select(_reports[0].Id);
        }
        else if (isVisible)
        {
            Update();
        }

        UpdateTimer();
    }

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is not Key.F5 || modifiers is not KeyModifiers.None)
        {
            return false;
        }

        Refresh();
        return true;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _closed = true;
        _watch.Dispose();
        _timer.Stop();
        Stop();
        _subscriptions.Dispose();
        _panel.Dispose();
        _list.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Creates a section.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="reports">Available lists, at least one.</param>
    /// <returns>The section, which reads its first list when it is shown.</returns>
    internal static ReportSection Create(SectionContext context, IReadOnlyList<AdminReport> reports)
    {
        var section = new ReportSection(context, reports);
        section.CreateLayout();
        section.Subscribe();
        return section;
    }

    /// <summary>Shows a list.</summary>
    /// <param name="id">Identity. Nothing happens when the section does not have it.</param>
    /// <param name="choice">Value to select, such as a table, or null for the first one.</param>
    internal void Select(string id, object? choice = null)
    {
        for (var index = 0; index < _reports.Count; index++)
        {
            if (_reports[index].Id != id)
            {
                continue;
            }

            _wanted = choice;
            if (_reports[index] != _report)
            {
                Open(index);
            }
            else if (choice is not null)
            {
                Load(_reports[index]);
            }

            return;
        }
    }

    /// <summary>Reads the visible list again. A read that is running continues, unless the source has changed since it started.</summary>
    internal void Refresh()
    {
        if (_report is { } report && !_closed && (_loading is null || IsOutdated))
        {
            Load(report);
        }
    }

    /// <summary>Reads the visible list again when the user returns to it or work has finished. A list that takes long stays until the source has changed.</summary>
    private void Update()
    {
        if (IsOutdated || _report is { IsSlow: false })
        {
            Refresh();
        }
    }

    /// <summary>Reads a list in place of the present read.</summary>
    /// <param name="report">List.</param>
    /// <param name="keepsChoices">Whether the subjects stay as they are, because the user has just selected one of them.</param>
    private void Load(AdminReport report, bool keepsChoices = false)
    {
        Stop();
        _watch.Restart();
        _version = report.Version?.Invoke() ?? 0;
        _ = LoadAsync(report, keepsChoices);
    }

    /// <summary>Stops the present read.</summary>
    private void Stop()
    {
        _loading?.Cancel();
        _loading?.Dispose();
        _loading = null;
    }

    /// <summary>Lays out the section.</summary>
    private void CreateLayout()
    {
        AutomationProperties.SetName(_selector, "List");
        AutomationProperties.SetName(_filter, "Filter");
        AutomationProperties.SetLiveSetting(_empty, AutomationLiveSetting.Polite);
        foreach (var report in _reports)
        {
            _ = _selector.Items.Add(new ComboBoxItem { Content = report.Title });
        }

        _text.Margin = BarMargin;
        _empty.Margin = BarMargin;
        _panel.Summary.HorizontalAlignment = HorizontalAlignment.Right;
        var status = new DockPanel { Margin = StatusMargin };
        status.Children.Add(Build.Docked(_status, Dock.Left));
        status.Children.Add(_panel.Summary);
        _panel.Margin = new(0, Build.Gap, 0, 0);
        _view.Children.Add(Build.Docked(_bar, Dock.Top));
        _view.Children.Add(Build.Docked(_text, Dock.Top));
        _detail.Margin = BarMargin;
        _detail.MaxLines = MaximumLines;
        _detail.TextTrimming = TextTrimming.CharacterEllipsis;
        _view.Children.Add(Build.Docked(status, Dock.Bottom));
        _view.Children.Add(Build.Docked(_detail, Dock.Bottom));
        _view.Children.Add(Build.Docked(_empty, Dock.Top));
        _view.Children.Add(Build.Docked(_error, Dock.Top));
        _view.Children.Add(_panel);
        ShowState(null, string.Empty);
    }

    /// <summary>Connects the controls.</summary>
    private void Subscribe()
    {
        _selector.SelectionChanged += (_, _) => OnSelector();
        _filter.TextChanged += (_, _) => OnFilter();
        _automatic.IsCheckedChanged += (_, _) => UpdateTimer();
        _timer.Tick += (_, _) => OnTick();
        _panel.Commands = CreateMenu;

        // After a refresh the current cell can belong to another row than before. Pressing it again selects that row.
        _panel.Grid.AddHandler(InputElement.PointerReleasedEvent, (_, _) => OnRow(), RoutingStrategies.Bubble, true);
        _panel.Grid.AddHandler(InputElement.KeyUpEvent, (_, _) => OnRow(), RoutingStrategies.Bubble, true);
        _ = _panel.Grid.Selected.Subscribe(_ => OnRow()).DisposeWith(_subscriptions);
        _ = _panel.Grid.HeaderPressed.Subscribe(header => OnHeader(header.Column)).DisposeWith(_subscriptions);
        _ = _panel.Grid.Opened.Subscribe(_ => OnOpened()).DisposeWith(_subscriptions);
    }

    /// <summary>Shows another list with its own controls.</summary>
    /// <param name="index">Position of the list.</param>
    private void Open(int index)
    {
        var report = _reports[index];
        _report = report;
        _updating = true;
        _selector.SelectedIndex = index;
        _choices.Select(-1);
        _choices.Fill([]);
        _filter.Text = string.Empty;
        _updating = false;
        _rows.Filter(string.Empty);
        Forget();
        _text.Text = report.Text;
        CreateBar(report);
        _automatic.IsChecked = report.Every is not null;
        UpdateTimer();
        ShowState(null, string.Empty);
        Load(report);
    }

    /// <summary>Drops the rows of another list or subject. The next read selects its first row.</summary>
    private void Forget()
    {
        _wasRead = false;
        _selected = null;
        _anchor = null;
        _rows.Replace(new([], []));
    }

    /// <summary>Fills the bar with the controls of a list.</summary>
    /// <param name="report">List.</param>
    private void CreateBar(AdminReport report)
    {
        // The selector stays where it is, because the user may be going through the lists with the keyboard.
        var kept = _reports.Count > 1 ? 1 : 0;
        if (_bar.Children.Count < kept)
        {
            _bar.Children.Add(_selector);
        }

        _bar.Children.RemoveRange(kept, _bar.Children.Count - kept);
        _actions.Clear();
        if (report.Choices is not null)
        {
            AutomationProperties.SetName(_choice, report.ChoiceName);
            ToolTip.SetTip(_choice, report.ChoiceName);
            _bar.Children.Add(_choice);
        }

        _bar.Children.Add(_filter);
        _bar.Children.Add(_refresh);
        if (report.Every is { } every)
        {
            _automatic.Content = $"Every {every.TotalSeconds:N0} s";
            AutomationProperties.SetName(_automatic, $"Refresh every {every.TotalSeconds:N0} seconds");
            _bar.Children.Add(_automatic);
        }

        foreach (var action in report.Actions)
        {
            var button = Build.Action(action.Title, action.Tip, () => Start(action, Selected));
            _actions.Add((button, action));
            _bar.Children.Add(button);
        }

        UpdateActions();
    }

    /// <summary>Reads a list on a worker and shows it. Another read replaces this one.</summary>
    /// <param name="report">List.</param>
    /// <param name="keepsChoices">Whether the subjects stay as they are, because the user has just selected one of them.</param>
    /// <returns>Completion of the update.</returns>
    private async Task LoadAsync(AdminReport report, bool keepsChoices)
    {
        var loading = new CancellationTokenSource();
        _loading = loading;
        var token = loading.Token;
        if (_rows.Total == 0)
        {
            _status.Text = "Loading…";
        }

        try
        {
            // The drop-down reports a selection while it changes, so its items must not be replaced for that read.
            if (report.Choices is { } choices && !keepsChoices)
            {
                ShowChoices(await Task.Run(() => choices(token), token));
            }

            token.ThrowIfCancellationRequested();
            var choice = _choices.Chosen?.Result;
            var table = report.Choices is not null && choice is null ? new([], []) : await Task.Run(() => report.Load(choice, token), token);
            token.ThrowIfCancellationRequested();
            ShowRows(report, table);
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // Another list or the end of the page replaced this read. Some sources report that as a failure of their own.
            return;
        }
        catch (Exception error)
        {
            if (_rows.Total == 0)
            {
                if (_list.Count != 0)
                {
                    // The grid still has the rows of another list or subject.
                    ShowGrid(report, _wasRead);
                }

                _status.Text = string.Empty;
                ShowState(error, string.Empty);
                return;
            }

            // The rows of the last read stay below the failure, because the user may be working with them. The status tells how old they are.
            ShowState(error, Missing());
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                loading.Dispose();
            }
        }
    }

    /// <summary>Fills the selector of the subject.</summary>
    /// <param name="choices">Choices.</param>
    private void ShowChoices(IReadOnlyList<FormChoice> choices)
    {
        if (_closed)
        {
            return;
        }

        _updating = true;
        _choices.Fill(choices);
        _updating = false;
    }

    /// <summary>Selects the wanted subject, or the first one when the selected subject no longer exists. Its rows are read when the selector was filled after the read, because it was open.</summary>
    private void CompleteChoices()
    {
        if (_choices.Entries.Count == 0)
        {
            return;
        }

        var wanted = _choices.IndexOf(_wanted);
        _wanted = null;
        if (wanted < 0 && _choices.Chosen is not null)
        {
            return;
        }

        var index = Math.Max(0, wanted);
        if (!Equals(_choices.Entries[index].Result, _choices.Chosen?.Result))
        {
            Forget();
        }

        _choices.Select(index);
        OnChoice();
    }

    /// <summary>Shows new rows and keeps the selected row.</summary>
    /// <param name="report">List.</param>
    /// <param name="table">Rows.</param>
    private void ShowRows(AdminReport report, AdminTable table)
    {
        _rows.Replace(table);
        ShowGrid(report, _wasRead);
        _wasRead |= _rows.Visible.Count != 0;
        _status.Text = Describe();
        ShowState(null, _rows.Total == 0 ? Explain(report) : Missing());
    }

    /// <summary>Explains why a list has no rows.</summary>
    /// <param name="report">List.</param>
    /// <returns>The explanation.</returns>
    private string Explain(AdminReport report) => report.Choices is not null && _choices.Entries.Count == 0 ? report.NoChoice : report.Empty;

    /// <summary>Explains that the filter hides every row.</summary>
    /// <returns>The explanation, or an empty string when rows are visible.</returns>
    private string Missing() => _rows.Visible.Count == 0 ? "No row contains the filter text." : string.Empty;

    /// <summary>Describes the number of rows.</summary>
    /// <returns>The text.</returns>
    private string Describe()
    {
        var count = _rows.Visible.Count == _rows.Total ? StatusText.Rows(_rows.Total) : $"{_rows.Visible.Count:N0} of {StatusText.Rows(_rows.Total)}";
        var text = $"{count}  ·  read at {AdminText.Clock(TimeProvider.System)}";
        return _rows.Note is null ? text : $"{text}  ·  {_rows.Note}";
    }

    /// <summary>Puts the filtered rows into the grid.</summary>
    /// <param name="report">List.</param>
    /// <param name="isReload">Whether a list that has shown rows was read again. Then a row that disappeared leaves nothing selected; a new filter selects its first match.</param>
    private void ShowGrid(AdminReport report, bool isReload)
    {
        var position = FindSelected(report, isReload);
        var column = _panel.Grid.Current?.Column ?? 0;
        var names = _rows.Titles;
        var isSame = _list.Columns.Current.AsSpan().SequenceEqual(names);
        _updating = true;
        var list = new RowList(names);
        list.Replace(_rows.Cells());
        _panel.Grid.Show(list, isSame);
        _list.Dispose();
        _list = list;
        _panel.Grid.Sorts = _rows.Sort is { } sort ? [new(sort.Column, sort.Descending)] : [];

        Select(report, position, Math.Min(column, names.Length - 1), isReload && isSame);
        if (_rows.Visible.Count != 0)
        {
            _selected = position >= 0 ? _rows.Visible[position] : null;
            _anchor = RowAt(_panel.Grid.Range.AnchorRow);
        }

        _updating = false;
        UpdateActions();
    }

    /// <summary>Finds the row to select before the grid shows the rows. One that disappeared must not hand its place, and the actions on it, to the row that moved up.</summary>
    /// <param name="report">List.</param>
    /// <param name="isReload">Whether a list that has shown rows was read again. The first rows, for example after the first backup, are not such a read.</param>
    /// <returns>The position, or -1 for none.</returns>
    private int FindSelected(AdminReport report, bool isReload)
    {
        if (_selected is not null && _rows.Find(_selected, report.Keys) is var position and >= 0)
        {
            return position;
        }

        return !isReload && _rows.Visible.Count != 0 ? 0 : -1;
    }

    /// <summary>Selects a row of the grid.</summary>
    /// <param name="report">List.</param>
    /// <param name="position">Row, or -1 for none.</param>
    /// <param name="column">Column.</param>
    /// <param name="keepView">Whether selected cells and the visible part of the list stay, because someone may be copying or reading them.</param>
    private void Select(AdminReport report, int position, int column, bool keepView)
    {
        if (position < 0)
        {
            _panel.Grid.Release();
            return;
        }

        if (!keepView)
        {
            _panel.Grid.Select(position, column);
            return;
        }

        var anchor = _anchor is null ? -1 : _rows.Find(_anchor, report.Keys);
        _panel.Grid.Follow(anchor < 0 ? position : anchor, position);
    }

    /// <summary>Shows the rows or an explanation, and a failure above them.</summary>
    /// <param name="error">Failure, or null.</param>
    /// <param name="text">Explanation instead of rows, or an empty string.</param>
    private void ShowState(Exception? error, string text)
    {
        if (error is not null)
        {
            _error.Show(ErrorText.Describe(error, null), null);
        }

        _error.IsVisible = error is not null;
        ShowText(text);
    }

    /// <summary>Shows the rows or an explanation. A failure of the last read stays visible.</summary>
    /// <param name="text">Explanation instead of rows, or an empty string.</param>
    private void ShowText(string text)
    {
        _empty.Text = text;
        _empty.IsVisible = text.Length != 0;

        // A grid with the keyboard stays, also without rows, because the next read can bring rows and the keys must reach them.
        _panel.IsVisible = (text.Length == 0 && (_rows.Total != 0 || !_error.IsVisible)) || FocusFinder.IsWithin(_panel);
        UpdateActions();
    }

    /// <summary>Shows the long text of the selected row and enables the actions that apply to it.</summary>
    private void UpdateActions()
    {
        var selected = Selected;
        var detail = _panel.IsVisible ? selected?.Detail().Trim() ?? string.Empty : string.Empty;
        _detail.Text = detail;
        _detail.IsVisible = detail.Length != 0;
        if (_actions.Exists(entry => entry.Button.IsFocused && !entry.Action.IsReady(selected)))
        {
            // A button without a use loses the keyboard, and then no key would do anything.
            Focus();
        }

        foreach (var (button, action) in _actions)
        {
            button.IsEnabled = action.IsReady(selected);
        }
    }

    /// <summary>Starts or stops the timer.</summary>
    private void UpdateTimer()
    {
        _timer.Stop();
        if (_closed || _automatic.IsChecked != true || _report?.Every is not { } every)
        {
            return;
        }

        _timer.Interval = every;
        _timer.Start();
    }

    /// <summary>Reads the list again while the user sees it. Another page or section can cover it.</summary>
    private void OnTick()
    {
        if (_watch.IsSeen)
        {
            Refresh();
        }
    }

    /// <summary>Shows the list that the user selected.</summary>
    private void OnSelector()
    {
        if (!_updating && _selector.SelectedIndex >= 0)
        {
            Open(_selector.SelectedIndex);
        }
    }

    /// <summary>Reads the list for another subject.</summary>
    private void OnChoice()
    {
        if (_updating || _report is not { } report || _choices.Chosen is null)
        {
            return;
        }

        Forget();
        UpdateActions();
        Load(report, true);
    }

    /// <summary>Applies the filter.</summary>
    private void OnFilter()
    {
        if (_updating || _closed || _report is not { } report)
        {
            return;
        }

        _rows.Filter(_filter.Text ?? string.Empty);
        if (_rows.Total == 0)
        {
            return;
        }

        ShowGrid(report, false);
        _status.Text = Describe();
        ShowText(Missing());
    }

    /// <summary>Gets a visible row.</summary>
    /// <param name="row">Its place.</param>
    /// <returns>The row, or null when there is none.</returns>
    private AdminRow? RowAt(int row) => row < _rows.Visible.Count ? _rows.Visible[row] : null;

    /// <summary>Remembers the selected row.</summary>
    private void OnRow()
    {
        if (_updating || _rows.Visible.Count == 0)
        {
            return;
        }

        _selected = _panel.Grid.Current is { } cell ? RowAt(cell.Row) : null;
        _anchor = RowAt(_panel.Grid.Range.AnchorRow);
        UpdateActions();
    }

    /// <summary>Sorts by a column.</summary>
    /// <param name="column">Column.</param>
    private void OnHeader(int column)
    {
        if (_report is not { } report)
        {
            return;
        }

        _rows.SortBy(column);
        ShowGrid(report, false);
    }

    /// <summary>Runs the main action of a row, or shows all of its values.</summary>
    private void OnOpened()
    {
        OnRow();
        if (Selected is not { } row)
        {
            return;
        }

        if (_actions.Find(static entry => entry.Action.IsDefault) is { Action: { } action } && action.IsReady(row))
        {
            Start(action, row);
            return;
        }

        _ = _context.Shell.Dialogs.MessageAsync(_report?.Title ?? string.Empty, row.Describe());
    }

    /// <summary>Creates the actions of the context menu.</summary>
    /// <param name="target">Place.</param>
    /// <returns>Menu items.</returns>
    private List<Control> CreateMenu(GridTarget target)
    {
        var items = new List<Control>();
        if (target.Kind is GridTargetKind.Header)
        {
            return items;
        }

        // The menu belongs to the row where it was opened, also when the list is read again meanwhile.
        OnRow();
        var row = Selected;
        foreach (var (_, action) in _actions)
        {
            items.Add(Build.Command(action.Title, () => Start(action, row), action.IsReady(row)));
        }

        if (row is not null)
        {
            items.Add(Build.Command("Show all values", () => _ = _context.Shell.Dialogs.MessageAsync(_report?.Title ?? string.Empty, row.Describe())));
        }

        return items;
    }

    /// <summary>Runs an action on a row.</summary>
    /// <param name="action">Action.</param>
    /// <param name="row">Row, or null for an action that needs none.</param>
    private void Start(AdminAction action, AdminRow? row) => _ = action.RunAsync(new(_context, row, _watch.Invalidate));
}
