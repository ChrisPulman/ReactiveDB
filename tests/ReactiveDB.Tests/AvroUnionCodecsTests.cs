// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks tagged general unions across compressed container block boundaries.</summary>
public sealed class AvroUnionCodecsTests
{
    /// <summary>General union preserving null, integer, text and binary branch identities.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"value","type":["null","int","string","bytes"]}]}""";

    /// <summary>Union field name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Capacity producing multiple full blocks and a final partial block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Integer branch ordinal.</summary>
    private const int IntegerBranch = 1;

    /// <summary>Text branch ordinal.</summary>
    private const int TextBranch = 2;

    /// <summary>Binary branch ordinal.</summary>
    private const int BinaryBranch = 3;

    /// <summary>Signed integer sample.</summary>
    private const int Number = -42;

    /// <summary>Binary payload with both byte boundaries.</summary>
    private static readonly byte[] BinaryPayload = [byte.MinValue, byte.MaxValue];

    /// <summary>Changing branch tags survive all codecs, including empty values and a nonzero-index final branch.</summary>
    /// <param name="codec">Container compression codec.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task ChangingBranchesRoundTripAcrossBlocks(AvroCodec codec)
    {
        AvroUnion[] expected =
        [
            new(TextBranch, "first"),
            new(0, null),
            new(BinaryBranch, BinaryPayload),
            new(IntegerBranch, Number),
            new(TextBranch, string.Empty),
            new(BinaryBranch, Array.Empty<byte>()),
            new(IntegerBranch, int.MaxValue),
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Rows(expected), codec, BlockRecords, CancellationToken.None);
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            var actual = (AvroUnion)rows[index][ValueColumn]!;
            await Assert.That(actual.BranchIndex).IsEqualTo(expected[index].BranchIndex);
            if (expected[index].Value is byte[] bytes)
            {
                await Assert.That(Convert.ToHexString((byte[])actual.Value!)).IsEqualTo(Convert.ToHexString(bytes));
            }
            else
            {
                await Assert.That(actual.Value).IsEqualTo(expected[index].Value);
            }
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Supplies changing tagged values without altering their representation.</summary>
    /// <param name="values">Tagged union values.</param>
    /// <returns>Record stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(AvroUnion[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return new Dictionary<string, object?> { [ValueColumn] = value };
        }
    }
}
