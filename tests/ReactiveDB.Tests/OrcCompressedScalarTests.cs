// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks mixed scalar values in compressed ORC stripes.</summary>
public sealed class OrcCompressedScalarTests
{
    /// <summary>Rows spanning multiple stripes.</summary>
    private const int RowCount = 173;

    /// <summary>Rows in each complete stripe.</summary>
    private const int StripeRows = 61;

    /// <summary>Minimum supported compression block size.</summary>
    private const int BlockSize = 1024;

    /// <summary>Fixed decimal precision.</summary>
    private const int Precision = 18;

    /// <summary>Fixed decimal scale.</summary>
    private const int Scale = 2;

    /// <summary>Spacing of independently offset nulls.</summary>
    private const int NullPeriod = 7;

    /// <summary>Length of the repeated portion of each string.</summary>
    private const int TextLength = 180;

    /// <summary>Initial negative timestamp seconds.</summary>
    private const long TimestampSeconds = -100_000;

    /// <summary>Timestamp fractional nanoseconds.</summary>
    private const int Nanoseconds = 123_456_789;

    /// <summary>Period of alternating Boolean values.</summary>
    private const int BooleanPeriod = 2;

    /// <summary>Multiplier for signed long values.</summary>
    private const long LongFactor = 1_000_000;

    /// <summary>Divisor for single-precision values.</summary>
    private const float SingleDivisor = 2F;

    /// <summary>Divisor for double-precision values.</summary>
    private const double DoubleDivisor = 4D;

    /// <summary>Multiplier for unscaled decimal values.</summary>
    private const int DecimalFactor = 101;

    /// <summary>Round trips mixed nullable scalar values across stripes for each compression mode.</summary>
    /// <param name="compression">Output compression mode.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(OrcCompression.None)]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task MixedScalarsRoundTrip(OrcCompression compression)
    {
        OrcColumn[] columns =
        [
            new("flag", OrcColumnKind.Boolean),
            new("small", OrcColumnKind.Short),
            new("integer", OrcColumnKind.Int),
            new("long", OrcColumnKind.Long),
            new("single", OrcColumnKind.Float),
            new("double", OrcColumnKind.Double),
            new("text", OrcColumnKind.String),
            new("date", OrcColumnKind.Date),
            new("local_time", OrcColumnKind.Timestamp),
            new("instant", OrcColumnKind.TimestampInstant),
            new("amount", OrcColumnKind.Decimal) { Precision = Precision, Scale = Scale },
        ];
        var input = new object?[RowCount][];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = CreateRow(index);
        }

        await using var stream = new MemoryStream();
        var options = new OrcWriteOptions { Compression = compression, BlockSize = BlockSize, StripeRows = StripeRows };
        await OrcFile.WriteAsync(stream, columns, input.ToAsyncEnumerable(), options, CancellationToken.None);
        var metadata = OrcFile.ReadMetadata(stream.ToArray());
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)RowCount);
        await Assert.That(metadata.Stripes.Count).IsEqualTo((RowCount + StripeRows - 1) / StripeRows);
        stream.Position = 0;
        var actual = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(input.Length);
        for (var row = 0; row < input.Length; row++)
        {
            for (var column = 0; column < columns.Length; column++)
            {
                await Assert.That(actual[row][columns[column].Name]).IsEqualTo(input[row][column]);
            }
        }

        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Creates deterministic signed values with different null positions per column.</summary>
    /// <param name="index">Input row index.</param>
    /// <returns>Values in schema order.</returns>
    private static object?[] CreateRow(int index)
    {
        object?[] row =
        [
            index % BooleanPeriod == 0,
            (short)-index,
            -index,
            -(long)index * LongFactor,
            -index / SingleDivisor,
            -index / DoubleDivisor,
            new string('é', TextLength) + index.ToString(CultureInfo.InvariantCulture),
            DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-index),
            new OrcTimestamp(TimestampSeconds - index, Nanoseconds, false, "UTC"),
            new OrcTimestamp(TimestampSeconds - index, Nanoseconds, true, null),
            new OrcDecimal(-index * DecimalFactor, Scale),
        ];
        for (var column = 0; column < row.Length; column++)
        {
            if ((index + column) % NullPeriod == 0)
            {
                row[column] = null;
            }
        }

        return row;
    }
}
