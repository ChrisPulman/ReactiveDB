// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>A single-use stream of rows stored as arrays aligned with shared column names.</summary>
/// <param name="Columns">Names populated by the first row and extended by irregular documents.</param>
/// <param name="Rows">Rows, which can be shorter than the final column count.</param>
internal sealed record ResultSet(ColumnNames Columns, IAsyncEnumerable<object?[]> Rows)
{
    /// <summary>Adapts named rows without retaining a dictionary for each of them.</summary>
    /// <param name="rows">Named rows.</param>
    /// <param name="cancellationToken">Stops enumeration.</param>
    /// <returns>The positional stream.</returns>
    internal static ResultSet FromNamed(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, CancellationToken cancellationToken)
    {
        var columns = new ColumnNames();
        return new(columns, ProjectAsync(rows, columns, cancellationToken));
    }

    /// <summary>Adapts provider records, copying each record before the reader advances.</summary>
    /// <param name="open">Starts the query with a record projector.</param>
    /// <returns>The positional stream.</returns>
    internal static ResultSet FromRecords(Func<Func<IDataRecord, object?[]>, IAsyncEnumerable<object?[]>> open)
    {
        var columns = new ColumnNames();
        var named = false;
        return new(columns, open(Copy));

        object?[] Copy(IDataRecord record)
        {
            if (!named)
            {
                named = true;
                var names = new string[record.FieldCount];
                for (var index = 0; index < names.Length; index++)
                {
                    var name = record.GetName(index);
                    names[index] = name.Length == 0 ? $"column{index + 1}" : name;
                }

                columns.Set(names);
            }

            var values = new object?[record.FieldCount];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = record.IsDBNull(index) ? null : record.GetValue(index);
            }

            return values;
        }
    }

    /// <summary>Copies named rows into positional arrays.</summary>
    /// <param name="rows">Named rows.</param>
    /// <param name="columns">Destination names.</param>
    /// <param name="cancellationToken">Stops enumeration.</param>
    /// <returns>Positional rows.</returns>
    private static async IAsyncEnumerable<object?[]> ProjectAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        ColumnNames columns,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return Copy(row, columns);
        }
    }

    /// <summary>Copies one row, checking the expected ordinal before searching.</summary>
    /// <param name="row">Named row.</param>
    /// <param name="columns">Known names.</param>
    /// <returns>Values in column order.</returns>
    private static object?[] Copy(IReadOnlyDictionary<string, object?> row, ColumnNames columns)
    {
        if (columns.Current.Length == 0)
        {
            columns.Set([.. row.Keys]);
        }

        var values = new object?[Math.Max(columns.Current.Length, row.Count)];
        var expected = 0;
        foreach (var (name, value) in row)
        {
            var names = columns.Current;
            var index = expected < names.Length && names[expected] == name ? expected : columns.FindOrAdd(name);
            if (index >= values.Length)
            {
                Array.Resize(ref values, index + 1);
            }

            values[index] = value;
            expected = index + 1;
        }

        return values;
    }
}
