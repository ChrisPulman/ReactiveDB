// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Converts differences to the changes that make one relation equal to the other.</summary>
/// <param name="comparer">Comparison that found the differences.</param>
/// <param name="target">Table to change, prepared by its row editor.</param>
/// <param name="changesRight">Whether the target is the right relation. Otherwise it is the left one.</param>
internal sealed class DifferenceChanges(RowComparer comparer, TableModel target, bool changesRight)
{
    /// <summary>Kinds of values that have no text form that every source accepts.</summary>
    private static readonly ValueKind[] _passedKinds = [ValueKind.Nested, ValueKind.Fixed, ValueKind.Untyped, ValueKind.Converted];

    /// <summary>Converts one difference.</summary>
    /// <param name="difference">Difference.</param>
    /// <returns>The change of the target.</returns>
    internal RowChange Convert(RowDifference difference)
    {
        var (wanted, present) = changesRight ? (difference.Left, difference.Right) : (difference.Right, difference.Left);
        if (wanted is null)
        {
            return new(RowChangeKind.Delete, present, new Dictionary<string, object?>());
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (var index = 0; index < comparer.Columns.Length; index++)
        {
            var column = comparer.Columns[index];
            var model = target.Columns[changesRight ? column.Right : column.Left];
            if (model.Computed is null && (present is null || Contains(difference.Columns, index)))
            {
                values.Add(model.Name, Value(column, wanted[changesRight ? column.Left : column.Right]));
            }
        }

        return new(present is null ? RowChangeKind.Insert : RowChangeKind.Update, present, values);
    }

    /// <summary>Finds a position.</summary>
    /// <param name="columns">Positions.</param>
    /// <param name="index">Position to find.</param>
    /// <returns>Whether the list has it.</returns>
    private static bool Contains(IReadOnlyList<int> columns, int index)
    {
        foreach (var column in columns)
        {
            if (column == index)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Converts a value to the type of the target column. A value that does not fit is passed on, so that the target explains why it refuses it.</summary>
    /// <param name="column">Column.</param>
    /// <param name="value">Value of the other relation.</param>
    /// <returns>The value for the target.</returns>
    private object? Value(CompareColumn column, object? value)
    {
        var (from, to) = changesRight ? (column.LeftFormat, column.RightFormat) : (column.RightFormat, column.LeftFormat);
        var fits = value is null || from == to || value.GetType() == to.Storage || Array.IndexOf(_passedKinds, to.Kind) >= 0;
        return fits ? value : ValueParser.Parse(ValueText.For(value, from), to, null, CultureInfo.InvariantCulture).Value ?? value;
    }
}
