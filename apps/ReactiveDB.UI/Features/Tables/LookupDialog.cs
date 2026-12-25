// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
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

    /// <summary>Time without typing before the search starts.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(250);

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

    /// <summary>Waits until the user stops typing.</summary>
    private readonly DispatcherTimer _typing;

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
        _typing = new(SearchDelay, DispatcherPriority.Background, (_, _) => Search());
        _typing.Stop();
    }

    /// <summary>Shows the rows of the other table.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="key">Foreign key.</param>
    /// <param name="find">First search text.</param>
    /// <returns>The values for the columns of the key in order, or null when nothing was chosen.</returns>
    internal static async Task<IReadOnlyList<object?>?> ShowAsync(AppShell shell, IDataSession session, ForeignKeyModel key, string find)
    {
        var text = find.Trim();
        var (succeeded, rows) = await shell.Work.RunAsync($"Open {key.Target.Name}", token => TableRows.OpenAsync(session, key.Target, new() { Find = text }, token));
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
        _search.TextChanged += (_, _) =>
        {
            _typing.Stop();
            _typing.Start();
        };
        _search.KeyDown += (_, e) => e.Handled |= e.Key is Key.Down && _panel.Grid.Focus(NavigationMethod.Tab);
        using var opened = _panel.Grid.Opened.Subscribe(_ =>
        {
            _chosen = Read();
            _shell.Dialogs.Dismiss();
        });
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.AddRange([_search, _panel]);
        _ = await _shell.Dialogs.ShowAsync($"Choose from {_key.Target.Name}", body, "Choose", (_, _) => AcceptAsync(), new() { IsWide = true, Start = () => _ = _search.Focus() });
        _typing.Stop();
        return _chosen;
    }

    /// <summary>Takes the current row. Enter can follow the last typed letter before the search has started or found anything.</summary>
    /// <returns>Completion of the search.</returns>
    /// <exception cref="InputException">There is no current row.</exception>
    private async Task AcceptAsync()
    {
        Search();
        await _rows.Pages.ArriveAsync();
        _panel.Grid.Update();
        _chosen = Read() ?? throw new InputException(_rows.Pages.Count == 0 ? "No row contains this text." : "Select a row first.");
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
    }

    /// <summary>Reads the values of the key from the current row.</summary>
    /// <returns>The values in the order of the key, or null without a row.</returns>
    private object?[]? Read()
    {
        if (_panel.Grid.Current is not { } cell || _rows.Pages.Row(cell.Row) is not { } values)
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
