// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks general Avro unions over all primitive branches.</summary>
public sealed class AvroUnionPrimitiveTests
{
    /// <summary>Primitive union record schema.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"v","type":["boolean","int","long","float","double","bytes","string","null"]}]}""";

    /// <summary>Record field name.</summary>
    private const string Field = "v";

    /// <summary>Integer branch index.</summary>
    private const int IntBranch = 1;

    /// <summary>Long branch index.</summary>
    private const int LongBranch = 2;

    /// <summary>Single-precision branch index.</summary>
    private const int FloatBranch = 3;

    /// <summary>Double-precision branch index.</summary>
    private const int DoubleBranch = 4;

    /// <summary>Byte-sequence branch index.</summary>
    private const int BytesBranch = 5;

    /// <summary>String branch index.</summary>
    private const int StringBranch = 6;

    /// <summary>Null branch index.</summary>
    private const int NullBranch = 7;

    /// <summary>Records per compressed block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Binary fixture with both byte extremes.</summary>
    private static readonly byte[] SampleBytes = [byte.MinValue, byte.MaxValue];

    /// <summary>Preserves branch tags, exact CLR types, bytes and floating-point bit patterns across codecs.</summary>
    /// <param name="codec">Container codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task PrimitiveBranchesRoundTrip(AvroCodec codec)
    {
        AvroUnion[] values =
        [
            new(NullBranch, null), new(0, false), new(0, true),
            new(IntBranch, int.MinValue), new(IntBranch, int.MaxValue),
            new(LongBranch, long.MinValue), new(LongBranch, long.MaxValue),
            new(FloatBranch, BitConverter.Int32BitsToSingle(int.MinValue)), new(FloatBranch, float.Epsilon),
            new(FloatBranch, float.MaxValue), new(FloatBranch, float.NaN),
            new(DoubleBranch, BitConverter.Int64BitsToDouble(long.MinValue)), new(DoubleBranch, double.Epsilon),
            new(DoubleBranch, double.BitIncrement(1D)), new(DoubleBranch, double.MaxValue), new(DoubleBranch, double.NaN),
            new(BytesBranch, Array.Empty<byte>()), new(BytesBranch, SampleBytes),
            new(StringBranch, string.Empty), new(StringBranch, "café 😀"),
        ];
        var records = new IReadOnlyDictionary<string, object?>[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            records[index] = new Dictionary<string, object?> { [Field] = values[index] };
        }

        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, Schema, records.ToAsyncEnumerable(), codec, BlockRecords, CancellationToken.None);
        output.Position = 0;
        var rows = await AvroFile.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That(rows[index][Field] is AvroUnion).IsTrue();
            var actual = (AvroUnion)rows[index][Field]!;
            await Assert.That(actual.BranchIndex).IsEqualTo(values[index].BranchIndex);
            await AssertValueAsync(actual.Value, values[index].Value);
        }
    }

    /// <summary>Reads independently encoded long and null union tags.</summary>
    /// <param name="hex">Encoded branch index and datum.</param>
    /// <param name="branch">Expected branch index.</param>
    /// <param name="isNull">Whether the branch contains null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0402", LongBranch, false)]
    [Arguments("0E", NullBranch, true)]
    public async Task ReadsIndependentWire(string hex, int branch, bool isNull)
    {
        const string union = """["boolean","int","long","float","double","bytes","string","null"]""";
        await using var input = AvroFixture.Open(union, Convert.FromHexString(hex));
        var row = await AvroFile.ReadAsync(input, CancellationToken.None).SingleAsync();
        await Assert.That(row[Field] is AvroUnion).IsTrue();
        var actual = (AvroUnion)row[Field]!;
        await Assert.That(actual.BranchIndex).IsEqualTo(branch);
        await AssertValueAsync(actual.Value, isNull ? null : 1L);
    }

    /// <summary>Compares a decoded branch value without losing signed-zero or NaN bits.</summary>
    /// <param name="actual">Decoded value.</param>
    /// <param name="expected">Original value.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertValueAsync(object? actual, object? expected)
    {
        if (expected is null)
        {
            await Assert.That(actual).IsNull();
            return;
        }

        await Assert.That(actual?.GetType()).IsEqualTo(expected.GetType());
        switch (expected)
        {
            case byte[] bytes:
            {
                await Assert.That(((byte[])actual!).AsSpan().SequenceEqual(bytes)).IsTrue();
                break;
            }

            case float single:
            {
                await Assert.That(BitConverter.SingleToInt32Bits((float)actual!)).IsEqualTo(BitConverter.SingleToInt32Bits(single));
                break;
            }

            case double number:
            {
                await Assert.That(BitConverter.DoubleToInt64Bits((double)actual!)).IsEqualTo(BitConverter.DoubleToInt64Bits(number));
                break;
            }

            default:
            {
                await Assert.That(actual).IsEqualTo(expected);
                break;
            }
        }
    }
}
