// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Lists the columns of rows with their values and distributions. A part of the rows is shown first.</summary>
internal sealed class ProfileView : DockPanel, IDisposable
{
    /// <summary>Largest table that is read completely without a question.</summary>
    internal const long AutomaticRows = 1_000_000;

    /// <summary>Width from which the details are always visible.</summary>
    private const double WideWidth = 720;

    /// <summary>Space around the bar.</summary>
    private const double Space = 8;

    /// <summary>Application that opens queries.</summary>
    private readonly AppShell _shell;

    /// <summary>Virtualized list of columns.</summary>
    private readonly ListBox _list = new() { BorderThickness = default, Background = Brushes.Transparent };

    /// <summary>Described columns. The chosen one, the keyboard and the visible part stay when more rows were read.</summary>
    private readonly EntryList<ColumnSummary> _columns;

    /// <summary>Place of the details.</summary>
    private readonly ContentControl _side = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };

    /// <summary>Divides the space between the list and the details.</summary>
    private readonly Grid _body = new() { ColumnDefinitions = new("6*,5*") };

    /// <summary>Tells which rows were read.</summary>
    private readonly TextBlock _scope = Build.Label(string.Empty);

    /// <summary>Returns from the details to the list in a narrow window.</summary>
    private readonly Button _back;

    /// <summary>Reads all rows.</summary>
    private readonly Button _all;

    /// <summary>Reads the rows again.</summary>
    private readonly Button _refresh;

    /// <summary>Calculation and its progress.</summary>
    private readonly WorkLine _work;

    /// <summary>Finds the rows to describe.</summary>
    private Func<CancellationToken, Task<ProfileTarget>> _find;

    /// <summary>Latest numbers. The list shows them a moment later while one of its rows is held down.</summary>
    private ColumnSummary[] _latest = [];

    /// <summary>Rows to describe, or null before they are known.</summary>
    private ProfileTarget? _target;

    /// <summary>Details of the selected column, or null before the first one.</summary>
    private ProfileDetails? _details;

    /// <summary>Whether a narrow window shows the details instead of the list.</summary>
    private bool _isOpen;

    /// <summary>Whether the user has asked for the numbers of all rows of a query.</summary>
    private bool _isWhole;

    /// <summary>Whether the rows have changed while all of them were being read, so that they are read once more.</summary>
    private bool _isOutdated;

    /// <summary>Initializes a new instance of the <see cref="ProfileView"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="find">Finds the rows to describe.</param>
    private ProfileView(AppShell shell, Func<CancellationToken, Task<ProfileTarget>> find)
    {
        _shell = shell;
        _find = find;
        _columns = EntryList<ColumnSummary>.Create(_list, static column => column.Name, ShowDetails, OnFilled);
        _work = WorkLine.Create(this, FocusContent);
        _back = Build.Action("All columns", "Return to the list (Esc)", () => Open(false));
        _all = Build.Action("Use all rows", "Calculate the numbers for every row inside the source", () => _ = CompleteAsync());
        _refresh = Build.Action("Refresh", "Read the rows again", () => _ = StartAsync());
    }

    /// <summary>Gets the described columns.</summary>
    internal IReadOnlyList<ColumnSummary> Columns => _columns.Entries;

    /// <summary>Gets the list of columns.</summary>
    internal ListBox List => _list;

    /// <summary>Gets the details of the selected column.</summary>
    internal ProfileDetails? Details => _details;

    /// <summary>Gets the sentence about the rows that were read.</summary>
    internal string Scope => _scope.Text ?? string.Empty;

    /// <summary>Gets a value indicating whether rows are being read.</summary>
    internal bool IsBusy => _work.IsBusy;

    /// <summary>Gets the areas visited by F6.</summary>
    internal IReadOnlyList<Control> Areas => [_list, _side];

    /// <inheritdoc/>
    public void Dispose()
    {
        _isOutdated = false;
        _work.Dispose();
    }

    /// <summary>Creates the view.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="find">Finds the rows to describe.</param>
    /// <param name="canRefresh">Whether the rows can change.</param>
    /// <returns>The view, which starts to read the rows.</returns>
    internal static ProfileView Create(AppShell shell, Func<CancellationToken, Task<ProfileTarget>> find, bool canRefresh)
    {
        var view = new ProfileView(shell, find);
        view._refresh.IsVisible = canRefresh;
        view.Arrange();
        _ = view.StartAsync();
        return view;
    }

    /// <summary>Describes the rows of a repeated query. The chosen column and the keyboard stay, and all rows are described again when the user has asked for them.</summary>
    /// <param name="target">Rows to describe.</param>
    internal void Update(ProfileTarget target)
    {
        _find = _ => Task.FromResult(target);
        _isWhole &= target.Query == _target?.Query;
        _target = _isWhole ? target : _target;
        if (_isWhole && _work.IsBusy)
        {
            // Reading all rows can take longer than the time until the next change, and would never end if it started again each time.
            _isOutdated = true;
            return;
        }

        _ = RepeatAsync();
    }

    /// <summary>Moves the keyboard to the selected or the first column.</summary>
    internal void FocusList()
    {
        if (_list.ContainerFromIndex(Math.Max(0, _list.SelectedIndex)) is not { } row || !row.Focus(NavigationMethod.Tab))
        {
            _ = _list.Focus();
        }
    }

    /// <summary>Handles a shortcut that the focused control did not use.</summary>
    /// <param name="key">Pressed key.</param>
    /// <returns>Whether the view used the key.</returns>
    internal bool HandleKey(Key key)
    {
        if (key is not Key.Escape)
        {
            return false;
        }

        if (_work.Cancel())
        {
            return true;
        }

        var wasOpen = _isOpen && _back.IsVisible;
        if (wasOpen)
        {
            Open(false);
        }

        return wasOpen;
    }

    /// <summary>Calculates the numbers for every row.</summary>
    /// <returns>A task that completes when the numbers are visible.</returns>
    internal Task CompleteAsync()
    {
        _isWhole = true;
        return RunAsync(CompleteAsync);
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Only the page of a table passes on the keys that nobody used. The page of a query does not.
        e.Handled = e.Handled || (e.KeyModifiers is KeyModifiers.None && HandleKey(e.Key));
    }

    /// <summary>Creates the content.</summary>
    private void Arrange()
    {
        _list.ItemTemplate = new FuncDataTemplate<ColumnSummary>(static (column, _) => column is null ? new Panel() : ProfileRow.Create(column));
        _list.DoubleTapped += (_, _) => Open(true);
        _list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        _list.ContainerPrepared += (_, e) =>
        {
            if (e.Index < Columns.Count)
            {
                AutomationProperties.SetName(e.Container, ProfileText.Accessible(Columns[e.Index]));
            }
        };
        AutomationProperties.SetName(_list, "Columns");
        AutomationProperties.SetName(_side, "Column details");
        _all.IsVisible = false;
        _back.IsVisible = false;
        var bar = new DockPanel { Margin = new(Space, Build.Gap), HorizontalSpacing = Space };
        bar.Children.Add(Build.Docked(Build.Row(_all, _refresh), Dock.Right));
        bar.Children.Add(Build.Docked(_back, Dock.Left));
        bar.Children.Add(_scope);
        _work.Margin = new(Space, 0, Space, Build.Gap);
        var side = Build.Paint(new Border { Child = _side, BorderThickness = new(1, 0, 0, 0) }, Border.BorderBrushProperty, Palette.Line);
        _body.Children.Add(Build.Placed(_list, 0, 0));
        _body.Children.Add(Build.Placed(side, 0, 1));
        Children.Add(Build.Docked(bar, Dock.Top));
        Children.Add(Build.Docked(_work, Dock.Bottom));
        Children.Add(_body);
        SizeChanged += (_, _) => Fit();
        Fit();
    }

    /// <summary>Opens the selected column before the list uses the key.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Pressed key.</param>
    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter || e.KeyModifiers is not KeyModifiers.None)
        {
            return;
        }

        Open(true);
        e.Handled = true;
    }

    /// <summary>Shows the details beside the list, or instead of it in a narrow window.</summary>
    private void Fit()
    {
        var isWide = Bounds.Width >= WideWidth;
        var side = _body.Children[^1];
        _list.IsVisible = isWide || !_isOpen;
        side.IsVisible = isWide || _isOpen;
        _back.IsVisible = !isWide && _isOpen;
        Grid.SetColumn(side, isWide ? 1 : 0);
        Grid.SetColumnSpan(side, isWide ? 1 : _body.ColumnDefinitions.Count);
        Grid.SetColumnSpan(_list, isWide ? 1 : _body.ColumnDefinitions.Count);
    }

    /// <summary>Opens or closes the details in a narrow window.</summary>
    /// <param name="isOpen">Whether to show the details.</param>
    private void Open(bool isOpen)
    {
        _isOpen = isOpen && _details is not null;
        Fit();
        FocusContent();
    }

    /// <summary>Moves the keyboard to the details that cover the list, or to the list.</summary>
    private void FocusContent()
    {
        UpdateLayout();
        if (_isOpen)
        {
            _ = FocusFinder.First(_side)?.Focus(NavigationMethod.Tab);
            return;
        }

        FocusList();
    }

    /// <summary>Shows what was read about the chosen column, or about the first one when none is chosen or the chosen one does not exist any more.</summary>
    private void OnFilled()
    {
        if (_columns.Chosen is null)
        {
            _columns.Select(Columns.Count == 0 ? -1 : 0);
        }

        ShowDetails();
    }

    /// <summary>Displays the selected column.</summary>
    private void ShowDetails()
    {
        if (_columns.Chosen is not { } column || _target is not { } target)
        {
            return;
        }

        if (_details is null)
        {
            _details = new(target, OpenQuery, ShowRows, FocusContent) { Complete = entry => _ = ReadAsync(entry) };
            _side.Content = _details;
        }

        _details.Show(target, column);
    }

    /// <summary>Shows the rows with a value: filtered on the page of a table, otherwise with a query.</summary>
    /// <param name="column">Column.</param>
    /// <param name="value">Value, or null for rows without one.</param>
    private void ShowRows(ColumnSummary column, object? value)
    {
        if (_target is not { } target)
        {
            return;
        }

        if (target.Table is { } table && table.Column(column.Name) is { } model && _shell.OpenTable(target.Session, table.Item, SectionIds.Data)?.Current is DataSection section)
        {
            section.ShowOnly([FilterParser.FromValue(model, ColumnFormats.For((target.Session as ProviderSession)?.Provider, model.Type), value)]);
            return;
        }

        OpenQuery(target.RowsWithSql(column.Name, value), column.Name);
    }

    /// <summary>Opens and runs a query.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="title">Tab text.</param>
    private void OpenQuery(string sql, string title)
    {
        if (_target is not { } target)
        {
            return;
        }

        _shell.OpenEditor?.Invoke(target.Session, sql, title);
        (_shell.Pages.Current as QueryPage)?.Query.Run();
    }

    /// <summary>Runs a calculation that the user has asked for. Rows that have changed meanwhile are described afterwards.</summary>
    /// <param name="work">Calculation.</param>
    /// <returns>A task that completes when the numbers are visible.</returns>
    private async Task RunAsync(Func<IProgress<WorkProgress>, CancellationToken, Task> work)
    {
        await _work.RunAsync(work);
        if (_isOutdated && !_work.IsBusy)
        {
            await RepeatAsync();
        }
    }

    /// <summary>Describes changed rows as the present ones.</summary>
    /// <returns>A task that completes when the numbers are visible.</returns>
    private Task RepeatAsync()
    {
        _isOutdated = false;
        return _isWhole ? CompleteAsync() : StartAsync();
    }

    /// <summary>Reads a part of the rows, and all of them when there are not too many.</summary>
    /// <returns>A task that completes when the numbers are visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task StartAsync() => _work.RunAsync(async (progress, token) =>
    {
        _all.IsVisible = false;
        var find = _find;
        var target = await Task.Run(() => find(token), token);
        var sample = await Task.Run(() => ProfileReader.ReadSampleAsync(target, token), token);
        _target = target;
        Show(sample);
        var received = sample.Length == 0 ? 0 : sample[0].Rows;
        var isPart = target.IsPart ?? (received >= ProfileReader.SampleRows);
        _scope.Text = isPart ? $"First look at {StatusText.Rows(received)}" : ProfileText.All(received);
        _work.Text = Limit(target);
        _all.IsVisible = isPart && target.CanRepeat;
        if (!isPart || target.IsPart is not null)
        {
            return;
        }

        progress.Report(new("counting the rows"));
        var total = await Task.Run(() => ProfileReader.CountAsync(target, token), token);
        _scope.Text = $"First look at {received:N0} of {StatusText.Rows(total)}";
        if (total <= AutomaticRows)
        {
            await CompleteAsync(progress, token);
            return;
        }

        _work.Text = Limit(target);
    });

    /// <summary>Calculates the numbers for every row.</summary>
    /// <param name="progress">Receives the finished columns.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <returns>A task that completes when the numbers are visible.</returns>
    private async Task CompleteAsync(IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        if (_target is not { } target)
        {
            return;
        }

        progress.Report(new(null));
        var sample = _latest;

        // The same work must not start twice. The button returns after a stop or an error.
        _all.IsVisible = false;
        var isComplete = false;
        try
        {
            var complete = await Task.Run(() => ProfileReader.ReadAllAsync(target, sample, progress, cancellationToken), cancellationToken);
            isComplete = true;
            Show(complete);
            _scope.Text = ProfileText.All(complete.Length == 0 ? 0 : complete[0].Rows);
            _work.Text = Limit(target);
        }
        finally
        {
            _all.IsVisible = !isComplete;
            _isWhole = isComplete;
        }
    }

    /// <summary>Finds a column by its displayed numbers. They can have been replaced while its button was held down.</summary>
    /// <param name="column">Displayed column.</param>
    /// <returns>Its position, or -1.</returns>
    private int Find(ColumnSummary column)
    {
        // Two columns of a query can have the same name.
        var index = Array.IndexOf(_latest, column);
        index = index < 0 && _columns.Chosen?.Name == column.Name ? _list.SelectedIndex : index;
        return index < _latest.Length && index >= 0 && _latest[index].Name == column.Name ? index : -1;
    }

    /// <summary>Reads every value of a column.</summary>
    /// <param name="column">Summary from a part of the rows.</param>
    /// <returns>A task that completes when the values are visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task ReadAsync(ColumnSummary column) => RunAsync(async (progress, token) =>
    {
        if (_target is not { } target)
        {
            return;
        }

        var index = Find(column);
        if (index < 0)
        {
            return;
        }

        // Every other calculation stops this one, so the list stays the same.
        var complete = (await Task.Run(() => ProfileReader.ReadColumnAsync(target, index, progress, token), token)).Refine(_latest[index]);
        ColumnSummary[] columns = [.. _latest];
        columns[index] = complete;
        Show(columns);
        _work.Text = Limit(target);
    });

    /// <summary>Lists the columns with other numbers.</summary>
    /// <param name="columns">Summaries.</param>
    private void Show(ColumnSummary[] columns)
    {
        _latest = columns;
        _columns.Fill(columns);
    }

    /// <summary>Tells that very wide tables are not described completely.</summary>
    /// <param name="target">Rows.</param>
    /// <returns>A sentence, or empty text.</returns>
    private string Limit(ProfileTarget target) => target.Columns.Count > _latest.Length
        ? $"Shows the first {_latest.Length:N0} of {StatusText.Count(target.Columns.Count, "column")}. A query that selects the others can describe them."
        : string.Empty;
}
