// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORC integral output over run and stripe boundaries.</summary>
public sealed class OrcExportIntegralTests
{
    /// <summary>Input rows across multiple stripes.</summary>
    private const int RowCount = 2507;

    /// <summary>Stripe size crossing a 128-value literal run.</summary>
    private const int ShortStripe = 129;

    /// <summary>Stripe size crossing 1024 packed present and Boolean bits.</summary>
    private const int LongStripe = 1201;

    /// <summary>Null period for Boolean values.</summary>
    private const int FlagNullPeriod = 11;

    /// <summary>Null period for byte values.</summary>
    private const int ByteNullPeriod = 7;

    /// <summary>Null period for short values.</summary>
    private const int ShortNullPeriod = 13;

    /// <summary>Null period for integer values.</summary>
    private const int IntNullPeriod = 17;

    /// <summary>Null period for long values.</summary>
    private const int LongNullPeriod = 19;

    /// <summary>Boolean value period.</summary>
    private const int FlagPeriod = 3;

    /// <summary>Signed byte extrema and intermediate values.</summary>
    private static readonly sbyte[] Bytes = [sbyte.MinValue, sbyte.MaxValue, -1, 0, 1];

    /// <summary>Signed short extrema and intermediate values.</summary>
    private static readonly short[] Shorts = [short.MinValue, short.MaxValue, -1, 0, 1];

    /// <summary>Signed integer extrema and intermediate values.</summary>
    private static readonly int[] Integers = [int.MinValue, int.MaxValue, -1, 0, 1];

    /// <summary>Signed long extrema and intermediate values.</summary>
    private static readonly long[] Longs = [long.MinValue, long.MaxValue, -1, 0, 1];

    /// <summary>Round-trips exact primitive types and independently positioned nulls across stripes.</summary>
    /// <param name="stripeRows">Maximum rows in each stripe.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShortStripe)]
    [Arguments(LongStripe)]
    public async Task IntegralRunsAndNullAlignment(int stripeRows)
    {
        OrcColumn[] columns =
        [
            new("flag", OrcColumnKind.Boolean),
            new("byte", OrcColumnKind.Byte),
            new("short", OrcColumnKind.Short),
            new("integer", OrcColumnKind.Int),
            new("long", OrcColumnKind.Long),
            new("missing", OrcColumnKind.Int),
        ];
        var input = new object?[RowCount][];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = CreateRow(index);
        }

        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, columns, input.ToAsyncEnumerable(), stripeRows, CancellationToken.None);
        var metadata = OrcFile.ReadMetadata(output.ToArray());
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)RowCount);
        await Assert.That(metadata.Stripes.Count).IsEqualTo((RowCount + stripeRows - 1) / stripeRows);
        for (var index = 0; index < metadata.Stripes.Count; index++)
        {
            var expectedRows = Math.Min(stripeRows, RowCount - (index * stripeRows));
            await Assert.That(metadata.Stripes[index].RowCount).IsEqualTo((ulong)expectedRows);
        }

        output.Position = 0;
        var actual = await OrcFile.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        for (var row = 0; row < input.Length; row++)
        {
            for (var column = 0; column < columns.Length; column++)
            {
                await Assert.That(actual[row][columns[column].Name]).IsEqualTo(input[row][column]);
            }
        }
    }

    /// <summary>Creates a row with changing signed extrema and independently spaced nulls.</summary>
    /// <param name="index">Row index.</param>
    /// <returns>Boxed values in schema order.</returns>
    private static object?[] CreateRow(int index) =>
    [
        index % FlagNullPeriod == 0 ? null : index % FlagPeriod == 0,
        index % ByteNullPeriod == 0 ? null : Bytes[index % Bytes.Length],
        index % ShortNullPeriod == 0 ? null : Shorts[index % Shorts.Length],
        index % IntNullPeriod == 0 ? null : Integers[index % Integers.Length],
        index % LongNullPeriod == 0 ? null : Longs[index % Longs.Length],
        null,
    ];
}
