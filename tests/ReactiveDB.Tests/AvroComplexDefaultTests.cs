// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks complex reader defaults and their per-record isolation.</summary>
public sealed class AvroComplexDefaultTests
{
    /// <summary>Number of input records.</summary>
    private const int RecordCount = 2;

    /// <summary>Expected final matrix value.</summary>
    private const int MatrixLast = 3;

    /// <summary>First map value.</summary>
    private const int MapFirst = 4;

    /// <summary>First nested record value.</summary>
    private const int RecordFirst = 6;

    /// <summary>First general union array value.</summary>
    private const int UnionFirst = 8;

    /// <summary>Mutation marker.</summary>
    private const int Changed = 99;

    /// <summary>Nested array field.</summary>
    private const string Matrix = "matrix";

    /// <summary>Map field.</summary>
    private const string Mapping = "mapping";

    /// <summary>Nested record field.</summary>
    private const string Config = "config";

    /// <summary>Array in the nested record.</summary>
    private const string Values = "values";

    /// <summary>General union field.</summary>
    private const string Choice = "choice";

    /// <summary>Default text value.</summary>
    private const string Seed = "seed";

    /// <summary>Writer schema with no complex fields.</summary>
    private const string Writer = """
        {"type":"record","name":"Data","fields":[{"name":"id","type":"int"}]}
        """;

    /// <summary>Reader schema supplying nested collection, record and union defaults.</summary>
    private const string Reader = """
        {"type":"record","name":"Data","fields":[
          {"name":"id","type":"int"},
          {"name":"matrix","type":{"type":"array","items":{"type":"array","items":"int"}},"default":[[1,2],[3]]},
          {"name":"mapping","type":{"type":"map","values":{"type":"array","items":"int"}},"default":{"a":[4,5]}},
          {"name":"config","type":{"type":"record","name":"Config","fields":[
            {"name":"label","type":"string"},{"name":"values","type":{"type":"array","items":"int"}}]},
            "default":{"label":"seed","values":[6,7]}},
          {"name":"choice","type":[{"type":"array","items":"int"},"null","string"],"default":[8,9]},
          {"name":"scalar","type":["string","null","int"],"default":"seed"},
          {"name":"nullable","type":["null","string"],"default":null}]}
        """;

    /// <summary>Every record receives independent physical defaults, including union payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComplexDefaultsAreIndependentAcrossRows()
    {
        IReadOnlyDictionary<string, object?>[] input =
        [
            new Dictionary<string, object?> { ["id"] = 1 },
            new Dictionary<string, object?> { ["id"] = RecordCount },
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Writer, input.ToAsyncEnumerable(), AvroCodec.None, 1, CancellationToken.None);
        stream.Position = 0;
        var rows = await AvroFile.ReadResolvedAsync(stream, Reader, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(RecordCount);
        await CheckMatrixAsync(rows[0], rows[1]);
        await CheckMapAndRecordAsync(rows[0], rows[1]);
        await CheckUnionsAsync(rows[0], rows[1]);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks nested array contents and mutation isolation.</summary>
    /// <param name="first">First record.</param>
    /// <param name="second">Second record.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckMatrixAsync(IReadOnlyDictionary<string, object?> first, IReadOnlyDictionary<string, object?> second)
    {
        var left = (object?[])first[Matrix]!;
        var right = (object?[])second[Matrix]!;
        await Assert.That(left.Length).IsEqualTo(RecordCount);
        await Assert.That(ReferenceEquals(left, right)).IsFalse();
        var leftInner = (object?[])left[0]!;
        var rightInner = (object?[])right[0]!;
        await Assert.That(ReferenceEquals(leftInner, rightInner)).IsFalse();
        await Assert.That(rightInner[0]).IsEqualTo(1);
        await Assert.That(rightInner[1]).IsEqualTo(RecordCount);
        await Assert.That(((object?[])right[1]!)[0]).IsEqualTo(MatrixLast);
        leftInner[0] = Changed;
        await Assert.That(rightInner[0]).IsEqualTo(1);
    }

    /// <summary>Checks map and record defaults and their nested arrays.</summary>
    /// <param name="first">First record.</param>
    /// <param name="second">Second record.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckMapAndRecordAsync(IReadOnlyDictionary<string, object?> first, IReadOnlyDictionary<string, object?> second)
    {
        var leftMap = (IReadOnlyDictionary<string, object?>)first[Mapping]!;
        var rightMap = (IReadOnlyDictionary<string, object?>)second[Mapping]!;
        await Assert.That(ReferenceEquals(leftMap, rightMap)).IsFalse();
        var leftItems = (object?[])leftMap["a"]!;
        var rightItems = (object?[])rightMap["a"]!;
        await Assert.That(ReferenceEquals(leftItems, rightItems)).IsFalse();
        leftItems[0] = Changed;
        await Assert.That(rightItems[0]).IsEqualTo(MapFirst);

        var leftRecord = (IReadOnlyDictionary<string, object?>)first[Config]!;
        var rightRecord = (IReadOnlyDictionary<string, object?>)second[Config]!;
        await Assert.That(ReferenceEquals(leftRecord, rightRecord)).IsFalse();
        await Assert.That(rightRecord["label"]).IsEqualTo(Seed);
        var leftValues = (object?[])leftRecord[Values]!;
        var rightValues = (object?[])rightRecord[Values]!;
        await Assert.That(ReferenceEquals(leftValues, rightValues)).IsFalse();
        leftValues[0] = Changed;
        await Assert.That(rightValues[0]).IsEqualTo(RecordFirst);
    }

    /// <summary>Checks first-branch union tags, nullable compatibility and payload isolation.</summary>
    /// <param name="first">First record.</param>
    /// <param name="second">Second record.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckUnionsAsync(IReadOnlyDictionary<string, object?> first, IReadOnlyDictionary<string, object?> second)
    {
        var left = (AvroUnion)first[Choice]!;
        var right = (AvroUnion)second[Choice]!;
        await Assert.That(left.BranchIndex).IsEqualTo(0);
        await Assert.That(right.BranchIndex).IsEqualTo(0);
        var leftItems = (object?[])left.Value!;
        var rightItems = (object?[])right.Value!;
        await Assert.That(ReferenceEquals(leftItems, rightItems)).IsFalse();
        leftItems[0] = Changed;
        await Assert.That(rightItems[0]).IsEqualTo(UnionFirst);
        await Assert.That(first["scalar"]).IsEqualTo(new AvroUnion(0, Seed));
        await Assert.That(second["scalar"]).IsEqualTo(new AvroUnion(0, Seed));
        await Assert.That(first["nullable"]).IsNull();
        await Assert.That(second["nullable"]).IsNull();
    }
}
