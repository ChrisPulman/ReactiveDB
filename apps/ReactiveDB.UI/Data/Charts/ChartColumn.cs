// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>What the first rows of a result tell about a column.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Index">Position in the rows.</param>
/// <param name="Kind">How its values are placed on an axis.</param>
internal sealed record ChartColumn(string Name, int Index, AxisKind Kind)
{
    /// <summary>Gets the number of different values among the examined rows.</summary>
    internal int Distinct { get; init; }

    /// <summary>Gets the number of examined rows with a value.</summary>
    internal int Filled { get; init; }

    /// <summary>Gets the largest examined number without its sign.</summary>
    internal double Magnitude { get; init; }

    /// <summary>Gets the longest step whose starts are the only examined times, such as months for the first days of months.</summary>
    internal ChartStep Rhythm { get; init; }

    /// <summary>Gets a value indicating whether each examined value is larger than the one before.</summary>
    internal bool IsRising { get; init; }

    /// <summary>Gets the length of the longest examined text.</summary>
    internal int Length { get; init; }

    /// <summary>Gets a value indicating whether the numbers only identify rows, so that adding them has no meaning.</summary>
    internal bool IsIdentifier { get; init; }

    /// <summary>Gets a value indicating whether the numbers name groups, such as years.</summary>
    internal bool IsPeriod { get; init; }

    /// <summary>Gets a value indicating whether adding the numbers has no meaning, such as temperatures and prices.</summary>
    internal bool IsLevel { get; init; }

    /// <summary>Gets a value indicating whether the examined values never repeat.</summary>
    internal bool IsUnique => Distinct == Filled && Filled > 1;

    /// <summary>Finds a column by its name.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="name">Name, or null.</param>
    /// <returns>The column, or null.</returns>
    internal static ChartColumn? Find(IReadOnlyList<ChartColumn> columns, string? name)
    {
        foreach (var column in columns)
        {
            if (column.Name == name)
            {
                return column;
            }
        }

        return null;
    }
}
