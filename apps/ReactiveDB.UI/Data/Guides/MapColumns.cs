// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Columns of a result that tell where a row is.</summary>
/// <param name="Name">Name for a choice.</param>
/// <param name="First">Column with shapes, or with the degrees north.</param>
/// <param name="Second">Column with the degrees east, or a negative number for shapes.</param>
internal sealed record MapColumns(string Name, int First, int Second)
{
    /// <summary>Rows that are checked for shapes, because some rows can be empty.</summary>
    private const int Checked = 20;

    /// <summary>Names of columns with the degrees north, before those with the degrees east.</summary>
    private static readonly (string North, string East)[] Pairs = [("latitude", "longitude"), ("lat", "lon"), ("lat", "lng"), ("lat", "long")];

    /// <inheritdoc/>
    public override string ToString() => Name;

    /// <summary>Finds the columns that a map can show.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="row">Gets a row without waiting, or null.</param>
    /// <returns>The columns, shapes first.</returns>
    internal static IReadOnlyList<MapColumns> Find(string[] names, int count, Func<int, object?[]?> row)
    {
        var result = new List<MapColumns>();
        var builder = new ShapeBuilder();
        for (var column = 0; column < names.Length; column++)
        {
            if (Has(column, count, row, value => TryRead(value, builder)))
            {
                result.Add(new(names[column], column, -1));
            }
        }

        for (var column = 0; column < names.Length; column++)
        {
            if (East(names, column) is >= 0 and var east && Has(column, count, row, CellText.IsNumeric) && Has(east, count, row, CellText.IsNumeric))
            {
                result.Add(new($"{names[column]}, {names[east]}", column, east));
            }
        }

        return result;
    }

    /// <summary>Reads the shape of a row.</summary>
    /// <param name="values">Values of the row.</param>
    /// <param name="builder">Receives the coordinates.</param>
    /// <returns>Whether the row has a shape.</returns>
    internal bool TryRead(object?[] values, ShapeBuilder builder)
    {
        builder.Clear();
        if (Second < 0)
        {
            return First < values.Length && TryRead(values[First], builder);
        }

        if (Second >= values.Length || First >= values.Length || !CellText.IsNumeric(values[First]) || !CellText.IsNumeric(values[Second]))
        {
            return false;
        }

        builder.Add(Number(values[Second]), Number(values[First]));
        builder.Close(ShapeKind.Point);
        return true;
    }

    /// <summary>Reads a shape in one of the known forms. Shapes of ReactiveDB have their own type, whose text is well-known text.</summary>
    /// <param name="value">Value.</param>
    /// <param name="builder">Receives the coordinates.</param>
    /// <returns>Whether it is a shape.</returns>
    private static bool TryRead(object? value, ShapeBuilder builder) => value switch
    {
        string text => WktReader.TryRead(text, builder),
        byte[] bytes => WkbReader.TryRead(bytes, builder),
        Blob blob => WkbReader.TryRead(blob.Bytes, builder),
        null => false,
        _ => WktReader.TryRead(CellText.Format(value), builder),
    };

    /// <summary>Reads a number of any type.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The number, or one that is not finite when it cannot be read.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Number(object? value) => double.TryParse(CellText.Format(value), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN;

    /// <summary>Reports whether the first value of a column is suitable.</summary>
    /// <param name="column">Column.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="row">Gets a row.</param>
    /// <param name="suits">Checks a value.</param>
    /// <returns>Whether the first value that is not empty suits.</returns>
    private static bool Has(int column, int count, Func<int, object?[]?> row, Func<object?, bool> suits)
    {
        for (var index = 0; index < Math.Min(count, Checked); index++)
        {
            if (row(index) is { } values && column < values.Length && values[column] is not (null or DBNull))
            {
                return suits(values[column]);
            }
        }

        return false;
    }

    /// <summary>Finds the column with the degrees east that belongs to one with the degrees north.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="column">Column that can have the degrees north.</param>
    /// <returns>The column, or a negative number.</returns>
    private static int East(string[] names, int column)
    {
        foreach (var (north, east) in Pairs)
        {
            if (!names[column].EndsWith(north, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var wanted = $"{names[column].AsSpan(0, names[column].Length - north.Length)}{east}";
            var other = Array.FindIndex(names, name => name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (other >= 0)
            {
                return other;
            }
        }

        return -1;
    }
}
