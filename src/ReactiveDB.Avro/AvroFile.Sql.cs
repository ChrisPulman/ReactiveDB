// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Explicit SQL adapter registration.</summary>
public static partial class AvroFile
{
    /// <summary>Creates a local SQL reader with an explicit ordered column layout. Unsupported format features retain their decoder diagnostics.</summary>
    /// <param name="columns">Ordered SQL column declarations.</param>
    /// <returns>The decoder to register under the format's SQL reader name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns) => SqlManagedRecords.Create(columns, ReadSqlRecords);

    /// <summary>Reads logical records whose values convert to SQL types.</summary>
    /// <param name="source">Readable container left open by the reader.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Records without Avro value types.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadSqlAsync(Stream source, CancellationToken token) =>
        ReadCoreAsync(source, true, null, true, token);

    /// <summary>Replaces Avro value types inside a freshly decoded value.</summary>
    /// <param name="schema">Schema of the value.</param>
    /// <param name="value">Decoded value, whose containers are updated in place.</param>
    /// <returns>The SQL value.</returns>
    private static object? SqlValue(Node schema, object? value)
    {
        var type = schema.NullIndex < 0 ? schema : schema.Element!;
        switch (value)
        {
            case AvroUnion union:
                return SqlValue(type.Branches![union.BranchIndex], union.Value);
            case Dictionary<string, object?> fields:
                return type.Kind == "map" ? SqlMapEntries(type.Element!, fields) : SqlRecord(type, fields);
            case object?[] items:
            {
                for (var index = 0; index < items.Length; index++)
                {
                    items[index] = SqlValue(type.Element!, items[index]);
                }

                return items;
            }

            case AvroDecimal number:
                return SqlDecimal(number);
            case AvroNanoseconds nanoseconds:
                return new NanosecondTimestamp(nanoseconds.Value, type.IsInstant);
            case AvroDuration duration:
                return SqlInterval(duration);
            default:
                return value;
        }
    }

    /// <summary>Converts the fields of a record in place.</summary>
    /// <param name="schema">Record schema.</param>
    /// <param name="fields">Decoded fields.</param>
    /// <returns>The same record.</returns>
    private static Dictionary<string, object?> SqlRecord(Node schema, Dictionary<string, object?> fields)
    {
        foreach (var (name, type) in schema.Fields)
        {
            fields[name] = SqlValue(type, fields[name]);
        }

        return fields;
    }

    /// <summary>Converts a map to the ordered entries of a SQL map.</summary>
    /// <param name="schema">Value schema.</param>
    /// <param name="map">Decoded map.</param>
    /// <returns>Entries in file order.</returns>
    private static KeyValuePair<object, object?>[] SqlMapEntries(Node schema, Dictionary<string, object?> map)
    {
        var entries = new KeyValuePair<object, object?>[map.Count];
        var index = 0;
        foreach (var pair in map)
        {
            entries[index] = new(pair.Key, SqlValue(schema, pair.Value));
            index++;
        }

        return entries;
    }

    /// <summary>Converts an exact number within the SQL limits.</summary>
    /// <param name="number">Decoded number.</param>
    /// <returns>The same number.</returns>
    /// <exception cref="FormatException">The number needs more than 38 digits or has an unsupported scale.</exception>
    private static ExactDecimal SqlDecimal(AvroDecimal number) =>
        number.Scale >= 0 && number.Scale <= ExactDecimal.MaximumPrecision && BigInteger.Abs(number.UnscaledValue) < BigInteger.Pow(DecimalRadix, ExactDecimal.MaximumPrecision)
            ? new((Int128)number.UnscaledValue, number.Scale)
            : throw new FormatException("An Avro decimal exceeds the 38 digits or the scale of a SQL decimal.");

    /// <summary>Converts a duration without normalizing its components.</summary>
    /// <param name="duration">Decoded duration.</param>
    /// <returns>The same interval.</returns>
    /// <exception cref="FormatException">A component is too large.</exception>
    private static Interval SqlInterval(AvroDuration duration) =>
        Math.Max(duration.Months, duration.Days) <= int.MaxValue
            ? new((int)duration.Months, (int)duration.Days, duration.Milliseconds * TimeSpan.MicrosecondsPerMillisecond)
            : throw new FormatException("An Avro duration exceeds the supported months or days of a SQL interval.");

    /// <summary>Owns the authorized input for the lifetime of the scan.</summary>
    /// <param name="context">Granted input context.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Decoded records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadSqlRecords(SqlFileReaderContext context, [EnumeratorCancellation] CancellationToken token)
    {
        await using var stream = context.Open();
        await foreach (var record in ReadSqlAsync(stream, token).WithCancellation(token).ConfigureAwait(false))
        {
            yield return record;
        }
    }
}
