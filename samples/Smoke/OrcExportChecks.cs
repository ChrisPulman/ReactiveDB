// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks typed multi-stripe ORC export in the Native AOT smoke application.</summary>
internal static class OrcExportChecks
{
    /// <summary>Rows per stripe, forcing a partial final stripe.</summary>
    private const int StripeRows = 2;

    /// <summary>Expected number of stripes.</summary>
    private const int StripeCount = 2;

    /// <summary>Exact decimal scale.</summary>
    private const int DecimalScale = 2;

    /// <summary>Exact decimal precision.</summary>
    private const int DecimalPrecision = 8;

    /// <summary>Fixture calendar year.</summary>
    private const int CalendarYear = 1969;

    /// <summary>Fixture signed decimal coefficient.</summary>
    private const int Coefficient = -125;

    /// <summary>Fixture timestamp fraction in nanoseconds.</summary>
    private const int Fraction = 100;

    /// <summary>Identifier in the final partial stripe.</summary>
    private const int FinalId = 3;

    /// <summary>Exports primitives, exact calendar values and a fully null row.</summary>
    /// <returns>Whether metadata and decoded values match the typed fixture.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        OrcColumn[] columns =
        [
            new("id", OrcColumnKind.Int), new("text", OrcColumnKind.String), new("flag", OrcColumnKind.Boolean),
            new("bytes", OrcColumnKind.Binary), new("day", OrcColumnKind.Date),
            new("amount", OrcColumnKind.Decimal) { Precision = DecimalPrecision, Scale = DecimalScale },
            new("stamp", OrcColumnKind.TimestampInstant),
        ];
        object?[][] expected =
        [
            [1, "ORC 😀", true, new byte[] { 0, byte.MaxValue }, new DateOnly(CalendarYear, 1, 1), new OrcDecimal(Coefficient, DecimalScale), new OrcTimestamp(-1, Fraction, true, null)],
            [null, null, null, null, null, null, null],
            [FinalId, string.Empty, false, Array.Empty<byte>(), new DateOnly(CalendarYear + 1, 1, 1), new OrcDecimal(0, DecimalScale), new OrcTimestamp(0, 0, true, null)],
        ];
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, Rows(expected), StripeRows, CancellationToken.None).ConfigureAwait(false);
        if (!stream.CanWrite)
        {
            return false;
        }

        stream.Position = 0;
        var metadata = OrcFile.ReadMetadata(stream.ToArray());
        if (metadata.RowCount != (ulong)expected.Length || metadata.Stripes.Count != StripeCount)
        {
            return false;
        }

        stream.Position = 0;
        var index = 0;
        await foreach (var row in OrcFile.ReadAsync(stream, CancellationToken.None).ConfigureAwait(false))
        {
            if (index >= expected.Length || row.Count != columns.Length || !Matches(row, columns, expected[index]))
            {
                return false;
            }

            index++;
        }

        return index == expected.Length && stream.CanRead;
    }

    /// <summary>Checks opaque binary contents and exact scalar carrier types.</summary>
    /// <param name="row">Decoded row.</param>
    /// <param name="columns">Declared column order.</param>
    /// <param name="expected">Expected scalar values.</param>
    /// <returns>Whether every typed cell agrees.</returns>
    private static bool Matches(IReadOnlyDictionary<string, object?> row, OrcColumn[] columns, object?[] expected)
    {
        for (var index = 0; index < columns.Length; index++)
        {
            if (!row.TryGetValue(columns[index].Name, out var actual))
            {
                return false;
            }

            var equal = expected[index] is byte[] bytes
                ? actual is byte[] decoded && decoded.AsSpan().SequenceEqual(bytes)
                : Equals(actual, expected[index]);
            if (!equal)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Streams fixture rows without provider or engine dependencies.</summary>
    /// <param name="rows">Typed fixture rows.</param>
    /// <returns>Asynchronous export input.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(object?[][] rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }
}
#endif
