// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compatibility between nullable pairs and singleton unions.</summary>
public sealed class AvroUnionCompatibilityTests
{
    /// <summary>Fixture value stored in integer branches.</summary>
    private const int Number = 37;

    /// <summary>Number of records in the fixture.</summary>
    private const int RecordCount = 2;

    /// <summary>Field with null first in a nullable pair.</summary>
    private const string NullFirst = "null_first";

    /// <summary>Field with null last in a nullable pair.</summary>
    private const string NullLast = "null_last";

    /// <summary>Singleton null branch field.</summary>
    private const string SingleNull = "single_null";

    /// <summary>Singleton integer branch field.</summary>
    private const string SingleInt = "single_int";

    /// <summary>Unwrapped integer field.</summary>
    private const string Plain = "plain";

    /// <summary>Schema containing both legacy nullable orders and two singleton unions.</summary>
    private const string Schema = """
        {"type":"record","name":"Compatibility","fields":[
          {"name":"null_first","type":["null","int"]},
          {"name":"null_last","type":["int","null"]},
          {"name":"single_null","type":["null"]},
          {"name":"single_int","type":["int"]},
          {"name":"plain","type":"int"}]}
        """;

    /// <summary>Both APIs keep nullable pairs untagged while singleton unions remain tagged.</summary>
    /// <param name="logical">Whether to write using the logical API.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullablePairsAndSingletonsRoundTrip(bool logical)
    {
        await using var stream = new MemoryStream();
        var records = Records();
        if (logical)
        {
            await AvroFile.WriteLogicalAsync(stream, Schema, records.ToAsyncEnumerable(), AvroCodec.None, 1, CancellationToken.None);
        }
        else
        {
            await AvroFile.WriteAsync(stream, Schema, records.ToAsyncEnumerable(), AvroCodec.None, 1, CancellationToken.None);
        }

        stream.Position = 0;
        await CheckAsync(await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync());
        stream.Position = 0;
        await CheckAsync(await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync());
    }

    /// <summary>Singletons reject untagged input even beside valid legacy nullable pairs.</summary>
    /// <param name="nullBranch">Whether to supply a raw null for the singleton null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SingletonRequiresTag(bool nullBranch)
    {
        var row = Row(Number, null);
        row[nullBranch ? SingleNull : SingleInt] = nullBranch ? null : Number;
        IReadOnlyDictionary<string, object?>[] records = [row];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, records.ToAsyncEnumerable(), AvroCodec.None, 1, CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>Creates records that exercise both branches of each nullable order.</summary>
    /// <returns>Fixture records.</returns>
    private static IReadOnlyDictionary<string, object?>[] Records() => [Row(Number, null), Row(null, Number)];

    /// <summary>Creates a record with untagged nullable values and tagged singletons.</summary>
    /// <param name="first">Null-first pair value.</param>
    /// <param name="last">Null-last pair value.</param>
    /// <returns>Fixture record.</returns>
    private static Dictionary<string, object?> Row(object? first, object? last) => new()
    {
        [NullFirst] = first,
        [NullLast] = last,
        [SingleNull] = new AvroUnion(0, null),
        [SingleInt] = new AvroUnion(0, Number),
        [Plain] = Number,
    };

    /// <summary>Checks nullable values and singleton wrappers in each decoded record.</summary>
    /// <param name="rows">Decoded records.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        await Assert.That(rows[0][NullFirst]).IsEqualTo(Number);
        await Assert.That(rows[0][NullLast]).IsNull();
        await Assert.That(rows[1][NullFirst]).IsNull();
        await Assert.That(rows[1][NullLast]).IsEqualTo(Number);
        foreach (var row in rows)
        {
            await Assert.That(row[SingleNull]).IsEqualTo(new AvroUnion(0, null));
            await Assert.That(row[SingleInt]).IsEqualTo(new AvroUnion(0, Number));
            await Assert.That(row[Plain]).IsEqualTo(Number);
        }
    }
}
