// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Shows what a script returned: one grid for each result, messages, failures and other views of a result.</summary>
internal sealed class ResultView : UserControl, IDisposable
{
    /// <summary>Text shown before the first query.</summary>
    private const string Introduction = "Results appear here.";

    /// <summary>Text shown below the column names of an empty result.</summary>
    private const string NoRows = "No rows were found.";

    /// <summary>Text shown instead of the rows of a query that was canceled before the first one.</summary>
    private const string StoppedEarly = "The query was canceled before it returned a row.";

    /// <summary>Name of the grid beside other views.</summary>
    private const string GridTitle = "Grid";

    /// <summary>Name of the messages beside results.</summary>
    private const string MessagesTitle = "Messages";

    /// <summary>Longest list of messages.</summary>
    private const int MaximumMessages = 100_000;

    /// <summary>Characters of a statement repeated in the messages.</summary>
    private const int StatementLength = 120;

    /// <summary>Text size of the strips.</summary>
    private const double StripTextSize = 13;

    /// <summary>Most rows sorted at once on the calling thread, which takes a few milliseconds and shows a repeated query without a flicker.</summary>
    private const int ImmediateRows = 5000;

    /// <summary>Most rows sorted without a note, because more of them can take seconds.</summary>
    private const int QuietRows = 50_000;

    /// <summary>Height of the strips.</summary>
    private const double StripHeight = 30;

    /// <summary>Space above the note of an empty result, which leaves its column names visible.</summary>
    private const double NoteTop = 44;

    /// <summary>Space beside the names in the strips.</summary>
    private static readonly Thickness StripPadding = new(10, 4);

    /// <summary>Space around texts.</summary>
    private static readonly Thickness TextMargin = new(16, 12);

    /// <summary>Source of the results.</summary>
    private readonly IDataSession _session;

    /// <summary>Views offered beside the grid.</summary>
    private readonly IReadOnlyList<ResultPane> _panes;

    /// <summary>Results of a script and its messages.</summary>
    private readonly TabStrip _strip = new();

    /// <summary>Scrolls the names of the results.</summary>
    private readonly ScrollViewer _list = new() { IsVisible = false, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };

    /// <summary>Grid and other views of the selected result.</summary>
    private readonly TabStrip _switch = new() { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Right };

    /// <summary>Messages of the script.</summary>
    private readonly SelectableTextBlock _message = new() { Text = Introduction, TextWrapping = TextWrapping.Wrap, Margin = TextMargin };

    /// <summary>Scrolls the failure and the messages.</summary>
    private readonly ScrollViewer _messages = new();

    /// <summary>Note for an empty result.</summary>
    private readonly TextBlock _note = Build.Label(NoRows, Palette.Muted);

    /// <summary>Explains a failure.</summary>
    private readonly ErrorPanel _error = new() { IsVisible = false };

    /// <summary>Holds another view of a result.</summary>
    private readonly ContentControl _other = new() { IsVisible = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };

    /// <summary>Creates another view again, but never while the user presses something in it. The keyboard stays there.</summary>
    private readonly Rebuilder _rebuilder;

    /// <summary>Receives short outcomes.</summary>
    private readonly Action<string> _report;

    /// <summary>Outcomes of the script.</summary>
    private IReadOnlyList<QueryOutcome> _outcomes = [];

    /// <summary>Rows in the order that the user chose, or null for the order of the query.</summary>
    private SortedRows? _sorted;

    /// <summary>Stops the present sorting, or null when nothing is being sorted.</summary>
    private CancellationTokenSource? _sorting;

    /// <summary>Whether a note says that rows are being sorted.</summary>
    private bool _isSortNoted;

    /// <summary>Outcomes with rows, in the order of the strip.</summary>
    private QueryOutcome[] _results = [];

    /// <summary>Selected result.</summary>
    private int _selected;

    /// <summary>Whether the user reads the messages although there are results.</summary>
    private bool _reading;

    /// <summary>Created view and the rows that it shows.</summary>
    private (ResultPane Pane, IRowSource Rows)? _created;

    /// <summary>Column names of these rows.</summary>
    private string[] _names = [];

    /// <summary>Selected view of the result.</summary>
    private string _pane = GridTitle;

    /// <summary>Whether the user has chosen the selected cells. Otherwise the first row stays selected, whichever it is.</summary>
    private bool _isChosen;

    /// <summary>Number of selections in the grid when its rows were shown.</summary>
    private int _selections;

    /// <summary>Whether the script failed and the failure is shown.</summary>
    private bool _failed;

    /// <summary>Whether selections are being changed by this view instead of the user.</summary>
    private bool _updating;

    /// <summary>Place of the keyboard in a view that was removed until all rows have arrived, or null.</summary>
    private NamedPlace? _place;

    /// <summary>Initializes a new instance of the <see cref="ResultView"/> class.</summary>
    /// <param name="session">Source of the results.</param>
    /// <param name="panes">Views offered beside the grid.</param>
    /// <param name="report">Receives short outcomes.</param>
    private ResultView(IDataSession session, IReadOnlyList<ResultPane> panes, Action<string> report)
    {
        _session = session;
        _panes = panes;
        _report = report;
        _rebuilder = Rebuilder.Create(_other, () => _ = FocusFinder.Focus(_other));
        Panel = GridPanel.Create(report);
    }

    /// <summary>Gets the grid with its scroll bars and find bar.</summary>
    internal GridPanel Panel { get; }

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid => Panel.Grid;

    /// <summary>Gets or sets the values of the parameters of the script, or null.</summary>
    internal IReadOnlyDictionary<string, object?>? Parameters { get; set; }

    /// <summary>Gets the selected result, or null when messages are shown.</summary>
    internal QueryOutcome? Selected => !_reading && _selected < _results.Length ? _results[_selected] : null;

    /// <inheritdoc/>
    public void Dispose()
    {
        StopSorting();
        RemovePane();
        Panel.Dispose();
    }

    /// <summary>Creates the view.</summary>
    /// <param name="session">Source of the results.</param>
    /// <param name="panes">Views offered beside the grid.</param>
    /// <param name="report">Receives short outcomes, such as the number of copied values.</param>
    /// <returns>The view.</returns>
    internal static ResultView Create(IDataSession session, IReadOnlyList<ResultPane> panes, Action<string> report)
    {
        var view = new ResultView(session, panes, report);
        _ = Build.Paint(view._message, TextBlock.ForegroundProperty, Palette.Muted);
        var texts = new StackPanel();
        texts.Children.AddRange([view._error, view._message]);
        view._messages.Content = texts;
        view._note.Margin = new(TextMargin.Left, NoteTop, TextMargin.Right, 0);
        view._note.VerticalAlignment = VerticalAlignment.Top;
        view._note.HorizontalAlignment = HorizontalAlignment.Center;
        view._note.IsHitTestVisible = false;
        view._note.IsVisible = false;
        view.Panel.IsVisible = false;
        view.Panel.Prepare = view.Complete;
        view.Panel.Commands = view.CreateCommands;
        view.Grid.AddHandler(PointerPressedEvent, (_, _) => view._isChosen = true, RoutingStrategies.Bubble, true);
        AutomationProperties.SetName(view._strip, "Results");
        AutomationProperties.SetName(view._switch, "Views of the result");
        AutomationProperties.SetName(view._message, MessagesTitle);
        AutomationProperties.SetLiveSetting(view._message, AutomationLiveSetting.Polite);
        view._strip.SelectionChanged += (_, _) => view.Select(view._strip.SelectedIndex);
        view._switch.SelectionChanged += (_, _) => view.SelectPane((view._switch.SelectedItem as TabStripItem)?.Content as string);

        var strips = new Grid { ColumnDefinitions = new("*,Auto") };
        view._list.Content = view._strip;
        strips.Children.Add(view._list);
        strips.Children.Add(Build.Placed(view._switch, 0, 1));
        var layout = new Grid { RowDefinitions = new("Auto,*") };
        layout.Children.Add(strips);
        foreach (var child in (ReadOnlySpan<Control>)[view.Panel, view._note, view._messages, view._other])
        {
            layout.Children.Add(Build.Placed(child, 1, 0));
        }

        view.Content = layout;
        return view;
    }

    /// <summary>Shows the outcomes of a script. A running script is shown again after each change.</summary>
    /// <param name="outcomes">Outcomes so far.</param>
    /// <param name="keepView">Whether the outcomes come from the same script as the displayed ones, so that the selected result, position and widths stay.</param>
    internal void Show(IReadOnlyList<QueryOutcome> outcomes, bool keepView)
    {
        _reading &= !_failed;
        _failed = false;
        _outcomes = outcomes;
        _results = Array.FindAll([.. outcomes], static outcome => outcome.Rows is not null);
        if (!keepView)
        {
            _reading = false;
            _selected = 0;
            _pane = GridTitle;
            _sorted = null;
        }

        _selected = Math.Min(_selected, Math.Max(0, _results.Length - 1));
        var earlier = keepView ? _sorted : null;
        ShowSelected(keepView);
        RepeatSort(earlier);
    }

    /// <summary>Sorts the rows of the selected result, whose query is not run again.</summary>
    /// <param name="column">Column of the result.</param>
    /// <param name="isDescending">Whether the largest value comes first, or null for the order of the query.</param>
    /// <returns>Completion of the sorting.</returns>
    internal async Task SortAsync(int column, bool? isDescending)
    {
        StopSorting();
        if (Selected is not { Rows: { } rows, Duration: not null } outcome)
        {
            return;
        }

        if (isDescending is not { } descending)
        {
            _sorted = null;
            ShowRows(rows, true);
            GoToFirst();
            return;
        }

        if (rows.Count > SortedRows.MaximumRows)
        {
            _report($"Up to {SortedRows.MaximumRows:N0} rows can be sorted here. Add ORDER BY to the query instead.");
            return;
        }

        _isSortNoted = rows.Count > QuietRows;
        if (_isSortNoted)
        {
            _report($"Sorting {StatusText.Count(rows.Count, "row")}…");
        }

        if (!await ArrangeAsync(rows, column, descending))
        {
            return;
        }

        GoToFirst();
        if (outcome.Truncated)
        {
            _report($"Sorted the {StatusText.Count(rows.Count, "row")} shown here. The query has more rows; add ORDER BY to sort all of them.");
        }
    }

    /// <summary>Explains a failure. The outcomes received before it stay available.</summary>
    /// <param name="details">Explanation.</param>
    /// <param name="locate">Selects the mistake in the editor, or null when its place is not known.</param>
    internal void ShowError(ErrorDetails details, Action? locate)
    {
        _error.Show(details, locate);
        _reading |= !_failed;
        _failed = true;
        ShowSelected(false);
    }

    /// <summary>Shows a text instead of results.</summary>
    /// <param name="text">Text.</param>
    internal void ShowMessage(string text)
    {
        Show([], false);
        _message.Text = text;
    }

    /// <summary>Names a result with its number of rows.</summary>
    /// <param name="index">Position among the results.</param>
    /// <param name="outcome">Result.</param>
    /// <returns>Text such as <c>Result 1 (1,000+)</c>.</returns>
    private static string Title(int index, QueryOutcome outcome) => $"Result {index + 1} ({outcome.Rows!.Count:N0}{(outcome.Truncated ? "+" : string.Empty)})";

    /// <summary>Shortens a statement to one line.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Its beginning.</returns>
    private static string Shorten(string sql)
    {
        var text = NativeStatement.FromFirstWord(sql);
        return CellText.Preview(text.Length > StatementLength ? $"{text.AsSpan(0, StatementLength)}…" : text).Trim();
    }

    /// <summary>Updates the strip of results.</summary>
    private void ShowStrip()
    {
        var titles = new List<string>(_results.Length + 1);
        for (var index = 0; index < _results.Length; index++)
        {
            titles.Add(Title(index, _results[index]));
        }

        if (_failed || _results.Length != _outcomes.Count || HasMessages())
        {
            titles.Add(MessagesTitle);
        }

        // The area is hidden and not only its content, because a scroll area keeps the width of content that is no longer visible, and its bar.
        _list.IsVisible = _outcomes.Count > 1 || (_failed && _results.Length != 0);
        Fill(_strip, titles, Selected is null ? titles.Count - 1 : _selected);
    }

    /// <summary>Reports whether a result came with a text.</summary>
    /// <returns>Whether there is something to read.</returns>
    private bool HasMessages()
    {
        foreach (var outcome in _outcomes)
        {
            if (outcome.Message is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Changes the entries of a strip without losing its keyboard focus.</summary>
    /// <param name="strip">Strip.</param>
    /// <param name="titles">Entry names.</param>
    /// <param name="selected">Selected entry.</param>
    private void Fill(TabStrip strip, List<string> titles, int selected)
    {
        _updating = true;
        while (strip.Items.Count > titles.Count)
        {
            strip.Items.RemoveAt(strip.Items.Count - 1);
        }

        for (var index = 0; index < titles.Count; index++)
        {
            if (index == strip.Items.Count)
            {
                _ = strip.Items.Add(new TabStripItem { FontSize = StripTextSize, MinHeight = StripHeight, Padding = StripPadding });
            }

            ((TabStripItem)strip.Items[index]!).Content = titles[index];
        }

        strip.SelectedIndex = Math.Min(selected, titles.Count - 1);
        _updating = false;
    }

    /// <summary>Changes the selected result.</summary>
    /// <param name="index">Entry in the strip.</param>
    private void Select(int index)
    {
        if (_updating || index < 0)
        {
            return;
        }

        _reading = index >= _results.Length;
        _selected = _reading ? _selected : index;
        ShowSelected(false);
    }

    /// <summary>Changes the view of the selected result.</summary>
    /// <param name="title">View name.</param>
    private void SelectPane(string? title)
    {
        if (_updating || title is null || title == _pane)
        {
            return;
        }

        _pane = title;
        ShowSelected(true);
    }

    /// <summary>Shows the selected result, the messages or the failure. The keyboard stays with the rows, also when another view of them is created again.</summary>
    /// <param name="keepView">Whether to keep the position in the grid.</param>
    private void ShowSelected(bool keepView)
    {
        // The grid has the keyboard for the other view until all rows have arrived.
        var hadKeyboard = FocusFinder.IsWithin(_other) || FocusFinder.IsWithin(Panel);
        _place = NamedPlace.Of(_other) ?? (hadKeyboard ? _place : null);
        ShowParts(Selected, keepView);
        if (hadKeyboard)
        {
            KeepKeyboard();
        }
    }

    /// <summary>Gives the keyboard to the visible view of the rows when the one that had it was removed.</summary>
    private void KeepKeyboard()
    {
        if (FocusFinder.Current(this) is not (null or TopLevel))
        {
            return;
        }

        if (Panel.IsVisible)
        {
            _ = Grid.Focus();
        }
        else if (_other.IsVisible)
        {
            _other.UpdateLayout();
            _ = _place?.Return() is true || FocusFinder.Focus(_other);
        }
    }

    /// <summary>Shows the parts that belong to a result, to the messages or to the failure.</summary>
    /// <param name="outcome">Selected result, or null.</param>
    /// <param name="keepView">Whether to keep the position in the grid.</param>
    private void ShowParts(QueryOutcome? outcome, bool keepView)
    {
        var rows = outcome?.Rows;
        ShowStrip();
        ShowRows(rows, keepView);
        ShowPanes(outcome, keepView);
        Panel.IsVisible = rows is not null && !_other.IsVisible;

        // The statistics belong to selected cells, which another view does not show.
        Panel.Summary.IsVisible = Panel.IsVisible;
        _note.IsVisible = Panel.IsVisible && rows is { Count: 0 } && outcome?.Duration is not null;
        _note.Text = outcome is { IsStopped: true } ? StoppedEarly : NoRows;
        _error.IsVisible = _failed;
        _messages.IsVisible = rows is null;
        _message.IsVisible = !_failed || _outcomes.Count != 0;
        if (rows is null && _outcomes.Count != 0)
        {
            _message.Text = Messages();
        }
    }

    /// <summary>Attaches or extends the rows of the grid, in the order that the user chose.</summary>
    /// <param name="rows">Rows, or null.</param>
    /// <param name="keepView">Whether to keep the position in the grid.</param>
    private void ShowRows(ResultPages? rows, bool keepView)
    {
        var sorted = Ordered(rows);
        IRowSource? shown = sorted is null ? rows : sorted;
        if (ReferenceEquals(shown, Grid.Source))
        {
            Grid.Update();
            return;
        }

        // Rows that are still on their way cannot be compared.
        _isChosen |= Grid.Selections != _selections;
        var place = keepView && _isChosen && Selected is { Duration: not null } repeated ? SelectedRows.Of(Grid, repeated.Sql) : null;
        var before = Grid.Selections;
        Grid.Show(shown, keepView);
        Grid.Sorts = sorted is null ? [] : [new(sorted.Column, sorted.IsDescending)];
        if (Grid.Selections != before)
        {
            _isChosen = false;
        }
        else
        {
            place?.Return(Grid);
        }

        _selections = Grid.Selections;
    }

    /// <summary>Goes to the first row of another order, which nobody has chosen.</summary>
    private void GoToFirst()
    {
        Grid.GoTo(0);
        (_isChosen, _selections) = (false, Grid.Selections);
    }

    /// <summary>Finds the rows of a result in the order that the user chose.</summary>
    /// <param name="rows">Rows in the order of the query, or null.</param>
    /// <returns>The sorted rows, or null when the user did not sort this result.</returns>
    private SortedRows? Ordered(ResultPages? rows) => ReferenceEquals(_sorted?.Rows, rows) ? _sorted : null;

    /// <summary>Creates the commands that sort by a column.</summary>
    /// <param name="target">Place in the grid.</param>
    /// <returns>The items for a column name, or none for other places.</returns>
    private IReadOnlyList<Control> CreateCommands(GridTarget target)
    {
        if (target.Kind is not GridTargetKind.Header || Selected is not { } outcome)
        {
            return [];
        }

        var column = target.Column;
        var isFinished = outcome.Duration is not null;
        var present = Grid.Source as SortedRows;
        bool? direction = present?.Column == column ? present.IsDescending : null;
        return
        [
            Build.Command("Sort ascending", () => _ = SortAsync(column, false), isFinished && direction is not false),
            Build.Command("Sort descending", () => _ = SortAsync(column, true), isFinished && direction is not true),
            Build.Command("Order of the query", () => _ = SortAsync(column, null), present is not null),
        ];
    }

    /// <summary>Sorts the rows of a repeated query like the rows that they replace.</summary>
    /// <param name="earlier">Rows in the order that the user chose for the earlier rows, or null.</param>
    private void RepeatSort(SortedRows? earlier)
    {
        if (earlier is null || ReferenceEquals(earlier, Grid.Source) || Selected is not { Rows: { } rows, Duration: not null })
        {
            return;
        }

        if (earlier.Column >= rows.Columns.Current.Length || !earlier.Columns.Current.AsSpan().SequenceEqual(rows.Columns.Current))
        {
            return;
        }

        StopSorting();
        _ = ArrangeAsync(rows, earlier.Column, earlier.IsDescending);
    }

    /// <summary>Sorts rows and shows them. A few rows are sorted at once, more on a worker thread.</summary>
    /// <param name="rows">Rows of a finished result.</param>
    /// <param name="column">Column that decides.</param>
    /// <param name="descending">Whether the largest value comes first.</param>
    /// <returns>Whether the sorted rows are shown.</returns>
    private async Task<bool> ArrangeAsync(ResultPages rows, int column, bool descending)
    {
        var sorting = new CancellationTokenSource();
        _sorting = sorting;
        try
        {
            var token = sorting.Token;
            var sorted = rows.Count <= ImmediateRows
                ? SortedRows.Create(rows, column, descending, token)
                : await Task.Run(() => SortedRows.Create(rows, column, descending, token), token);
            token.ThrowIfCancellationRequested();
            _sorted = sorted;
        }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
        {
            // Another order or result replaced this one.
            return false;
        }
        catch (IOException error)
        {
            // The note is removed first, so that the explanation stays.
            FinishSorting(sorting);
            _report(ErrorText.For(error));
            return false;
        }
        finally
        {
            FinishSorting(sorting);
        }

        if (!ReferenceEquals(rows, Selected?.Rows))
        {
            // Another result was selected meanwhile. The order is applied when this one is selected again.
            return false;
        }

        ShowRows(rows, true);
        return true;
    }

    /// <summary>Stops the present sorting.</summary>
    private void StopSorting()
    {
        _sorting?.Cancel();
        _sorting?.Dispose();
        _sorting = null;
        if (!_isSortNoted)
        {
            return;
        }

        _isSortNoted = false;
        _report(string.Empty);
    }

    /// <summary>Ends a sorting that no other one has replaced.</summary>
    /// <param name="sorting">The sorting.</param>
    private void FinishSorting(CancellationTokenSource sorting)
    {
        if (ReferenceEquals(_sorting, sorting))
        {
            StopSorting();
        }
    }

    /// <summary>Offers the other views that can show a finished result, and creates the selected one.</summary>
    /// <param name="outcome">Selected result, or null.</param>
    /// <param name="keepView">Whether the present view can show the rows, because they come from the same query.</param>
    private void ShowPanes(QueryOutcome? outcome, bool keepView)
    {
        var titles = new List<string> { GridTitle };
        ResultPane? selected = null;
        if (outcome is { Rows: { } rows, Duration: not null } && _panes.Count != 0)
        {
            var context = new ResultContext(_session, outcome.Sql, rows, rows.Columns) { IsTruncated = outcome.Truncated, Parameters = Parameters };
            foreach (var pane in _panes)
            {
                if (!pane.Applies(context))
                {
                    continue;
                }

                selected = pane.Title == _pane ? pane : selected;
                titles.Add(pane.Title);
            }

            ShowPane(selected, context, keepView);
        }
        else
        {
            RemovePane();
        }

        // The strip keeps its place while the rows arrive, so that the grid does not move when the query ends.
        _switch.IsVisible = titles.Count > 1 || (outcome is { Duration: null } && _panes.Count != 0);
        Fill(_switch, titles, selected is null ? 0 : titles.IndexOf(selected.Title));
    }

    /// <summary>Shows another view of the result unless it is already shown. After a repeated query the same view goes on, so that open lists, the keyboard and the visible part stay.</summary>
    /// <param name="pane">View, or null for the grid.</param>
    /// <param name="context">Result.</param>
    /// <param name="keepView">Whether the present view can show the rows, because they come from the same query.</param>
    private void ShowPane(ResultPane? pane, ResultContext context, bool keepView)
    {
        if (pane is null)
        {
            RemovePane();
            return;
        }

        var isSame = _created is { } created && ReferenceEquals(created.Pane, pane);
        if (isSame && ReferenceEquals(_created!.Value.Rows, context.Rows))
        {
            return;
        }

        var goesOn = isSame && keepView && _names.AsSpan().SequenceEqual(context.Columns.Current);
        (_created, _names) = ((pane, context.Rows), context.Columns.Current);
        if (goesOn && pane.Update is { } update && _other.Content is Control view)
        {
            update(view, context);
            return;
        }

        _other.IsVisible = true;
        _rebuilder.Run(() => CreatePane(pane, context));
    }

    /// <summary>Creates another view of a result in place of the present one.</summary>
    /// <param name="pane">View.</param>
    /// <param name="context">Result.</param>
    private void CreatePane(ResultPane pane, ResultContext context)
    {
        if (_created is not { } created || !ReferenceEquals(created.Pane, pane) || !ReferenceEquals(created.Rows, context.Rows))
        {
            // Another view was chosen before the user let go.
            return;
        }

        var earlier = _other.Content;
        _other.Content = pane.Create(context);
        (earlier as IDisposable)?.Dispose();
    }

    /// <summary>Removes another view of a result.</summary>
    private void RemovePane()
    {
        var content = _other.Content;
        _other.Content = null;
        _created = null;
        _other.IsVisible = false;
        (content as IDisposable)?.Dispose();
    }

    /// <summary>Lists what each statement did.</summary>
    /// <returns>Text for the messages.</returns>
    private string Messages()
    {
        if (!_failed && _outcomes is [var single])
        {
            return single.Message is { } message ? $"{single.Summary}{Environment.NewLine}{message}" : single.Summary;
        }

        var text = new StringBuilder();
        for (var index = 0; index < _outcomes.Count && text.Length < MaximumMessages; index++)
        {
            var outcome = _outcomes[index];
            _ = text.Append(index == 0 ? string.Empty : Environment.NewLine).AppendLine($"{index + 1:N0}. {Shorten(outcome.Sql)}").Append("    ").AppendLine(outcome.Summary);
            if (outcome.Message is { } message)
            {
                _ = text.Append("    ").AppendLine(message.ReplaceLineEndings($"{Environment.NewLine}    "));
            }
        }

        return text.ToString();
    }

    /// <summary>Adds the table and the dialect of the source to a copy.</summary>
    /// <param name="request">Selected cells.</param>
    /// <returns>The completed request.</returns>
    private CopyRequest Complete(CopyRequest request)
    {
        if (request.Style is not CopyStyle.Insert || Selected is not { } outcome)
        {
            return request;
        }

        var table = SqlScript.SourceName(outcome.Sql) ?? request.Table;
        try
        {
            return request with { Table = table, Dialect = _session.Dialect };
        }
        catch (NotSupportedException)
        {
            return request with { Table = table };
        }
    }
}
