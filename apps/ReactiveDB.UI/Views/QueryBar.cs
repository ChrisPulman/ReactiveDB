// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Actions above an editor.</summary>
internal sealed class QueryBar : WrapPanel
{
    /// <summary>Row limits offered by the editor. Zero fetches every row.</summary>
    private static readonly int[] Limits = [Settings.DefaultRowLimit, 10_000, 100_000, 0];

    /// <summary>Space around the actions.</summary>
    private static readonly Thickness BarMargin = new(8, 6);

    /// <summary>Starts the selection or the script.</summary>
    private readonly Button _run;

    /// <summary>Starts the statement at the caret.</summary>
    private readonly Button _statement;

    /// <summary>Stops a query.</summary>
    private readonly Button _cancel;

    /// <summary>Repeats the query after changes, or null when the source reports none.</summary>
    private readonly ToggleSwitch? _live;

    /// <summary>Lists further commands, or null when there are none.</summary>
    private readonly Button? _more;

    /// <summary>Whether a script is prepared that did not start yet.</summary>
    private bool _isPreparing;

    /// <summary>Initializes a new instance of the <see cref="QueryBar"/> class.</summary>
    /// <param name="view">Editor.</param>
    /// <param name="actions">Delegated actions.</param>
    internal QueryBar(QueryView view, QueryActions actions)
    {
        Margin = BarMargin;
        ItemSpacing = Build.Gap;
        LineSpacing = Build.Gap;
        _run = Build.Action("Run", "Run the selection or the whole script (F5)", view.Run);
        _run.Classes.Add("accent");
        _statement = Build.Action("Run statement", "Run the statement at the cursor (Ctrl+Enter). Its lines are marked beside the numbers.", () => _ = view.RunStatementAsync());
        _cancel = Build.Action("Cancel", "Stop the running query (Esc)", view.Cancel);
        Children.AddRange([_run, _statement, _cancel, CreateLimit(view), Build.Action("Export…", "Save every row of this query to a file", () => actions.Export(view))]);
        if (view.Session.CanImport)
        {
            Children.Add(Build.Action("Import…", "Create a table from a data file", actions.Import));
        }

        if (view.Session.Changes is not null)
        {
            _live = new() { OnContent = "Live", OffContent = "Live" };
            AutomationProperties.SetName(_live, "Live");
            ToolTip.SetTip(_live, $"Run the query again whenever the database changes, with up to {QueryView.MaximumLiveRows:N0} rows");
            Children.Add(_live);
        }

        if (actions.Menu is { } menu)
        {
            _more = CreateMenu(menu);
            Children.Add(_more);
        }

        SetRunning(false);
    }

    /// <summary>Gets a value indicating whether the query is repeated after changes.</summary>
    internal bool IsLive => _live is { IsChecked: true };

    /// <summary>Gets a value indicating whether a query is running, or its outcome is not shown yet.</summary>
    internal bool IsRunning { get; private set; }

    /// <summary>Adds an input before the button with further commands, which stays the last one.</summary>
    /// <param name="input">Input.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddChoice(Control input) => Children.Insert(_more is null ? Children.Count : Children.IndexOf(_more), input);

    /// <summary>Changes which actions are available.</summary>
    /// <param name="running">Whether a query is running.</param>
    /// <param name="repeating">Whether it repeats the latest one, which makes room for another script.</param>
    internal void SetRunning(bool running, bool repeating = false)
    {
        IsRunning = running;
        _run.IsEnabled = !running || repeating;
        _statement.IsEnabled = !running || repeating;
        _cancel.IsEnabled = running || _isPreparing;
    }

    /// <summary>Offers to run a query again after the present one has ended. The keyboard moves from Cancel to the button that starts a query, unless the user has pressed Cancel.</summary>
    /// <param name="isCanceled">Whether the user has stopped the query.</param>
    /// <returns>Whether the keyboard has moved.</returns>
    internal bool End(bool isCanceled)
    {
        var moves = _cancel.IsFocused && !isCanceled;
        SetRunning(false);
        return moves && !_cancel.IsEnabled && _run.Focus();
    }

    /// <summary>Offers to cancel a script before it starts.</summary>
    /// <param name="preparing">Whether a script is prepared.</param>
    internal void SetPreparing(bool preparing)
    {
        _isPreparing = preparing;
        _cancel.IsEnabled = preparing || IsRunning;
    }

    /// <summary>Describes a row limit.</summary>
    /// <param name="limit">Rows, or zero.</param>
    /// <returns>Display text.</returns>
    private static string LimitText(int limit) => limit == 0 ? "All rows" : $"First {limit:N0}";

    /// <summary>Creates the button for further commands, which are listed when it is pressed.</summary>
    /// <param name="commands">Creates the entries.</param>
    /// <returns>The button.</returns>
    private static Button CreateMenu(Func<IReadOnlyList<Control>> commands)
    {
        Button? more = null;
        more = Build.IconAction(
            Icons.More,
            "Save, format, history and other actions",
            () => new MenuFlyout { ItemsSource = commands(), Placement = PlacementMode.BottomEdgeAlignedLeft }.ShowAt(more!));
        return more;
    }

    /// <summary>Creates the row limit of an editor.</summary>
    /// <param name="view">Editor.</param>
    /// <returns>The input.</returns>
    private static ComboBox CreateLimit(QueryView view)
    {
        var limits = Array.IndexOf(Limits, view.RowLimit) < 0 ? [view.RowLimit, .. Limits] : Limits;
        var limit = new ComboBox { VerticalAlignment = VerticalAlignment.Stretch, ItemsSource = Array.ConvertAll(limits, LimitText), SelectedIndex = Array.IndexOf(limits, view.RowLimit) };
        AutomationProperties.SetName(limit, "Row limit");
        ToolTip.SetTip(limit, "Rows fetched into the grid by this editor. All rows are kept in a temporary file. Exports always contain every row.");
        limit.SelectionChanged += (_, _) => view.RowLimit = limits[limit.SelectedIndex];
        return limit;
    }
}
