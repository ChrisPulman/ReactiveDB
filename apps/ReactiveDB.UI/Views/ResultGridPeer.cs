// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Describes a grid to screen readers. The value is the current cell, so moving through the grid reads each cell.</summary>
/// <param name="owner">Grid.</param>
internal sealed class ResultGridPeer(ResultGrid owner) : ControlAutomationPeer(owner), IValueProvider
{
    /// <summary>Gets a value indicating whether cells can be changed.</summary>
    public bool IsReadOnly => !owner.IsEditable;

    /// <summary>Gets the column name, value and row of the current cell.</summary>
    public string Value => owner is { Current: { } cell, Source: { } source } && cell.Row < source.Count && cell.Column < source.Columns.Current.Length
        ? $"{source.Columns.Current[cell.Column]}: {CellValue(source.Row(cell.Row), cell.Column)}, row {(cell.Row + 1).ToString("N0", CultureInfo.CurrentCulture)}"
        : "No rows";

    /// <summary>Starts an edit with the text.</summary>
    /// <param name="value">New text.</param>
    public void SetValue(string? value)
    {
        if (owner is { IsEditable: true, Current: { } cell })
        {
            owner.EditRequested.OnNext(new(cell.Row, cell.Column, value ?? string.Empty));
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.DataGrid;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override string GetClassNameCore() => nameof(ResultGrid);

    /// <inheritdoc/>
    protected override string GetNameCore()
    {
        var name = base.GetNameCore();
        var rows = StatusText.Rows(owner.Source?.Count ?? 0);
        var columns = StatusText.Count(owner.Columns.Count, "column");
        return $"{(string.IsNullOrEmpty(name) ? "Results" : name)}, {rows}, {columns}";
    }

    /// <summary>Describes a value.</summary>
    /// <param name="row">Row, or null while it is loading.</param>
    /// <param name="column">Column of the result.</param>
    /// <returns>Readable text.</returns>
    private string CellValue(object?[]? row, int column)
    {
        if (row is null)
        {
            return "loading";
        }

        return column < row.Length && row[column] is { } value ? owner.Moments.Preview(column, value) : "null";
    }
}
