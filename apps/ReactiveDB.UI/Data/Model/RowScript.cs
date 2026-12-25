// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes the rows of a table as INSERT statements.</summary>
/// <param name="target">Dialect of the script.</param>
/// <param name="write">Receives the text.</param>
internal sealed class RowScript(ISqlDialect target, Func<string, Task> write)
{
    /// <summary>Most rows of one statement, which every source accepts.</summary>
    private const int GroupRows = 500;

    /// <summary>Characters of one statement, so that it fits into the packets of a server.</summary>
    private const int GroupLength = 256 * 1024;

    /// <summary>Rows between two reports.</summary>
    private const int ReportRows = 1000;

    /// <summary>Lists the columns that a statement can fill.</summary>
    /// <param name="table">Definition in the dialect of the script.</param>
    /// <returns>Positions of the columns.</returns>
    internal static List<int> Columns(TableModel table)
    {
        var columns = new List<int>(table.Columns.Count);
        for (var index = 0; index < table.Columns.Count; index++)
        {
            if (table.Columns[index].Computed is null)
            {
                columns.Add(index);
            }
        }

        return columns;
    }

    /// <summary>Writes rows.</summary>
    /// <param name="table">Definition in the dialect of the script.</param>
    /// <param name="rows">Rows in the column order of the definition.</param>
    /// <param name="limit">Most rows, or null for all.</param>
    /// <param name="accepts">Decides whether a row is written, or null for every row.</param>
    /// <param name="progress">Receives the number of written rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Number of written rows, and whether there are more.</returns>
    internal async Task<(long Count, bool HasMore)> WriteAsync(
        TableModel table,
        IAsyncEnumerable<object?[]> rows,
        long? limit,
        Func<object?[], bool>? accepts,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        var columns = Columns(table);
        var families = SqlList.Map(table.Columns, column => ColumnTypes.ShapeOf(target, column.Type).Family);
        var start = $"INSERT INTO {target.Relation(table.Item)} ({string.Join(", ", columns.ConvertAll(index => target.Declared(table.Columns[index].Name)))}) VALUES";
        var text = new StringBuilder();
        long count = 0;
        var hasSkipped = false;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (count == limit)
            {
                await FlushAsync(text).ConfigureAwait(false);
                return (count, true);
            }

            if (accepts?.Invoke(row) is false)
            {
                hasSkipped = true;
                continue;
            }

            _ = text.Length == 0 ? text.Append(start) : text.Append(',');
            Append(text, table, families, columns, row);
            count++;
            if (count % ReportRows == 0)
            {
                progress.Report(count);
            }

            if (count % GroupRows == 0 || text.Length > GroupLength)
            {
                await FlushAsync(text).ConfigureAwait(false);
            }
        }

        await FlushAsync(text).ConfigureAwait(false);
        return (count, hasSkipped);
    }

    /// <summary>Converts a value for the type that a column has in the script. Some sources store true and false as numbers, and lists, binary values and others can become text.</summary>
    /// <param name="value">Value.</param>
    /// <param name="family">Meaning of the column type.</param>
    /// <returns>The value for the target.</returns>
    private static object? Adapt(object? value, TypeFamily family) => family switch
    {
        TypeFamily.Boolean when value is long or int or short or sbyte or byte => Convert.ToInt64(value, CultureInfo.InvariantCulture) != 0,
        TypeFamily.Text when value is not (null or string) => CellText.Format(value),
        _ => value,
    };

    /// <summary>Writes one row.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="table">Definition in the dialect of the script.</param>
    /// <param name="families">Meaning of each column type.</param>
    /// <param name="columns">Positions of the written columns.</param>
    /// <param name="row">Values.</param>
    private void Append(StringBuilder text, TableModel table, TypeFamily[] families, List<int> columns, object?[] row)
    {
        _ = text.Append("\n    (");
        for (var position = 0; position < columns.Count; position++)
        {
            var index = columns[position];
            var value = index < row.Length ? row[index] : null;
            _ = text.Append(position == 0 ? string.Empty : ", ").Append(target.Literal(Adapt(value, families[index]), table.Columns[index].Type));
        }

        _ = text.Append(')');
    }

    /// <summary>Writes a complete statement.</summary>
    /// <param name="text">Statement without its end. It is empty afterwards.</param>
    /// <returns>Completion of the write.</returns>
    private async Task FlushAsync(StringBuilder text)
    {
        if (text.Length == 0)
        {
            return;
        }

        await write(text.Append(";\n").ToString()).ConfigureAwait(false);
        _ = text.Clear();
    }
}
