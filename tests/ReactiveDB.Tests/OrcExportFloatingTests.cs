// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORC floating-point export at the bit and wire levels.</summary>
public sealed class OrcExportFloatingTests
{
    /// <summary>Column name for the exported numeric value.</summary>
    private const string Value = "v";

    /// <summary>Rows per stripe for the nullable fixture.</summary>
    private const int StripeRows = 3;

    /// <summary>Chosen quiet NaN payload for a single precision value.</summary>
    private const int FloatNaNBits = 0x7FC12345;

    /// <summary>Chosen quiet NaN payload for a double precision value.</summary>
    private const long DoubleNaNBits = 0x7FF8123456789ABC;

    /// <summary>Independent little-endian single precision data stream bytes.</summary>
    private const string FloatWire = "0000C03F00000080000000000000807F000080FF4523C17F";

    /// <summary>Independent little-endian double precision data stream bytes.</summary>
    private const string DoubleWire = "000000000000F83F00000000000000800000000000000000000000000000F07F000000000000F0FFBC9A78563412F87F";

    /// <summary>Single precision values with an explicit negative zero and NaN payload.</summary>
    private static readonly object?[] Singles =
    [1.5F, BitConverter.Int32BitsToSingle(int.MinValue), 0F, float.PositiveInfinity, float.NegativeInfinity, BitConverter.Int32BitsToSingle(FloatNaNBits)];

    /// <summary>Double precision values with an explicit negative zero and NaN payload.</summary>
    private static readonly object?[] Doubles =
    [1.5D, BitConverter.Int64BitsToDouble(long.MinValue), 0D, double.PositiveInfinity, double.NegativeInfinity, BitConverter.Int64BitsToDouble(DoubleNaNBits)];

    /// <summary>Writes exact little-endian IEEE data without converting either floating type.</summary>
    /// <param name="single">Whether to use single precision.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FloatingWire_PreservesExactBits(bool single)
    {
        var input = single ? Singles : Doubles;
        OrcColumn[] columns = [new(Value, single ? OrcColumnKind.Float : OrcColumnKind.Double)];
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, Rows(input, false), CancellationToken.None);
        var bytes = stream.ToArray();
        var expectedWire = single ? FloatWire : DoubleWire;
        await Assert.That(Convert.ToHexString(bytes).Contains(expectedWire, StringComparison.Ordinal)).IsTrue();
        var metadata = OrcFile.ReadMetadata(bytes);
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)input.Length);
        await Assert.That(stream.CanWrite).IsTrue();
        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(input.Length);
        for (var index = 0; index < input.Length; index++)
        {
            await AssertBitsAsync(input[index]!, rows[index][Value]);
        }
    }

    /// <summary>Nulls interleaved with IEEE values retain their positions across stripe boundaries.</summary>
    /// <param name="single">Whether to use single precision.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FloatingNulls_PreserveValuesAcrossStripes(bool single)
    {
        var input = single ? Singles : Doubles;
        OrcColumn[] columns = [new(Value, single ? OrcColumnKind.Float : OrcColumnKind.Double)];
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, Rows(input, true), StripeRows, CancellationToken.None);
        var metadata = OrcFile.ReadMetadata(stream.ToArray());
        const int expectedStripes = 4;
        const int pair = 2;
        await Assert.That(metadata.Stripes.Count).IsEqualTo(expectedStripes);
        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(input.Length * pair);
        for (var index = 0; index < input.Length; index++)
        {
            await AssertBitsAsync(input[index]!, rows[index * pair][Value]);
            await Assert.That(rows[(index * pair) + 1][Value]).IsNull();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Compares the CLR width and raw bit pattern, including NaN payloads.</summary>
    /// <param name="expected">Expected IEEE value.</param>
    /// <param name="actual">Decoded value.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertBitsAsync(object expected, object? actual)
    {
        if (expected is float single)
        {
            var value = await Assert.That(actual).IsTypeOf<float>();
            await Assert.That(BitConverter.SingleToInt32Bits(value)).IsEqualTo(BitConverter.SingleToInt32Bits(single));
            return;
        }

        var result = await Assert.That(actual).IsTypeOf<double>();
        await Assert.That(BitConverter.DoubleToInt64Bits(result)).IsEqualTo(BitConverter.DoubleToInt64Bits((double)expected));
    }

    /// <summary>Streams input values and optionally an intervening null after each one.</summary>
    /// <param name="values">IEEE values.</param>
    /// <param name="nulls">Whether to interleave null rows.</param>
    /// <returns>Rows for export.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(object?[] values, bool nulls)
    {
        foreach (var value in values)
        {
            yield return [value];
            if (nulls)
            {
                yield return [null];
            }

            await Task.Yield();
        }
    }
}
