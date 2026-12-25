// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Transfer;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Compares two sides and shows their differences while they are found.</summary>
internal sealed class ComparePage : IPage, IRowsOwner
{
    /// <summary>Space around the parts.</summary>
    private const double PageGap = 8;

    /// <summary>Most columns that a message names.</summary>
    private const int ShownColumns = 5;

    /// <summary>Width of a filter, which fits a number of six digits, so that the buttons beside it stay in their place while rows are counted.</summary>
    private const double CountWidth = 130;

    /// <summary>Time between two updates of the numbers.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>Application that owns the page.</summary>
    private readonly AppShell _shell;

    /// <summary>Compared sides.</summary>
    private readonly TextBlock _sides = Build.Text(string.Empty);

    /// <summary>Numbers of rows, or a problem.</summary>
    private readonly TextBlock _status = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Filters and actions.</summary>
    private readonly WrapPanel _bar = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>List of the differences.</summary>
    private readonly GridPanel _grid;

    /// <summary>Filters by the kind that they show.</summary>
    private readonly List<(DifferenceKinds Kind, string Text, ToggleButton Button)> _filters = [];

    /// <summary>Starts the comparison again.</summary>
    private readonly Button _again;

    /// <summary>Stops the comparison.</summary>
    private readonly Button _cancel;

    /// <summary>Changes one of the sides.</summary>
    private readonly Button _equalize;

    /// <summary>Writes the differences to a file.</summary>
    private readonly Button _export;

    /// <summary>Takes the latest change back.</summary>
    private readonly Button _undo;

    /// <summary>Updates the numbers while rows are read.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = RefreshInterval };

    /// <summary>Ends with the page.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Stops the current comparison, or null.</summary>
    private CancellationTokenSource? _running;

    /// <summary>Completion of the latest comparison.</summary>
    private Task _comparison = Task.CompletedTask;

    /// <summary>Whether no more comparisons start.</summary>
    private bool _isClosed;

    /// <summary>What is compared.</summary>
    private ComparePlan _plan;

    /// <summary>Differences found so far, or null.</summary>
    private DifferenceStore? _store;

    /// <summary>Shown differences, or null.</summary>
    private DifferenceRows? _rows;

    /// <summary>Change that can be undone, or null.</summary>
    private (NativeSession Session, UndoEntry Entry)? _change;

    /// <summary>Reason why the comparison ended early, or null.</summary>
    private string? _problem;

    /// <summary>Initializes a new instance of the <see cref="ComparePage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">What is compared.</param>
    /// <param name="key">Identity of the page.</param>
    private ComparePage(AppShell shell, ComparePlan plan, string key)
    {
        _shell = shell;
        _plan = plan;
        Key = key;
        Title = new(new($"{plan.Left.Input.Name} differences", plan.Left.Input.Session.Name));
        _grid = GridPanel.Create(shell.Work.Report);
        _again = Build.Action("Compare again", "Read both sides again (F5)", () => _ = CompareAsync(_plan));
        _cancel = Build.Action("Cancel", "Stop reading. The differences found so far stay.", () => _running?.Cancel());
        _equalize = Build.Action("Make equal…", "Change one side, or write a script that does", () => _ = EqualizeAsync());
        _export = Build.Action("Export…", "Save the differences in the list with the values of both sides", () => _ = _shell.Commands.RunAsync(CommandIds.Export, _shell.Target));
        _undo = Build.Action("Undo the change", "Return the table to its state before the change", () => _ = UndoAsync());
        View = CreateView();
    }

    /// <inheritdoc/>
    public Control View { get; }

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _plan.Left.Input.Session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => [_again, _grid.Grid];

    /// <inheritdoc/>
    public RowsOffer? Offer => _store is { Count: > 0 } store ? new("differences", Session, null, string.Empty, new DifferenceRows(store, Kinds, true)) { IsComplete = true } : null;

    /// <summary>Gets the shown kinds.</summary>
    private DifferenceKinds Kinds
    {
        get
        {
            var kinds = DifferenceKinds.None;
            foreach (var (kind, _, button) in _filters)
            {
                kinds |= button.IsChecked is true ? kind : DifferenceKinds.None;
            }

            return kinds;
        }
    }

    /// <inheritdoc/>
    public void Focus() => _ = _grid.Grid.Focus();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (modifiers != KeyModifiers.None)
        {
            return false;
        }

        if (key is Avalonia.Input.Key.F5 && _running is null)
        {
            _ = CompareAsync(_plan);
            return true;
        }

        if (key is not Avalonia.Input.Key.Escape || _running is null)
        {
            return false;
        }

        _running.Cancel();
        return true;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _isClosed = true;
        _timer.Stop();
        _subscriptions.Dispose();
        await (_running?.CancelAsync() ?? Task.CompletedTask);
        await _comparison;
        _running?.Dispose();
        _grid.Dispose();
        _store?.Dispose();
        Title.Dispose();
    }

    /// <summary>Creates the page.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">What is compared.</param>
    /// <param name="key">Identity of the page.</param>
    /// <returns>The page.</returns>
    internal static ComparePage Create(AppShell shell, ComparePlan plan, string key)
    {
        var page = new ComparePage(shell, plan, key);
        page._timer.Tick += (_, _) => page.Update();
        _ = shell.Sources.Removed.Subscribe(page.Leave).DisposeWith(page._subscriptions);
        return page;
    }

    /// <summary>Starts a comparison. It ends the current one.</summary>
    /// <param name="plan">What is compared.</param>
    /// <returns>Completion of the comparison.</returns>
    internal Task CompareAsync(ComparePlan plan) => _comparison = RunAsync(plan, _comparison);

    /// <summary>Names the columns that were not compared because only one side has them.</summary>
    /// <param name="store">Differences.</param>
    /// <returns>Sentence, or an empty string.</returns>
    private static string Unmatched(DifferenceStore store)
    {
        List<string> columns = [.. store.Comparer.Unmatched(true), .. store.Comparer.Unmatched(false)];
        if (columns.Count == 0)
        {
            return string.Empty;
        }

        var names = string.Join(", ", columns.GetRange(0, Math.Min(columns.Count, ShownColumns)));
        var more = columns.Count > ShownColumns ? $" and {columns.Count - ShownColumns:N0} more" : string.Empty;
        return $" Only one side has {names}{more}, so {(columns.Count == 1 ? "it was" : "they were")} not compared.";
    }

    /// <summary>Names a number of rows for a filter.</summary>
    /// <param name="counts">Numbers.</param>
    /// <param name="kind">Shown kind.</param>
    /// <returns>Number of the differences.</returns>
    private static long CountOf(in CompareCounts counts, DifferenceKinds kind) => kind switch
    {
        DifferenceKinds.Left => counts.Removed,
        DifferenceKinds.Right => counts.Added,
        _ => counts.Changed,
    };

    /// <summary>Arranges the controls.</summary>
    /// <returns>Content of the page.</returns>
    private DockPanel CreateView()
    {
        foreach (var (kind, text, tip) in ((DifferenceKinds Kind, string Text, string Tip)[])[
            (DifferenceKinds.Left, "Only left", "Show rows that only the left side has"),
            (DifferenceKinds.Right, "Only right", "Show rows that only the right side has"),
            (DifferenceKinds.Changed, "Changed", "Show rows with different values"),
        ])
        {
            var button = new ToggleButton { Content = text, IsChecked = true, MinWidth = CountWidth, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center };
            ToolTip.SetTip(button, tip);
            AutomationProperties.SetHelpText(button, tip);
            button.IsCheckedChanged += (_, _) => ShowRows();
            _filters.Add((kind, text, button));
            _bar.Children.Add(button);
        }

        var settings = Build.Action("Settings…", "Choose other tables, another key or other columns", () => _ = DataCompare.AskAsync(_shell, _plan.Left.Input, _plan.Right.Input, _plan));
        _bar.Children.AddRange([_again, _cancel, settings, _equalize, _export, _undo]);
        AutomationProperties.SetName(_grid.Grid, "Differences");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _undo.IsVisible = false;
        var head = new StackPanel { Spacing = PageGap, Margin = new(PageGap) };
        head.Children.AddRange([_sides, _bar, _status]);
        var view = new DockPanel();
        view.Children.AddRange([Build.Docked(head, Dock.Top), _grid]);
        return view;
    }

    /// <summary>Reads both sides.</summary>
    /// <param name="plan">What is compared.</param>
    /// <param name="earlier">Earlier comparison.</param>
    /// <returns>Completion of the comparison.</returns>
    private async Task RunAsync(ComparePlan plan, Task earlier)
    {
        await (_running?.CancelAsync() ?? Task.CompletedTask);
        await earlier;
        if (_isClosed)
        {
            return;
        }

        (_plan, _problem) = (plan, null);
        using var running = _running = new();
        try
        {
            var previous = _store;
            var store = _store = new(plan);
            ShowRows();
            previous?.Dispose();
            _timer.Start();
            Update();
            var request = new WorkRequest($"Comparing {plan.Left.Input.Label} with {plan.Right.Input.Label}");
            _ = await _shell.Work.RunAsync(request, (progress, token) => Task.Run(() => FillAsync(store, progress, running.Token, token), token));
        }
        catch (InvalidOperationException error)
        {
            _problem = ErrorText.For(error);
        }
        finally
        {
            _running = null;
            _timer.Stop();
            Update();
        }
    }

    /// <summary>Finds the differences on a worker thread.</summary>
    /// <param name="store">Receives the differences.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="page">Ends with the page or its Cancel button.</param>
    /// <param name="cancellationToken">Ends with the Cancel button of the status bar.</param>
    /// <returns>Whether every row was read.</returns>
    private async Task<bool> FillAsync(DifferenceStore store, IProgress<WorkProgress> progress, CancellationToken page, CancellationToken cancellationToken)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(page, cancellationToken);
        var total = _plan.Left.Side.Table.Rows + _plan.Right.Side.Table.Rows;
        try
        {
            await store.FillAsync(new CountProgress(progress, total), stopping.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception error)
        {
            _problem = error is OperationCanceledException ? "Canceled. The list is incomplete." : ErrorText.For(error);
            throw;
        }
    }

    /// <summary>Shows the chosen kinds. Another difference can have the place of the selected one then, so nothing is selected until the user chooses again.</summary>
    private void ShowRows()
    {
        if (_store is not { } store)
        {
            return;
        }

        var isFirst = _rows is null;
        _rows = new(store, Kinds, false);
        _grid.Grid.Marks = new DifferenceMarks(_rows);
        _grid.Grid.Show(_rows, true);
        if (!isFirst)
        {
            _grid.Grid.Release();
        }
    }

    /// <summary>Shows the latest numbers.</summary>
    private void Update()
    {
        var counts = _store?.Counts ?? default;
        _sides.Text = $"Left: {_plan.Left.Input.Label}\nRight: {_plan.Right.Input.Label}";
        foreach (var (kind, text, button) in _filters)
        {
            button.Content = $"{text}: {CountOf(counts, kind):N0}";
        }

        var isRunning = _running is not null;
        UpdateActions(isRunning);
        _status.Text = _problem ?? Describe(counts, isRunning);
        _ = Build.Paint(_status, TextBlock.ForegroundProperty, _problem is null ? Palette.Muted : Palette.Danger);
        _grid.Grid.Update();
    }

    /// <summary>Enables the actions that can be used now. Each one keeps its place, so that a click on Cancel at the end of the comparison does not start another one.</summary>
    /// <param name="isRunning">Whether rows are still read.</param>
    private void UpdateActions(bool isRunning)
    {
        var used = FocusFinder.IsWithin(_bar) ? FocusFinder.Current(_bar) : null;
        (_again.IsEnabled, _cancel.IsEnabled) = (!isRunning, isRunning);
        _equalize.IsEnabled = !isRunning && _store is { Count: > 0 };
        _export.IsEnabled = _equalize.IsEnabled;
        (_undo.IsVisible, _undo.IsEnabled) = (_change is not null, !isRunning);
        if (used is { IsEffectivelyEnabled: false } or { IsEffectivelyVisible: false })
        {
            // The rows do nothing with a second press of the same key.
            Focus();
        }
    }

    /// <summary>Describes the numbers.</summary>
    /// <param name="counts">Numbers.</param>
    /// <param name="isRunning">Whether rows are still read.</param>
    /// <returns>Text.</returns>
    private string Describe(in CompareCounts counts, bool isRunning)
    {
        if (isRunning)
        {
            return $"Comparing… {StatusText.Rows(counts.Left)} left and {StatusText.Rows(counts.Right)} right read";
        }

        var text = $"{StatusText.Rows(counts.Left)} left, {StatusText.Rows(counts.Right)} right, {StatusText.Rows(counts.Same)} equal";
        var note = counts switch
        {
            { Changed: > 0 } => " A changed cell shows the left and the right value.",
            { Added: 0, Removed: 0 } => " There are no differences.",
            _ => string.Empty,
        };
        return $"{text}.{note}{(_store is { } store ? Unmatched(store) : string.Empty)}";
    }

    /// <summary>Changes one side and compares again.</summary>
    /// <returns>Completion of the change.</returns>
    private async Task EqualizeAsync()
    {
        if (_store is not { } store || _rows is not { } rows || rows.Count == 0)
        {
            _shell.Work.Report("The list has no differences.");
            return;
        }

        var before = Latest();
        if (!await EqualizeDialog.RunAsync(_shell, store, rows, _grid.Grid.IsReleased ? null : _grid.Grid.Range))
        {
            return;
        }

        var after = Latest();
        _change = null;
        for (var index = 0; index < after.Length; index++)
        {
            if (after[index] is { Session: { } session, Entry: { Refusal: null } entry } && !ReferenceEquals(entry, before[index].Entry))
            {
                _change = (session, entry);
            }
        }

        await CompareAsync(_plan);
    }

    /// <summary>Gets the latest change of both sides that can be undone.</summary>
    /// <returns>Changes, which are null for other sources.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private (NativeSession? Session, UndoEntry? Entry)[] Latest() => Array.ConvertAll<IDataSession, (NativeSession? Session, UndoEntry? Entry)>(
        [_plan.Left.Input.Session, _plan.Right.Input.Session],
        static session => session is NativeSession { Undo.Entries.Value: [var entry, ..] } native ? (native, entry) : default);

    /// <summary>Takes the latest change back and compares again.</summary>
    /// <returns>Completion of the undo.</returns>
    private async Task UndoAsync()
    {
        if (_change is not var (session, entry))
        {
            return;
        }

        var request = new WorkRequest(entry.Title, session) { Loss = WorkRequest.Repeat };
        var (succeeded, outcome) = await _shell.Work.RunAsync(request, (_, token) => Task.Run(() => session.Undo.UndoAsync(entry, token).AsTask(), token));
        if (!succeeded || outcome is null)
        {
            return;
        }

        if (outcome.Conflicts.Count != 0)
        {
            await _shell.Dialogs.MessageAsync("Nothing was undone", $"{StatusText.Rows(outcome.Conflicts.Count)} changed again after the change.");
            return;
        }

        _change = null;
        await OpenTables.RefreshAsync(_shell, session);
        await _shell.RefreshAsync(session);
        await CompareAsync(_plan);
    }

    /// <summary>Closes the page together with the right source. The workspace does so for the left one.</summary>
    /// <param name="session">Closed source.</param>
    private void Leave(IDataSession session)
    {
        if (ReferenceEquals(session, _plan.Right.Input.Session) && !ReferenceEquals(session, Session))
        {
            _ = _shell.Pages.CloseAsync(this);
        }
    }
}
