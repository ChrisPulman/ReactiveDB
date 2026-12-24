// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Normalizes Iceberg timestamp cells without interpreting the host timezone.</summary>
internal static class IcebergTimestamp
{
    /// <summary>Whole seconds from the Unix epoch to the ORC 2015 epoch.</summary>
    private const long OrcEpochSeconds = 1_420_070_400;

    /// <summary>Nanoseconds in one second.</summary>
    private const int NanosecondsPerSecond = 1_000_000_000;

    /// <summary>Preserves the UTC or naive clock of a date and time.</summary>
    /// <param name="value">The date and time.</param>
    /// <returns>The exact timestamp with its clock interpretation preserved.</returns>
    /// <exception cref="NotSupportedException">The value requires interpreting the host timezone.</exception>
    internal static NanosecondTimestamp From(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => NanosecondTimestamp.FromDateTimeOffset(new(value)),
        DateTimeKind.Unspecified => NanosecondTimestamp.FromLocalDateTime(DateOnly.FromDateTime(value), TimeOnly.FromDateTime(value)),
        _ => throw new NotSupportedException("Iceberg timestamp cells require an explicit timezone conversion for local DateTime values."),
    };

    /// <summary>Normalizes an offset date and time to a UTC instant.</summary>
    /// <param name="value">The instant.</param>
    /// <returns>The exact UTC timestamp.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static NanosecondTimestamp From(DateTimeOffset value) => NanosecondTimestamp.FromDateTimeOffset(value);

    /// <summary>Normalizes an ORC instant or a naive clock written in an explicit UTC timezone.</summary>
    /// <param name="value">The ORC timestamp.</param>
    /// <returns>The exact timestamp with its clock interpretation preserved.</returns>
    /// <exception cref="FormatException">The fractional nanoseconds are outside one second.</exception>
    /// <exception cref="NotSupportedException">A naive clock has an unsupported writer timezone.</exception>
    internal static NanosecondTimestamp From(OrcTimestamp value)
    {
        if (value.Nanoseconds < 0 || value.Nanoseconds >= NanosecondsPerSecond)
        {
            throw new FormatException("ORC timestamp nanoseconds must be between zero and 999999999.");
        }

        if (!value.IsInstant && value.WriterTimeZone is not ("UTC" or "Etc/UTC" or "GMT"))
        {
            throw new NotSupportedException("Iceberg timestamp cells require a UTC writer timezone for naive ORC timestamps.");
        }

        var seconds = (Int128)value.SecondsSince2015 + OrcEpochSeconds;

        // ORC writers truncate pre-epoch millisecond timestamps toward zero.
        const int nanosPerMillisecond = 1_000_000;
        if (seconds < 0 && value.Nanoseconds >= nanosPerMillisecond)
        {
            seconds--;
        }

        return new((seconds * NanosecondsPerSecond) + value.Nanoseconds, value.IsInstant);
    }
}
