// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Explicit SQL adapter registration.</summary>
public static partial class OrcFile
{
    /// <summary>Creates a local SQL reader with an explicit ordered column layout. Unsupported format features retain their decoder diagnostics.</summary>
    /// <param name="columns">Ordered SQL column declarations.</param>
    /// <returns>The decoder to register under the format's SQL reader name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns) => SqlManagedRecords.Create(columns, ReadSqlRecords);

    /// <summary>Reads records whose values convert to SQL types.</summary>
    /// <param name="source">Seekable file left open by the reader.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Records without ORC value types.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadSqlAsync(Stream source, [EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var record in ReadAsync(source, token).ConfigureAwait(false))
        {
            yield return (IReadOnlyDictionary<string, object?>)SqlValue(record)!;
        }
    }

    /// <summary>Replaces ORC value types inside a decoded value.</summary>
    /// <param name="value">Decoded value, whose containers are updated in place.</param>
    /// <returns>The SQL value.</returns>
    internal static object? SqlValue(object? value)
    {
        switch (value)
        {
            case OrcUnion union:
                return SqlValue(union.Value);
            case Dictionary<string, object?> fields:
            {
                foreach (var pair in fields)
                {
                    fields[pair.Key] = SqlValue(pair.Value);
                }

                return fields;
            }

            case Dictionary<object, object?> map:
                return SqlMapEntries(map);
            case object?[] items:
            {
                for (var index = 0; index < items.Length; index++)
                {
                    items[index] = SqlValue(items[index]);
                }

                return items;
            }

            case OrcDecimal number:
                return SqlDecimal(number);
            case OrcTimestamp timestamp:
                return SqlTimestamp(timestamp);
            default:
                return value;
        }
    }

    /// <summary>Converts a map to the ordered entries of a SQL map.</summary>
    /// <param name="map">Decoded map.</param>
    /// <returns>Entries in file order.</returns>
    private static KeyValuePair<object, object?>[] SqlMapEntries(Dictionary<object, object?> map)
    {
        var entries = new KeyValuePair<object, object?>[map.Count];
        var index = 0;
        foreach (var pair in map)
        {
            entries[index] = new(SqlValue(pair.Key)!, SqlValue(pair.Value));
            index++;
        }

        return entries;
    }

    /// <summary>Converts an exact number within the SQL limits.</summary>
    /// <param name="number">Decoded number.</param>
    /// <returns>The same number.</returns>
    /// <exception cref="FormatException">The number needs more than 38 digits or has an unsupported scale.</exception>
    private static ExactDecimal SqlDecimal(OrcDecimal number)
    {
        const int radix = 10;
        return number.Scale >= 0 && number.Scale <= ExactDecimal.MaximumPrecision && BigInteger.Abs(number.UnscaledValue) < BigInteger.Pow(radix, ExactDecimal.MaximumPrecision)
            ? new((Int128)number.UnscaledValue, number.Scale)
            : throw new FormatException("An ORC decimal exceeds the 38 digits or the scale of a SQL decimal.");
    }

    /// <summary>Converts a timestamp to the Unix epoch.</summary>
    /// <param name="timestamp">Decoded timestamp.</param>
    /// <returns>An instant, or a local timestamp of a UTC writer.</returns>
    /// <exception cref="NotSupportedException">A local timestamp depends on another writer time zone.</exception>
    private static NanosecondTimestamp SqlTimestamp(OrcTimestamp timestamp)
    {
        const long epochSeconds = 1_420_070_400;
        const int nanosecondsPerSecond = 1_000_000_000;
        const int nanosecondsPerMillisecond = 1_000_000;
        if (!timestamp.IsInstant && timestamp.WriterTimeZone is not ("UTC" or "Etc/UTC" or "GMT"))
        {
            throw new NotSupportedException("SQL timestamps without a time zone require an ORC file with a UTC writer time zone.");
        }

        // Writers truncate the seconds of timestamps before 1970 toward zero.
        var seconds = (Int128)timestamp.SecondsSince2015 + epochSeconds;
        seconds -= seconds < 0 && timestamp.Nanoseconds >= nanosecondsPerMillisecond ? 1 : 0;
        return new((seconds * nanosecondsPerSecond) + timestamp.Nanoseconds, timestamp.IsInstant);
    }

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
