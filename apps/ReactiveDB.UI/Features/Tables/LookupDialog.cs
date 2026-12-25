// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Chooses the row to which a foreign key refers from a list that can be searched, however long it is.</summary>
internal sealed class LookupDialog
{
    /// <summary>Height of the rows.</summary>
    private const double GridHeight = 280;

    /// <summary>Application that shows the dialog.</summary>
    private readonly AppShell _shell;

    /// <summary>Foreign key whose values are chosen.</summary>
    private readonly ForeignKeyModel _key;

    /// <summary>Rows of the other table.</summary>
    private readonly TableRows _rows;

    /// <summary>Grid that shows them.</summary>
    private readonly GridPanel _panel;

    /// <summary>Search text.</summary>
    private readonly TextBox _search = new() { PlaceholderText = "Find in all columns" };

    /// <summary>Keeps the row that the user chose while other rows arrive.</summary>
    private readonly RowFollower _follower;

    /// <summary>Waits until the user stops typing.</summary>
    private readonly TypedSearch _typing;

    /// <summary>Text of the latest search.</summary>
    private string _found;

    /// <summary>Chosen values, or null.</summary>
    private IReadOnlyList<object?>? _chosen;

    /// <summary>Initializes a new instance of the <see cref="LookupDialog"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="key">Foreign key.</param>
    /// <param name="rows">Rows of the other table.</param>
    /// <param name="panel">Grid.</param>
    /// <param name="find">First search text.</param>
    private LookupDialog(AppShell shell, ForeignKeyModel key, TableRows rows, GridPanel panel, string find)
    {
        _shell = shell;
        _key = key;
        _rows = rows;
        _panel = panel;
        _found = find;
        _search.Text = find;
        _follower = new(panel.Grid, static (_, _) => { }, static () => { }, shell.Work.Report) { KeepsPlace = false };
        _typing = new(panel.Grid, _ => Search());
    }

    /// <summary>Gets the values of the current row, or null while there is none or it is still being read.</summary>
    private object?[]? Row => _panel.Grid.Current is { } cell ? _rows.Pages.Row(cell.Row) : null;

    /// <summary>Shows the rows of the other table.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="key">Foreign key.</param>
    /// <param name="find">First search text.</param>
    /// <returns>The values for the columns of the key in order, or null when nothing was chosen.</returns>
    internal static async Task<IReadOnlyList<object?>?> ShowAsync(AppShell shell, IDataSession session, ForeignKeyModel key, string find)
    {
        var text = find.Trim();
        var (succeeded, rows) = await shell.Work.RunAsync($"Open {key.Target.Name}", token => TableRows.OpenAsync(session, key.Target, new() { Find = text }, token, RowFollower.ApplyAsync));
        if (!succeeded || rows is null)
        {
            return null;
        }

        await using (rows)
        {
            using var panel = GridPanel.Create(shell.Work.Report);
            return await new LookupDialog(shell, key, rows, panel, text).ChooseAsync();
        }
    }

    /// <summary>Runs the dialog.</summary>
    /// <returns>The chosen values, or null.</returns>
    private async Task<IReadOnlyList<object?>?> ChooseAsync()
    {
        AutomationProperties.SetName(_search, $"Find in {_key.Target.Name}");
        AutomationProperties.SetName(_panel.Grid, $"Rows of {_key.Target.Name}");
        _panel.Height = GridHeight;
        _panel.Grid.Show(_rows.Pages);
        _search.TextChanged += (_, _) => _typing.Restart();
        _search.KeyDown += (_, e) => e.Handled |= e.Key is Key.Down && _panel.Grid.Focus(NavigationMethod.Tab);

        using var selected = _panel.Grid.Selected.Subscribe(_ => Follow());
        _panel.Grid.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, true);
        using var closing = new CancellationTokenSource();
        var token = closing.Token;
        using var opened = _panel.Grid.Opened.Subscribe(_ => OpenAsync(token).Watch());
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.AddRange([_search, _panel]);
        _ = await _shell.Dialogs.ShowAsync($"Choose from {_key.Target.Name}", body, "Choose", (_, token) => AcceptAsync(token), new() { IsWide = true, Start = () => _ = _search.Focus() });
        _typing.Stop();
        await closing.CancelAsync();
        return _chosen;
    }

    /// <summary>Keeps the selection at its row when other rows arrived.</summary>
    private void Follow()
    {
        if (_follower.IsMoving)
        {
            return;
        }

        _follower.Follow(_rows, false);
    }

    /// <summary>
    /// Remembers that the user chose the row below the pointer. The grid does not tell it when the row was selected before.
    /// A search for text that was typed just before does not start any more, because it would take the row away.
    /// </summary>
    /// <param name="sender">Grid.</param>
    /// <param name="e">Pointer details.</param>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_panel.Grid.HasRowAt(e.GetPosition(_panel.Grid)))
        {
            return;
        }

        _typing.Stop();
        _follower.Choose();
    }

    /// <summary>Takes the row that was opened with a double click or the Enter key, and closes the dialog.</summary>
    /// <param name="cancellationToken">Ends with the dialog.</param>
    /// <returns>Completion of the choice.</returns>
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        try
        {
            await AcceptAsync(cancellationToken);
            _shell.Dialogs.Dismiss();
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            _shell.Work.Report(error);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // The dialog was closed meanwhile, so nobody waits for the row.
            return;
        }
    }

    /// <summary>
    /// Takes the row that the user chose after the latest search, or the first one that the search finds. Enter can follow the last typed letter before the search has started,
    /// and the current row can still be on its way.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting for the row.</param>
    /// <returns>Completion of the search.</returns>
    /// <exception cref="InputException">There is no current row.</exception>
    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        if (_typing.IsWaiting)
        {
            Search();
        }

        Follow();
        if (!_follower.IsChosen || Row is null)
        {
            await _rows.Pages.ArriveAsync();
            cancellationToken.ThrowIfCancellationRequested();
            _panel.Grid.Update();
            Follow();
        }

        var row = Row;
        if (row is null && _panel.Grid.Current is { } cell)
        {
            // A server can have another row at this place by now.
            row = await _rows.Pages.RowAsync(cell.Row, cancellationToken);
            row = row is null || !_follower.IsOther(_rows.KeyOf(row)) ? row : throw new InputException(EditBuffer.Loading);
        }

        _chosen = KeyOf(row) ?? throw new InputException(_rows.Pages.Count == 0 ? "No row contains this text." : ResultGrid.NothingSelected);
    }

    /// <summary>Shows the rows that contain the typed text.</summary>
    private void Search()
    {
        _typing.Stop();
        var text = _search.Text?.Trim() ?? string.Empty;
        if (text == _found)
        {
            return;
        }

        _found = text;
        _rows.Pages.Show(new TableArrangement { Find = text }.Query(_rows.Table));
        _panel.Grid.GoTo(0);
        _follower.Restart(_rows);
    }

    /// <summary>Reads the values of the key from a row.</summary>
    /// <param name="values">Values of the row, or null without one.</param>
    /// <returns>The values in the order of the key, or null without a row.</returns>
    private object?[]? KeyOf(object?[]? values)
    {
        if (values is null)
        {
            return null;
        }

        var result = new object?[_key.TargetColumns.Count];
        for (var index = 0; index < result.Length; index++)
        {
            var column = _rows.IndexOf(_key.TargetColumns[index]);
            result[index] = column < 0 ? null : values[column];
        }

        return result;
    }
}
