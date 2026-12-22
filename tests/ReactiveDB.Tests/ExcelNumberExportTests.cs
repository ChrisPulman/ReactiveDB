// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises numeric and blank cells through XLSX export and import.</summary>
public sealed class ExcelNumberExportTests
{
    /// <summary>Round-trips every integer boundary as a decimal value.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTripsIntegerBoundaries()
    {
        object?[][] input =
        [
            [byte.MinValue, byte.MaxValue, sbyte.MinValue, sbyte.MaxValue,
             short.MinValue, short.MaxValue, ushort.MinValue, ushort.MaxValue,
             int.MinValue, int.MaxValue, uint.MinValue, uint.MaxValue,
             long.MinValue, long.MaxValue, ulong.MinValue, ulong.MaxValue],
        ];
        object?[] expected =
        [
            0M, 255M, -128M, 127M,
            -32768M, 32767M, 0M, 65535M,
            -2147483648M, 2147483647M, 0M, 4294967295M,
            -9223372036854775808M, 9223372036854775807M, 0M, 18446744073709551615M,
        ];

        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, input.ToAsyncEnumerable());
        stream.Position = 0;
        var row = await ExcelWorkbook.ReadAsync(stream).SingleAsync();

        await Assert.That(row.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(row[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Scientific notation retains values outside the decimal range and resolution.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreservesScientificValues()
    {
        const double fine = 1.234567891234567E-25;
        const double small = 1E-8;
        const decimal exact = 0.00000001M;
        object?[][] input = [[double.MaxValue, double.MinValue, double.Epsilon, fine, small]];
        object?[] expected = [double.MaxValue, double.MinValue, double.Epsilon, fine, exact];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, input.ToAsyncEnumerable());
        stream.Position = 0;
        var row = await ExcelWorkbook.ReadAsync(stream).SingleAsync();
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(row[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Round-trips finite floating-point values, decimals, booleans, and trailing blank cells.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTripsNumericAndBlankCells()
    {
        const float positiveFloat = 1.5F;
        const float negativeFloat = -2.25F;
        const double positiveDouble = 3.125D;
        const double negativeDouble = -4.5D;
        const decimal preciseDecimal = 123456789.0123456789M;
        const decimal valueAfterBlank = 7M;
        object?[][] input =
        [
            [positiveFloat, negativeFloat, positiveDouble, negativeDouble, preciseDecimal, true, false, null, valueAfterBlank, null, null],
            [null, null],
        ];
        object?[][] expected =
        [
            [(decimal)positiveFloat, (decimal)negativeFloat, (decimal)positiveDouble, (decimal)negativeDouble, preciseDecimal, true, false, null, valueAfterBlank, null, null],
            [null, null],
        ];

        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, input.ToAsyncEnumerable());
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var rowIndex = 0; rowIndex < expected.Length; rowIndex++)
        {
            await Assert.That(rows[rowIndex].Length).IsEqualTo(expected[rowIndex].Length);
            for (var columnIndex = 0; columnIndex < expected[rowIndex].Length; columnIndex++)
            {
                await Assert.That(rows[rowIndex][columnIndex]).IsEqualTo(expected[rowIndex][columnIndex]);
            }
        }
    }
}
