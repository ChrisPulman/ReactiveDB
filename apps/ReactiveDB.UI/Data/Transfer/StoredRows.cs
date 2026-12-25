// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Converts rows to the exact types of a file with a schema.</summary>
internal static class StoredRows
{
    /// <summary>Selects how each column is stored.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="unsupported">Kinds that the format lacks, which become text.</param>
    /// <returns>Forms in column order.</returns>
    /// <exception cref="InvalidOperationException">The rows have no columns.</exception>
    internal static ColumnFormat[] Formats(TransferRows rows, ExportOptions options, params ReadOnlySpan<ValueKind> unsupported)
    {
        if (rows.Columns.Count == 0)
        {
            throw new InvalidOperationException($"'{rows.Name}' has no columns, so the file would have no schema. Export CSV or JSON instead.");
        }

        var formats = new ColumnFormat[rows.Columns.Count];
        for (var index = 0; index < formats.Length; index++)
        {
            var format = StoredFormats.For(rows.Columns[index].Format);
            format = format.Kind is ValueKind.Number && !options.KeepsNumbers ? StoredFormats.Real : format;
            formats[index] = unsupported.Contains(format.Kind) ? StoredFormats.Text : format;
        }

        return formats;
    }

    /// <summary>Converts every value.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="formats">Forms in column order.</param>
    /// <param name="encode">Creates the value that the writer expects from a converted value.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows. The array is reused for the next row when nothing keeps it.</returns>
    internal static async IAsyncEnumerable<object?[]> ReadAsync(
        TransferRows rows,
        ColumnFormat[] formats,
        Func<object, ColumnFormat, object> encode,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long number = 0;
        await foreach (var row in rows.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            number++;
            var values = new object?[formats.Length];
            for (var index = 0; index < values.Length; index++)
            {
                if (row[index] is not { } value)
                {
                    continue;
                }

                var converted = ValueCast.To(value, formats[index], CultureInfo.InvariantCulture);
                if (!converted.IsValid || (converted.Value is null && RowShape.Normalize(value) is string))
                {
                    throw Misfit(rows, index, value, number);
                }

                values[index] = converted.Value is { } known ? encode(known, formats[index]) : null;
            }

            yield return values;
        }
    }

    /// <summary>Converts every value and names the columns.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="formats">Forms in column order.</param>
    /// <param name="encode">Creates the value that the writer expects from a converted value.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Values by column name.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> NamedAsync(
        TransferRows rows,
        ColumnFormat[] formats,
        Func<object, ColumnFormat, object> encode,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var names = rows.Names;
        var positions = new Dictionary<string, int>(names.Length, StringComparer.Ordinal);
        for (var index = 0; index < names.Length; index++)
        {
            positions.Add(names[index], index);
        }

        await foreach (var row in ReadAsync(rows, formats, encode, cancellationToken).ConfigureAwait(false))
        {
            yield return new NamedRow(names, positions, row);
        }
    }

    /// <summary>Explains a value that does not fit and selects a wider form for its column.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="index">Position of the column.</param>
    /// <param name="value">Value.</param>
    /// <param name="number">Number of the row.</param>
    /// <returns>The error.</returns>
    private static RestartException Misfit(TransferRows rows, int index, object value, long number)
    {
        var column = rows.Columns[index];
        var stored = StoredFormats.For(column.Format);
        var wider = StoredFormats.Widen(stored, StoredFormats.Of(value));
        return new($"Row {number:N0}, column '{column.Name}': '{CellText.Preview(value)}' does not fit the type of the first rows.")
        {
            Table = rows.Index,
            Change = known => known.With(index, column with { Format = wider == stored ? StoredFormats.Text : wider }),
        };
    }
}
