// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Rows that an import reads, with a sample of the first ones.</summary>
/// <param name="Name">Name of the file, sheet or table.</param>
/// <param name="Columns">Column names with the forms of the sampled values.</param>
/// <param name="Sample">First rows.</param>
/// <param name="Read">Reads all rows again from the start and reports the position.</param>
internal sealed record RawRows(
    string Name,
    IReadOnlyList<TransferColumn> Columns,
    IReadOnlyList<RawRow> Sample,
    Func<ReadPosition, CancellationToken, IAsyncEnumerable<RawRow>> Read)
{
    /// <summary>Most rows of a sample.</summary>
    internal const int SampleRows = 1000;

    /// <summary>Values that are examined to find the types of all columns.</summary>
    private const int GuessedValues = 200_000;

    /// <summary>Rows that are examined at least, however many columns they have.</summary>
    private const int GuessedRows = 100;

    /// <summary>Gets the expected number of rows, or null when it is not known.</summary>
    internal long? Count { get; init; }

    /// <summary>Gets the definition of the table behind the rows, or null.</summary>
    internal TableModel? Table { get; init; }

    /// <summary>Gets the source of the table, or null.</summary>
    internal IDataSession? Origin { get; init; }

    /// <summary>Gets the size of the files, or zero when it is not known.</summary>
    internal long Bytes { get; init; }

    /// <summary>Gets a value indicating whether every value is text, so types are guessed and depend on the way dates and numbers are written.</summary>
    internal bool IsText { get; init; }

    /// <summary>Gets the character between the fields of a text file, or null for another source.</summary>
    internal char? Delimiter { get; init; }

    /// <summary>Gets a value indicating whether the format has no dates of its own, so that text in the form of ISO 8601 is read as a date.</summary>
    internal bool HasTextDates { get; init; }

    /// <summary>Gets a value indicating whether the values are cells of a worksheet, which has one type for all numbers and one for all dates.</summary>
    internal bool IsWorkbook { get; init; }

    /// <summary>Numbers the rows of a typed source.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows with their sample.</returns>
    internal static async Task<RawRows> FromAsync(TransferRows rows, CancellationToken cancellationToken)
    {
        // A server would send the whole table when only the beginning is read, so it is asked for the first rows alone.
        var head = rows.Head is { } first ? rows with { Open = token => first(SampleRows, token) } : rows;
        var sample = new List<RawRow>();
        await foreach (var row in NumberAsync(head, cancellationToken).ConfigureAwait(false))
        {
            sample.Add(row);
            if (sample.Count == SampleRows)
            {
                break;
            }
        }

        return Create(rows, sample);
    }

    /// <summary>Uses the rows of a typed source with a sample that was read before.</summary>
    /// <param name="rows">Typed rows.</param>
    /// <param name="sample">First rows, which can be empty.</param>
    /// <returns>Rows for an import.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static RawRows Create(TransferRows rows, IReadOnlyList<RawRow> sample) =>
        new(rows.Name, rows.Columns, sample, (_, token) => NumberAsync(rows, token)) { Count = rows.Count, Table = rows.Table, Origin = rows.Origin };

    /// <summary>Reads several sources as one. Columns are matched by name.</summary>
    /// <param name="name">Name of the result.</param>
    /// <param name="parts">Sources.</param>
    /// <returns>Combined rows.</returns>
    internal static RawRows Combine(string name, IReadOnlyList<RawRows> parts)
    {
        var columns = new OrderedDictionary<string, TransferColumn>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        long? count = 0;
        foreach (var part in parts)
        {
            bytes += part.Bytes;
            count += part.Count;
            foreach (var column in part.Columns)
            {
                columns[column.Name] = columns.TryGetValue(column.Name, out var known) ? known with { Format = StoredFormats.Widen(known.Format, column.Format) } : column;
            }
        }

        var maps = new int[parts.Count][];
        var sample = new List<RawRow>();
        for (var index = 0; index < maps.Length; index++)
        {
            maps[index] = Array.ConvertAll([.. parts[index].Columns], column => columns.IndexOf(column.Name));
            foreach (var row in parts[index].Sample)
            {
                if (sample.Count < SampleRows)
                {
                    sample.Add(Move(row, maps[index], columns.Count, sample.Count + 1));
                }
            }
        }

        return new(name, [.. columns.Values], sample, ReadAsync)
        {
            Count = count,
            Bytes = bytes,
            IsText = Array.TrueForAll([.. parts], static part => part.IsText),
            Delimiter = parts is [var start, ..] ? start.Delimiter : null,
            HasTextDates = Array.TrueForAll([.. parts], static part => part.HasTextDates),
            IsWorkbook = Array.TrueForAll([.. parts], static part => part.IsWorkbook),
        };

        async IAsyncEnumerable<RawRow> ReadAsync(ReadPosition position, [EnumeratorCancellation] CancellationToken token)
        {
            long number = 0;
            for (var index = 0; index < maps.Length; index++)
            {
                await foreach (var row in parts[index].Read(position, token).ConfigureAwait(false))
                {
                    number++;
                    yield return Move(row, maps[index], columns.Count, number);
                }
            }
        }
    }

    /// <summary>Selects the forms of the columns.</summary>
    /// <param name="culture">How dates and numbers are written.</param>
    /// <returns>Forms in column order.</returns>
    internal ColumnFormat[] Formats(CultureInfo culture)
    {
        var formats = new ColumnFormat[Columns.Count];

        // The answer must stay immediate for files with thousands of columns.
        var guessed = Math.Max(GuessedRows, GuessedValues / Math.Max(1, Columns.Count));
        var sample = guessed < Sample.Count ? new ArraySegment<RawRow>([.. Sample], 0, guessed) : Sample;
        for (var index = 0; index < formats.Length; index++)
        {
            var stored = Columns[index].Format;
            formats[index] = stored.Kind switch
            {
                _ when IsText => TypeGuess.Find(sample, index, culture),
                ValueKind.Text when HasTextDates => TypeGuess.FindDate(sample, index),
                ValueKind.Number or ValueKind.Timestamp when IsWorkbook => CellGuess.Find(sample, index, stored),
                _ => stored,
            };
        }

        return formats;
    }

    /// <summary>Counts the digits that the sampled numbers of a column need.</summary>
    /// <param name="column">Column.</param>
    /// <param name="scale">Decimals of the column.</param>
    /// <returns>Digits before and after the decimal sign.</returns>
    internal int DigitsOf(int column, int scale)
    {
        var digits = 0;
        var format = StoredFormats.Number(StoredFormats.MaximumPrecision, scale);
        foreach (var row in Sample)
        {
            if (column < row.Values.Length && row.Values[column] is { } value && ValueCast.To(value, format, CultureInfo.InvariantCulture).Value is decimal number)
            {
                digits = Math.Max(digits, decimal.Truncate(Math.Abs(number)).ToString(CultureInfo.InvariantCulture).Length);
            }
        }

        return digits + scale;
    }

    /// <summary>Moves the values of a row to the positions of the combined columns.</summary>
    /// <param name="row">Row of one source.</param>
    /// <param name="map">Combined position of every column of the source.</param>
    /// <param name="width">Number of combined columns.</param>
    /// <param name="number">Number in the combined rows.</param>
    /// <returns>Row.</returns>
    private static RawRow Move(in RawRow row, int[] map, int width, long number)
    {
        var values = new object?[width];
        for (var index = 0; index < row.Values.Length && index < map.Length; index++)
        {
            values[map[index]] = row.Values[index];
        }

        return new(number, values, row.Problem);
    }

    /// <summary>Numbers rows.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Numbered rows.</returns>
    private static async IAsyncEnumerable<RawRow> NumberAsync(TransferRows rows, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long number = 0;
        await foreach (var row in rows.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            number++;
            yield return new(number, row);
        }
    }
}
