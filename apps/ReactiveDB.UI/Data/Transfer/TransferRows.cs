// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Rows that can be moved to a file or another source, with the type of every column.</summary>
/// <param name="Name">Name of the table, query or file.</param>
/// <param name="Columns">Columns in the order of the values.</param>
/// <param name="Open">Starts reading from the first row.</param>
internal sealed record TransferRows(string Name, IReadOnlyList<TransferColumn> Columns, Func<CancellationToken, IAsyncEnumerable<object?[]>> Open)
{
    /// <summary>Gets the expected number of rows, or null when it is not known.</summary>
    internal long? Count { get; init; }

    /// <summary>Gets a value indicating whether the rows can be read more than once.</summary>
    internal bool CanRestart { get; init; } = true;

    /// <summary>Gets the definition of the table behind the rows, or null for a query.</summary>
    internal Schema.TableModel? Table { get; init; }

    /// <summary>Gets the source of the rows, or null for shown rows.</summary>
    internal IDataSession? Origin { get; init; }

    /// <summary>Gets a function that reads only the first rows, or null when reading can simply stop early.</summary>
    internal Func<int, CancellationToken, IAsyncEnumerable<object?[]>>? Head { get; init; }

    /// <summary>Gets the position of the table in a file with several tables.</summary>
    internal int Index { get; init; }

    /// <summary>Gets the number of worksheets that the rows fill.</summary>
    internal int Sheets { get; init; } = 1;

    /// <summary>Gets the names found while rows were read, which can be more than <see cref="Columns"/>, or null when every column is declared.</summary>
    internal ColumnNames? Found { get; init; }

    /// <summary>Gets the column names.</summary>
    internal string[] Names
    {
        get
        {
            var names = new string[Columns.Count];
            for (var index = 0; index < names.Length; index++)
            {
                names[index] = Columns[index].Name;
            }

            return names;
        }
    }

    /// <summary>Reads rows with one value for each column.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    /// <exception cref="RestartException">A later row has another column.</exception>
    internal async IAsyncEnumerable<object?[]> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var width = Columns.Count;
        long number = 0;
        await foreach (var row in Open(cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            number++;
            if (row.Length > width)
            {
                var names = Found?.Current ?? [];
                var name = names.Length > width ? names[width] : $"column{width + 1}";
                var format = row[width] is { } value ? StoredFormats.Of(value) : StoredFormats.Text;
                throw new RestartException($"Row {number:N0} introduces the column '{name}', which the first rows do not have. Select the columns by name.")
                {
                    Table = Index,
                    Change = rows => rows.With(width, new(name, format)),
                };
            }

            if (row.Length == width)
            {
                yield return row;
                continue;
            }

            var padded = new object?[width];
            row.CopyTo(padded, 0);
            yield return padded;
        }
    }

    /// <summary>Replaces a column, or adds one after the last.</summary>
    /// <param name="index">Position.</param>
    /// <param name="column">New column.</param>
    /// <returns>Rows with the other column.</returns>
    internal TransferRows With(int index, TransferColumn column)
    {
        var columns = new TransferColumn[Math.Max(Columns.Count, index + 1)];
        for (var position = 0; position < columns.Length; position++)
        {
            columns[position] = position == index ? column : Columns[position];
        }

        return this with { Columns = columns };
    }

    /// <summary>Keeps some columns in another order.</summary>
    /// <param name="names">Names of the columns.</param>
    /// <returns>Rows with only these columns.</returns>
    /// <exception cref="ArgumentException">A name does not exist.</exception>
    internal TransferRows Select(IReadOnlyList<string> names)
    {
        var positions = new int[names.Count];
        var columns = new TransferColumn[names.Count];
        for (var index = 0; index < positions.Length; index++)
        {
            positions[index] = Array.IndexOf(Names, names[index]);
            columns[index] = positions[index] < 0 ? throw new ArgumentException($"There is no column '{names[index]}'.", nameof(names)) : Columns[positions[index]];
        }

        return this with { Columns = columns, Open = token => Open(token).Select(row => Array.ConvertAll(positions, position => position < row.Length ? row[position] : null)) };
    }
}
