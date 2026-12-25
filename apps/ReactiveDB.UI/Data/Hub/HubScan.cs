// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>One read of a table that a query needs: its columns, and the conditions that its source can check.</summary>
internal sealed class HubScan
{
    /// <summary>Position in the received row of each column that is read.</summary>
    private readonly int[] _positions;

    /// <summary>Rows read so far.</summary>
    private long _rows;

    /// <summary>Initializes a new instance of the <see cref="HubScan"/> class.</summary>
    /// <param name="table">Table.</param>
    /// <param name="columns">Columns that the query needs.</param>
    /// <param name="filters">Conditions on columns of the source.</param>
    internal HubScan(HubTable table, IReadOnlyList<HubColumn> columns, IReadOnlyList<ColumnFilter> filters)
    {
        Table = table;
        Columns = columns;
        var origins = new ColumnModel[columns.Count];
        var used = new int[HubFunctions.Slots];
        _positions = new int[columns.Count];
        for (var index = 0; index < origins.Length; index++)
        {
            origins[index] = columns[index].Origin;
            _positions[index] = used[(int)columns[index].Slot]++;
        }

        var largest = 0;
        foreach (var count in used)
        {
            largest = Math.Max(largest, count);
        }

        Width = HubFunctions.WidthFor(largest);
        Query = new(table.Origin with { Columns = origins }, filters, []);
    }

    /// <summary>Gets the table.</summary>
    internal HubTable Table { get; }

    /// <summary>Gets the columns that are read.</summary>
    internal IReadOnlyList<HubColumn> Columns { get; }

    /// <summary>Gets the read as its source understands it.</summary>
    internal TableQuery Query { get; }

    /// <summary>Gets the number of columns of each type in a received row.</summary>
    internal int Width { get; }

    /// <summary>Gets the rows read so far.</summary>
    internal long Rows => Volatile.Read(ref _rows);

    /// <summary>Gets or sets an action that receives the number of rows read, or null.</summary>
    internal IProgress<long>? Progress { get; set; }

    /// <summary>Writes the query that reads the received rows with the names and types of the table.</summary>
    /// <param name="id">Number of this read.</param>
    /// <returns>A query without parentheses.</returns>
    internal string Sql(long id)
    {
        var columns = new string[Columns.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            var column = Columns[index];
            var source = HubFunctions.Column(column.Slot, _positions[index]);
            columns[index] = $"{column.Read(source)} AS {NativeNames.Column(column.Name)}";
        }

        return $"SELECT {string.Join(SqlList.Comma, columns)} FROM {HubFunctions.Call(Width, id)}";
    }

    /// <summary>Converts a row of the source to a received row.</summary>
    /// <param name="row">Values in the order of <see cref="Columns"/>.</param>
    /// <returns>A row with every column of the function.</returns>
    internal object?[] Convert(object?[] row)
    {
        var result = new object?[Width * HubFunctions.Slots];
        for (var index = 0; index < _positions.Length; index++)
        {
            result[((int)Columns[index].Slot * Width) + _positions[index]] = Columns[index].Convert(row[index]);
        }

        return result;
    }

    /// <summary>Counts rows that were read.</summary>
    /// <param name="rows">Additional rows.</param>
    internal void Add(int rows)
    {
        var total = Interlocked.Add(ref _rows, rows);
        Progress?.Report(total);
    }
}
