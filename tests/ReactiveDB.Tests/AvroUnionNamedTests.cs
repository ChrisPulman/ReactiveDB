// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks union tags for similarly shaped named Avro types.</summary>
public sealed class AvroUnionNamedTests
{
    /// <summary>Distinct full names share short names and physical layouts.</summary>
    private const string Branches = """
        [
          {"type":"record","name":"Item","namespace":"left","fields":[{"name":"value","type":"int"}]},
          {"type":"record","name":"Item","namespace":"right","fields":[{"name":"value","type":"int"}]},
          {"type":"enum","name":"Choice","namespace":"left","symbols":["A","B"]},
          {"type":"enum","name":"Choice","namespace":"right","symbols":["A","B"]},
          {"type":"fixed","name":"Block","namespace":"left","size":2},
          {"type":"fixed","name":"Block","namespace":"right","size":2}
        ]
        """;

    /// <summary>One union definition followed by a union using its fully qualified names.</summary>
    private const string ReferenceSchema = $$"""
        {"type":"record","name":"sample","fields":[
          {"name":"v","type":{{Branches}}},
          {"name":"again","type":["left.Item","right.Item","left.Choice","right.Choice","left.Block","right.Block"]}
        ]}
        """;

    /// <summary>Record schema for independently encoded single-field payloads.</summary>
    private const string Schema = $$"""{"type":"record","name":"sample","fields":[{"name":"v","type":{{Branches}}}]}""";

    /// <summary>Union field name.</summary>
    private const string Field = "v";

    /// <summary>First enum branch index.</summary>
    private const int FirstEnum = 2;

    /// <summary>First fixed branch index.</summary>
    private const int FirstFixed = 4;

    /// <summary>Record payload value.</summary>
    private const int RecordValue = 7;

    /// <summary>Independent Avro bytes distinguish branches with identical CLR representations.</summary>
    /// <param name="branch">Zero-based selected branch.</param>
    /// <param name="hex">Independently encoded tag and value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, "000E")]
    [Arguments(1, "020E")]
    [Arguments(2, "0402")]
    [Arguments(3, "0602")]
    [Arguments(4, "08A1B2")]
    [Arguments(5, "0AA1B2")]
    public async Task NamedBranchesRetainTagsAndWireValues(int branch, string hex)
    {
        var expected = Convert.FromHexString(hex);
        await using var independent = AvroFixture.Open(Branches, expected);
        var read = await AvroFile.ReadAsync(independent, CancellationToken.None).SingleAsync();
        await AssertUnionAsync(read[Field], branch);

        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Field] = new AvroUnion(branch, Sample(branch)) }];
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, Schema, rows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        var bytes = output.ToArray();
        const int syncLength = 16;
        await Assert.That(Convert.ToHexString(bytes.AsSpan(bytes.Length - syncLength - expected.Length, expected.Length))).IsEqualTo(hex);
        output.Position = 0;
        var roundTrip = await AvroFile.ReadAsync(output, CancellationToken.None).SingleAsync();
        await AssertUnionAsync(roundTrip[Field], branch);
    }

    /// <summary>Fully qualified references retain distinct branch indices after decoding.</summary>
    /// <param name="branch">Selected branch of the original union.</param>
    /// <param name="referenced">Selected branch in the reference union.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(1, 0)]
    [Arguments(2, 3)]
    [Arguments(3, 2)]
    [Arguments(4, 5)]
    [Arguments(5, 4)]
    public async Task FullNameReferencesRemainDistinct(int branch, int referenced)
    {
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { [Field] = new AvroUnion(branch, Sample(branch)), ["again"] = new AvroUnion(referenced, Sample(referenced)) }];
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, ReferenceSchema, input.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        output.Position = 0;
        var row = await AvroFile.ReadAsync(output, CancellationToken.None).SingleAsync();
        await AssertUnionAsync(row[Field], branch);
        await AssertUnionAsync(row["again"], referenced);
    }

    /// <summary>Creates the same physical payload for each pair of names.</summary>
    /// <param name="branch">Selected branch.</param>
    /// <returns>Record, enum symbol, or fixed bytes.</returns>
    private static object Sample(int branch) => branch switch
    {
        < FirstEnum => new Dictionary<string, object?> { ["value"] = RecordValue },
        < FirstFixed => "B",
        _ => Convert.FromHexString("A1B2"),
    };

    /// <summary>Checks the tag and decoded physical payload.</summary>
    /// <param name="value">Decoded union wrapper.</param>
    /// <param name="branch">Expected branch index.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertUnionAsync(object? value, int branch)
    {
        var union = await Assert.That(value).IsTypeOf<AvroUnion>();
        await Assert.That(union.BranchIndex).IsEqualTo(branch);
        if (branch < FirstEnum)
        {
            var record = (IReadOnlyDictionary<string, object?>)union.Value!;
            await Assert.That(record["value"]).IsEqualTo(RecordValue);
        }
        else if (branch < FirstFixed)
        {
            await Assert.That(union.Value).IsEqualTo("B");
        }
        else
        {
            await Assert.That(Convert.ToHexString((byte[])union.Value!)).IsEqualTo("A1B2");
        }
    }
}
