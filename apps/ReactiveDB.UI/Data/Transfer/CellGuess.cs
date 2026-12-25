// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Finds the type of a worksheet column. Cells know only numbers and points in time, so the values decide.</summary>
internal static class CellGuess
{
    /// <summary>Selects whole numbers, exact numbers or approximate numbers, and dates or points in time.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="column">Column.</param>
    /// <param name="format">Form that holds all values of the sample.</param>
    /// <returns>Narrower form, or the same one.</returns>
    internal static ColumnFormat Find(IReadOnlyList<RawRow> rows, int column, ColumnFormat format)
    {
        if (format.Kind is ValueKind.Timestamp)
        {
            return HasTime(rows, column) ? format : StoredFormats.Date;
        }

        return format.Scale switch
        {
            0 when IsWhole(rows, column) => StoredFormats.Long,
            > StoredFormats.UsualDecimals => StoredFormats.Real,
            _ => format,
        };
    }

    /// <summary>Reports whether a value has a time of day.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="column">Column.</param>
    /// <returns>Whether one of them is not midnight.</returns>
    private static bool HasTime(IReadOnlyList<RawRow> rows, int column)
    {
        foreach (var row in rows)
        {
            if (column < row.Values.Length && row.Values[column] is DateTime time && TimeOnly.FromDateTime(time) != TimeOnly.MinValue)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether every number fits into eight bytes.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="column">Column.</param>
    /// <returns>Whether none is larger.</returns>
    private static bool IsWhole(IReadOnlyList<RawRow> rows, int column)
    {
        foreach (var row in rows)
        {
            if (column < row.Values.Length && row.Values[column] is decimal number && Math.Abs(number) > long.MaxValue)
            {
                return false;
            }
        }

        return true;
    }
}
