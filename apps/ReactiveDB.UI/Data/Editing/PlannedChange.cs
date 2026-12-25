// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>One change with its values resolved to column positions.</summary>
/// <param name="Index">Position in the submitted changes.</param>
/// <param name="Kind">Kind of change.</param>
/// <param name="Key">Key of the stored row, or an empty key for a new row.</param>
/// <param name="Original">Values as they were read, or an empty array for a new row.</param>
/// <param name="Values">Column positions with new values that differ from the original.</param>
internal sealed record PlannedChange(int Index, RowChangeKind Kind, RowKey Key, object?[] Original, (int Column, object? Value)[] Values)
{
    /// <summary>Reports whether the change sets a column.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>Whether a value is part of the change.</returns>
    internal bool Sets(int column)
    {
        foreach (var (candidate, _) in Values)
        {
            if (candidate == column)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the row after the change.</summary>
    /// <param name="count">Number of columns.</param>
    /// <returns>A new array of values. Defaults are represented by <see cref="DefaultValue"/>.</returns>
    internal object?[] After(int count)
    {
        var row = new object?[count];
        Array.Copy(Original, row, Math.Min(Original.Length, count));
        foreach (var (column, value) in Values)
        {
            row[column] = value;
        }

        return row;
    }
}
