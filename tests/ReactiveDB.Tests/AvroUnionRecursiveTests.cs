// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named recursive references through general Avro unions.</summary>
public sealed class AvroUnionRecursiveTests
{
    /// <summary>Maximum nesting depth of records.</summary>
    private const int Limit = 64;

    /// <summary>Index of the null branch.</summary>
    private const int NullBranch = 0;

    /// <summary>Index of the integer branch.</summary>
    private const int IntegerBranch = 1;

    /// <summary>Index of the recursive record branch.</summary>
    private const int RecordBranch = 2;

    /// <summary>Integer payload at the end of a recursive chain.</summary>
    private const int IntegerPayload = 7;

    /// <summary>Encoded recursive branch index.</summary>
    private const byte EncodedRecordBranch = 4;

    /// <summary>Union referring to the enclosing named record.</summary>
    private const string UnionSchema = """["null","int","sample"]""";

    /// <summary>Record whose only field is the recursive general union.</summary>
    private const string Schema = """{"type":"record","name":"sample","fields":[{"name":"v","type":["null","int","sample"]}]}""";

    /// <summary>Round trips a recursive reference ending in a null or integer union branch.</summary>
    /// <param name="integerTerminator">Whether the last union contains an integer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecursiveBranchRoundTrip(bool integerTerminator)
    {
        var terminal = integerTerminator ? new AvroUnion(IntegerBranch, IntegerPayload) : new AvroUnion(NullBranch, null);
        IReadOnlyDictionary<string, object?> inner = Node(terminal);
        IReadOnlyDictionary<string, object?>[] rows = [Node(new(RecordBranch, inner))];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable());
        stream.Position = 0;
        var row = await AvroFile.ReadAsync(stream).SingleAsync();
        var link = (AvroUnion)row["v"]!;
        await Assert.That(link.BranchIndex).IsEqualTo(RecordBranch);
        var child = (IReadOnlyDictionary<string, object?>)link.Value!;
        var result = (AvroUnion)child["v"]!;
        await Assert.That(result.BranchIndex).IsEqualTo(terminal.BranchIndex);
        await Assert.That(result.Value).IsEqualTo(terminal.Value);
    }

    /// <summary>Reads independently encoded recursive records at and beyond the depth boundary.</summary>
    /// <param name="depth">Record count including the root.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(64)]
    [Arguments(65)]
    public async Task ReadsDepthBoundary(int depth)
    {
        var payload = new byte[depth];
        Array.Fill(payload, EncodedRecordBranch, 0, depth - 1);
        await using var stream = AvroFixture.Open(UnionSchema, payload);
        if (depth > Limit)
        {
            await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
            return;
        }

        var row = await AvroFile.ReadAsync(stream).SingleAsync();
        for (var i = 1; i < depth; i++)
        {
            var link = (AvroUnion)row["v"]!;
            await Assert.That(link.BranchIndex).IsEqualTo(RecordBranch);
            row = (IReadOnlyDictionary<string, object?>)link.Value!;
        }

        var terminal = (AvroUnion)row["v"]!;
        await Assert.That(terminal.BranchIndex).IsEqualTo(NullBranch);
        await Assert.That(terminal.Value).IsNull();
    }

    /// <summary>Writes recursive records at the boundary, treating each union as transparent.</summary>
    /// <param name="depth">Record count including the root.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(64)]
    [Arguments(65)]
    public async Task WritesDepthBoundary(int depth)
    {
        IReadOnlyDictionary<string, object?> row = Node(new(NullBranch, null));
        for (var i = 1; i < depth; i++)
        {
            row = Node(new(RecordBranch, row));
        }

        IReadOnlyDictionary<string, object?>[] rows = [row];
        await using var stream = new MemoryStream();
        if (depth > Limit)
        {
            await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable())).Throws<InvalidDataException>();
            return;
        }

        await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable());
        stream.Position = 0;
        var decoded = await AvroFile.ReadAsync(stream).SingleAsync();
        for (var i = 1; i < depth; i++)
        {
            decoded = (IReadOnlyDictionary<string, object?>)((AvroUnion)decoded["v"]!).Value!;
        }

        await Assert.That(((AvroUnion)decoded["v"]!).BranchIndex).IsEqualTo(NullBranch);
    }

    /// <summary>Creates one node with the specified union value.</summary>
    /// <param name="value">Union value.</param>
    /// <returns>Record containing the union.</returns>
    private static Dictionary<string, object?> Node(AvroUnion value) => new() { ["v"] = value };
}
