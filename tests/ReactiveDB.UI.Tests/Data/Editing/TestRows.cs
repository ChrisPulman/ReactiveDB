// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Creates and compares many rows.</summary>
internal static class TestRows
{
    /// <summary>Joins generated text.</summary>
    /// <param name="count">Number of parts.</param>
    /// <param name="separator">Text between two parts.</param>
    /// <param name="part">Creates a part from its position.</param>
    /// <returns>The joined parts.</returns>
    internal static string Generate(int count, string separator, Func<int, string> part)
    {
        var parts = new string[count];
        for (var index = 0; index < count; index++)
        {
            parts[index] = part(index);
        }

        return string.Join(separator, parts);
    }

    /// <summary>Joins one column of rows.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="column">Position of the column.</param>
    /// <returns>Values separated by commas.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Column(IReadOnlyList<object?[]?> rows, int column) => Generate(rows.Count, ",", index => Text(rows[index]?[column]));

    /// <summary>Joins the values of a row.</summary>
    /// <param name="row">Row, or null.</param>
    /// <returns>Values separated by vertical bars.</returns>
    internal static string Text(object?[]? row) => row is null ? "missing" : string.Join('|', Array.ConvertAll(row, Text));

    /// <summary>Formats a value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Its text, or NULL.</returns>
    private static string Text(object? value) => value is null ? "NULL" : CellText.Format(value);
}
