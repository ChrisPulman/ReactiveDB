// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB;

/// <summary>Reads exact ORC timestamp columns.</summary>
public static partial class OrcFile
{
    /// <summary>The instant timestamp kind.</summary>
    private const int InstantTimestampKind = 18;

    /// <summary>The timestamp secondary stream kind.</summary>
    private const int TimestampSecondaryStream = 5;

    /// <summary>The number of low bits used for trailing zeros.</summary>
    private const int TimestampZeroBits = 3;

    /// <summary>The trailing zero mask.</summary>
    private const int TimestampZeroMask = 7;

    /// <summary>The largest valid nanosecond fraction.</summary>
    private const int MaximumTimestampNanos = 999_999_999;

    /// <summary>The decimal radix.</summary>
    private const int TimestampRadix = 10;

    /// <summary>Reads encoded timestamp seconds and fractions without timezone conversion.</summary>
    /// <param name="kind">ORC timestamp kind.</param>
    /// <param name="streams">Column streams.</param>
    /// <param name="count">Value count.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Exact timestamp values.</returns>
    private static object?[] TimestampValues(int kind, ColumnStreams streams, int count, CancellationToken token)
    {
        var seconds = Integers(streams.Get(1), count, true, streams.V2, token);
        var fractions = Integers(streams.Get(TimestampSecondaryStream), count, false, streams.V2, token);
        var instant = kind == InstantTimestampKind;
        var zone = instant ? null : streams.WriterTimeZone;
        var result = new object?[count];
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            result[i] = new OrcTimestamp(seconds[i], TimestampNanoseconds(fractions[i]), instant, zone);
        }

        return result;
    }

    /// <summary>Validates and expands packed nanoseconds.</summary>
    /// <param name="packed">Unsigned packed fraction represented as a signed integer.</param>
    /// <returns>A nanosecond fraction.</returns>
    /// <exception cref="FormatException">The packed fraction is invalid.</exception>
    private static int TimestampNanoseconds(long packed)
    {
        if (packed < 0)
        {
            throw new FormatException("Invalid timestamp nanoseconds.");
        }

        var zeros = (int)(packed & TimestampZeroMask);
        var nanos = packed >> TimestampZeroBits;
        var factor = 1;
        if (zeros != 0)
        {
            for (var i = 0; i <= zeros; i++)
            {
                factor *= TimestampRadix;
            }
        }

        if (nanos > MaximumTimestampNanos / factor)
        {
            throw new FormatException("Timestamp nanoseconds exceed one second.");
        }

        return (int)nanos * factor;
    }
}
