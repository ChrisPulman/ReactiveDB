// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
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

    /// <summary>Finds the rows to describe.</summary>
    private readonly Func<CancellationToken, Task<ProfileTarget>> _find;

    /// <summary>Described columns.</summary>
    private readonly AvaloniaList<ColumnSummary> _columns = [];

    /// <summary>Virtualized list of columns.</summary>
    private readonly ListBox _list = new() { BorderThickness = default, Background = Brushes.Transparent };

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

    /// <summary>Rows to describe, or null before they are known.</summary>
    private ProfileTarget? _target;

    /// <summary>Details of the selected column, or null before the first one.</summary>
    private ProfileDetails? _details;

    /// <summary>Whether a narrow window shows the details instead of the list.</summary>
    private bool _isOpen;

    /// <summary>Initializes a new instance of the <see cref="ProfileView"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="find">Finds the rows to describe.</param>
    private ProfileView(AppShell shell, Func<CancellationToken, Task<ProfileTarget>> find)
    {
        _shell = shell;
        _find = find;
        _work = WorkLine.Create(this, FocusContent);
        _back = Build.Action("All columns", "Return to the list (Esc)", () => Open(false));
        _all = Build.Action("Use all rows", "Calculate the numbers for every row inside the source", () => _ = CompleteAsync());
        _refresh = Build.Action("Refresh", "Read the rows again", () => _ = StartAsync());
    }

    /// <summary>Gets the described columns.</summary>
    internal IReadOnlyList<ColumnSummary> Columns => _columns;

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
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _work.Dispose();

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

    /// <summary>Moves the keyboard to the list.</summary>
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
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task CompleteAsync() => _work.RunAsync(CompleteAsync);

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
        _list.ItemsSource = _columns;
        _list.ItemTemplate = new FuncDataTemplate<ColumnSummary>(static (column, _) => column is null ? new Panel() : ProfileRow.Create(column));
        _list.SelectionChanged += (_, _) => ShowDetails();
        _list.DoubleTapped += (_, _) => Open(true);
        _list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        _list.ContainerPrepared += (_, e) =>
        {
            if (e.Index < _columns.Count)
            {
                AutomationProperties.SetName(e.Container, ProfileText.Accessible(_columns[e.Index]));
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

    /// <summary>Displays the selected column.</summary>
    private void ShowDetails()
    {
        if (_list.SelectedItem is not ColumnSummary column || _target is not { } target)
        {
            return;
        }

        if (_details is null)
        {
            _details = new(target, OpenQuery, ShowRows) { Complete = entry => _ = ReadAsync(entry) };
            _side.Content = _details;
        }

        _details.Show(column);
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

    /// <summary>Reads a part of the rows, and all of them when there are not too many.</summary>
    /// <returns>A task that completes when the numbers are visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task StartAsync() => _work.RunAsync(async (progress, token) =>
    {
        _all.IsVisible = false;
        _details = null;
        var target = await Task.Run(() => _find(token), token);
        _target = target;
        Replace(await Task.Run(() => ProfileReader.ReadSampleAsync(target, token), token));
        var received = _columns.Count == 0 ? 0 : _columns[0].Rows;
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
        ColumnSummary[] sample = [.. _columns];

        // The same work must not start twice. The button returns after a stop or an error.
        _all.IsVisible = false;
        var isComplete = false;
        try
        {
            var complete = await Task.Run(() => ProfileReader.ReadAllAsync(target, sample, progress, cancellationToken), cancellationToken);
            isComplete = true;
            Replace(complete);
            _scope.Text = ProfileText.All(complete.Length == 0 ? 0 : complete[0].Rows);
            _work.Text = Limit(target);
        }
        finally
        {
            _all.IsVisible = !isComplete;
        }
    }

    /// <summary>Reads every value of a column.</summary>
    /// <param name="column">Summary from a part of the rows.</param>
    /// <returns>A task that completes when the values are visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task ReadAsync(ColumnSummary column) => _work.RunAsync(async (progress, token) =>
    {
        if (_target is not { } target)
        {
            return;
        }

        var index = _columns.IndexOf(column);
        if (index < 0)
        {
            return;
        }

        // Every other calculation stops this one, so the list stays the same. Another column can be selected in the meantime.
        var complete = (await Task.Run(() => ProfileReader.ReadColumnAsync(target, index, progress, token), token)).Refine(column);
        var selected = _list.SelectedIndex;
        _columns[index] = complete;
        _list.SelectedIndex = selected;

        _work.Text = Limit(target);
    });

    /// <summary>Replaces the columns and keeps the selected one.</summary>
    /// <param name="columns">Summaries.</param>
    private void Replace(ColumnSummary[] columns)
    {
        var selected = Math.Max(0, _list.SelectedIndex);
        _columns.Clear();
        _columns.AddRange(columns);
        _list.SelectedIndex = columns.Length == 0 ? -1 : Math.Min(selected, columns.Length - 1);
    }

    /// <summary>Tells that very wide tables are not described completely.</summary>
    /// <param name="target">Rows.</param>
    /// <returns>A sentence, or empty text.</returns>
    private string Limit(ProfileTarget target) => target.Columns.Count > _columns.Count
        ? $"Shows the first {_columns.Count:N0} of {StatusText.Count(target.Columns.Count, "column")}. A query that selects the others can describe them."
        : string.Empty;
}
