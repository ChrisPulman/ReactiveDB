// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Shows a result of a function or procedure with a summary above it.</summary>
internal sealed class RowsView : UserControl, IDisposable
{
    /// <summary>Height of the rows.</summary>
    private const double GridHeight = 280;

    /// <summary>Shows the rows.</summary>
    private readonly GridPanel _grid;

    /// <summary>Rows of the result.</summary>
    private readonly RowList _rows = new();

    /// <summary>Initializes a new instance of the <see cref="RowsView"/> class.</summary>
    /// <param name="report">Shows what happened.</param>
    private RowsView(Action<string> report)
    {
        _grid = GridPanel.Create(report);
        _grid.Height = GridHeight;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _grid.Dispose();
        _rows.Dispose();
    }

    /// <summary>Creates the view.</summary>
    /// <param name="result">Result.</param>
    /// <param name="report">Shows what happened.</param>
    /// <returns>The view.</returns>
    internal static RowsView Create(ScriptRows result, Action<string> report)
    {
        var view = new RowsView(report);
        var count = result.IsComplete ? Counts.Of(result.Rows.Length, "row") : $"The first {Counts.Of(result.Rows.Length, "row")}. Open the call in the editor to read all of them";
        var text = result.Columns.Length == 0 ? "It ran and returned no rows." : $"{count}.";
        var summary = Build.Text($"{text} {result.Message}".TrimEnd(), Palette.Muted);
        AutomationProperties.SetLiveSetting(summary, AutomationLiveSetting.Polite);
        view._rows.Replace(result.Columns, result.Rows);
        view._grid.IsVisible = result.Columns.Length != 0;
        view._grid.Grid.Show(view._rows);
        var content = new StackPanel { Spacing = Build.Gap };
        content.Children.AddRange([summary, view._grid]);
        view.Content = content;
        return view;
    }
}
