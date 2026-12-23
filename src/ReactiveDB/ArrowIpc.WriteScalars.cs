// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>IPC metadata for decimal and interval columns.</summary>
public static partial class ArrowIpc
{
    /// <summary>Physical width slot in decimal type metadata.</summary>
    private const int DecimalWidthSlot = 2;

    /// <summary>Writes an IPC stream with explicit decimal field metadata.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="schema">Column names and CLR types including <see cref="ArrowDecimalValue"/>.</param>
    /// <param name="decimalTypes">One descriptor per decimal column, keyed by name.</param>
    /// <param name="destination">Writable stream to leave open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static ValueTask<long> WriteStreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        IReadOnlyDictionary<string, ArrowDecimalType> decimalTypes,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decimalTypes);
        return WriteIpcAsync(rows, schema, destination, false, cancellationToken, decimalTypes);
    }

    /// <summary>Writes an IPC file with explicit decimal field metadata.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="schema">Column names and CLR types including <see cref="ArrowDecimalValue"/>.</param>
    /// <param name="decimalTypes">One descriptor per decimal column, keyed by name.</param>
    /// <param name="destination">Writable stream to leave open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static ValueTask<long> WriteFileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        IReadOnlyDictionary<string, ArrowDecimalType> decimalTypes,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decimalTypes);
        return WriteIpcAsync(rows, schema, destination, true, cancellationToken, decimalTypes);
    }

    /// <summary>Snapshots the required descriptors before writing the schema.</summary>
    /// <param name="columns">Ordered CLR types.</param>
    /// <param name="types">Decimal metadata by name.</param>
    /// <returns>Field overrides, or null for a schema without decimals.</returns>
    /// <exception cref="ArgumentException">Missing or unexpected decimal descriptor.</exception>
    private static ArrowIpcField[]? ResolveDecimals(List<KeyValuePair<string, Type>> columns, IReadOnlyDictionary<string, ArrowDecimalType>? types)
    {
        ArrowIpcField[]? fields = null;
        var count = 0;
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            if (column.Value != typeof(ArrowDecimalValue))
            {
                continue;
            }

            if (types is null || !types.TryGetValue(column.Key, out var type) || type is null)
            {
                throw new ArgumentException("Each decimal column requires explicit metadata.", nameof(types));
            }

            fields ??= new ArrowIpcField[columns.Count];
            fields[index] = new(column.Key, true, type.BitWidth / BitsPerByte, true, false) { DecimalType = type };
            count++;
        }

        if (count != (types?.Count ?? 0))
        {
            throw new ArgumentException("Unexpected decimal metadata.", nameof(types));
        }

        return fields;
    }

    /// <summary>Resolves the interval unit from its layout.</summary>
    /// <param name="width">Physical byte width.</param>
    /// <returns>Interval unit code.</returns>
    private static short IntervalCode(int width) => width switch
    {
        sizeof(int) => YearMonthIntervalUnit,
        sizeof(long) => DayTimeIntervalUnit,
        _ => MonthDayNanosecondUnit,
    };
}
