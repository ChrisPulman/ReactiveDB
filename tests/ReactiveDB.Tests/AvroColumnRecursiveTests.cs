// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks skipped recursive named records and retained nested record fields.</summary>
public sealed class AvroColumnRecursiveTests
{
    /// <summary>Recursive hidden field followed by a named reference and a retained record.</summary>
    private const string Schema = """
        {"type":"record","name":"Data","fields":[
        {"name":"hidden","type":{"type":"record","name":"Node","fields":[{"name":"next","type":["null","Node"]}]}},
        {"name":"alias","type":"Node"},
        {"name":"keep","type":{"type":"record","name":"Kept","fields":[{"name":"value","type":"int"}]}}]}
        """;

    /// <summary>Maximum recursive chain below the enclosing root record.</summary>
    private const int ChainDepth = 63;

    /// <summary>Retained nested integer.</summary>
    private const int Value = 7;

    /// <summary>Skips recursive records and their named references while retaining a full nested record.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SkippedNamedRecordsRespectDepthLimit()
    {
        await using var stream = await CreateAsync();
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        var row = await AvroFile.ReadColumnsAsync(stream, index, ["keep"], CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1);
        var nested = (IReadOnlyDictionary<string, object?>)row["keep"]!;
        await Assert.That(nested["value"]).IsEqualTo(Value);
    }

    /// <summary>Validates depth even when the overflowing recursive record is excluded from projection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SkippedRecursiveOverflowIsRejected()
    {
        await using var valid = await CreateAsync();
        var index = await AvroFile.ReadIndexAsync(valid, CancellationToken.None);
        var bytes = valid.ToArray();
        var endOfChain = checked((int)index.Blocks[0].PayloadOffset + ChainDepth - 1);
        const byte recursiveBranch = 2;
        bytes[endOfChain] = recursiveBranch;
        await using var damaged = new MemoryStream(bytes);
        var damagedIndex = await AvroFile.ReadIndexAsync(damaged, CancellationToken.None);
        await Assert.That(async () => await AvroFile.ReadColumnsAsync(damaged, damagedIndex, ["keep"], CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Creates a valid maximum-depth chain and a second use of the named record schema.</summary>
    /// <returns>Complete container positioned at its start.</returns>
    private static async Task<MemoryStream> CreateAsync()
    {
        IReadOnlyDictionary<string, object?> chain = new Dictionary<string, object?> { ["next"] = null };
        for (var depth = 1; depth < ChainDepth; depth++)
        {
            chain = new Dictionary<string, object?> { ["next"] = chain };
        }

        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["hidden"] = chain, ["alias"] = new Dictionary<string, object?> { ["next"] = null }, ["keep"] = new Dictionary<string, object?> { ["value"] = Value } },
        ];
        var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable(), CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
