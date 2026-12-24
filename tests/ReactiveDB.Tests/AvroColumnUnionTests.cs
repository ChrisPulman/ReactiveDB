// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks projected indexed reads validate skipped union tags and retain selected nullable nested values.</summary>
public sealed class AvroColumnUnionTests
{
    /// <summary>General union null branch ordinal.</summary>
    private const int NullBranch = 2;

    /// <summary>Nested selected scalar.</summary>
    private const int Value = 7;

    /// <summary>Valid skipped branches do not disturb selected nested or null values.</summary>
    /// <param name="general">Whether the skipped union has three branches.</param>
    /// <param name="branch">Selected skipped branch.</param>
    /// <param name="nullSelected">Whether the retained field is null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 0, false)]
    [Arguments(false, 1, true)]
    [Arguments(true, 0, false)]
    [Arguments(true, 1, false)]
    [Arguments(true, NullBranch, true)]
    public async Task ValidSkippedUnionBranchesPreserveSelectedValueAsync(bool general, int branch, bool nullSelected)
    {
        await using var stream = await OpenAsync(general, branch, nullSelected);
        var index = await AvroFile.ReadIndexAsync(stream);
        var row = await AvroFile.ReadColumnsAsync(stream, index, ["keep"], CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1);
        if (nullSelected)
        {
            await Assert.That(row["keep"]).IsNull();
            return;
        }

        var nested = (IReadOnlyDictionary<string, object?>)row["keep"]!;
        await Assert.That(nested["x"]).IsEqualTo(Value);
    }

    /// <summary>Invalid skipped tags fail both full projected and projected range enumeration.</summary>
    /// <param name="general">Whether a general union is used.</param>
    /// <param name="negative">Whether the invalid tag is negative.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task InvalidSkippedTagsAreRejectedAsync(bool general, bool negative)
    {
        await using var source = await OpenAsync(general, 0, false);
        var index = await AvroFile.ReadIndexAsync(source);
        var bytes = source.ToArray();
        const byte invalidPair = 4;
        const byte invalidGeneral = 6;
        bytes[checked((int)index.Blocks[0].PayloadOffset)] = (negative, general) switch
        {
            (true, _) => 1,
            (_, true) => invalidGeneral,
            _ => invalidPair,
        };
        await using var mutated = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadColumnsAsync(mutated, index, ["keep"]).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(async () => await AvroFile.ReadRangeColumnsAsync(mutated, index, 0, 1, ["keep"]).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(mutated.CanRead).IsTrue();
    }

    /// <summary>Creates an uncompressed record whose first datum is the union tag under test.</summary>
    /// <param name="general">Whether to use an explicitly tagged three-branch union.</param>
    /// <param name="branch">Valid skipped branch ordinal.</param>
    /// <param name="nullSelected">Whether the retained value is null.</param>
    /// <returns>Writer output positioned at its beginning.</returns>
    private static async Task<MemoryStream> OpenAsync(bool general, int branch, bool nullSelected)
    {
        var union = general ? "[\"int\",\"string\",\"null\"]" : "[\"null\",\"string\"]";
        var schema = "{\"type\":\"record\",\"name\":\"Root\",\"fields\":[{\"name\":\"skip\",\"type\":" + union
            + "},{\"name\":\"keep\",\"type\":[\"null\",{\"type\":\"record\",\"name\":\"Child\",\"fields\":[{\"name\":\"x\",\"type\":\"int\"}]}]}]}";
        var pair = branch == 0 ? null : "text";
        object? payload = general
            ? new AvroUnion(branch, branch switch { 0 => Value, 1 => "text", _ => null })
            : pair;
        object? selected = nullSelected ? null : new Dictionary<string, object?> { ["x"] = Value };
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["skip"] = payload, ["keep"] = selected }];
        var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
