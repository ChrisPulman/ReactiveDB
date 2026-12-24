// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal and case-sensitive ORC projection path segments.</summary>
public sealed class OrcFieldNamesTests
{
    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer type kind.</summary>
    private const int IntKind = 3;

    /// <summary>Nested struct column index.</summary>
    private const int NestedColumn = 2;

    /// <summary>Lowercase field column index.</summary>
    private const int LowerColumn = 3;

    /// <summary>Uppercase field column index.</summary>
    private const int UpperColumn = 4;

    /// <summary>Empty-name field column index.</summary>
    private const int EmptyColumn = 5;

    /// <summary>Value in the literal dotted root field.</summary>
    private const int DottedValue = 7;

    /// <summary>Value in the lowercase child.</summary>
    private const int LowerValue = 9;

    /// <summary>Value in the uppercase child.</summary>
    private const int UpperValue = 11;

    /// <summary>Value in the empty-name child.</summary>
    private const int EmptyValue = 13;

    /// <summary>Root structure name.</summary>
    private const string Device = "device";

    /// <summary>Literal dotted root field name.</summary>
    private const string Dotted = "device.x";

    /// <summary>Lowercase and uppercase children are different names.</summary>
    private const string Lower = "x";

    /// <summary>Uppercase child name.</summary>
    private const string Upper = "X";

    /// <summary>Distinguishes dotted root names from multi-segment paths, preserving request order and empty names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralSegmentsAndCase()
    {
        var options = new OrcReadOptions { FieldPaths = [[Device, Upper], [Dotted], [Device, Lower], [Device, string.Empty]] };
        await using var stream = Fixture();
        var rows = await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await CheckAsync(rows[0]);
        await using var batchStream = Fixture();
        var batches = await OrcFile.ReadBatchesAsync(batchStream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].RowCount).IsEqualTo(1);
        var nested = (IReadOnlyDictionary<string, object?>)batches[0].GetColumn(0).ToArray()[0]!;
        await CheckNestedAsync(nested);
        await Assert.That(batches[0].GetColumn(1).ToArray()[0]).IsEqualTo((object)DottedValue);
    }

    /// <summary>Missing or wrongly cased paths fail during enumeration even with a zero row limit.</summary>
    /// <param name="first">First literal path segment.</param>
    /// <param name="second">Second literal path segment.</param>
    /// <param name="limit">Maximum output rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("device", "missing", 0)]
    [Arguments("device", "missing", 1)]
    [Arguments("Device", "x", 0)]
    [Arguments("device", "x.y", 0)]
    [Arguments("device", "xx", 0)]
    [Arguments("device.x", "x", 0)]
    public async Task MissingAndScalarPathsFail(string first, string second, long limit)
    {
        var options = new OrcReadOptions { FieldPaths = [[first, second]], Limit = limit };
        await using var rowStream = Fixture();
        await Assert.That(async () => await OrcFile.ReadAsync(rowStream, options, CancellationToken.None).ToArrayAsync())
            .Throws<KeyNotFoundException>();
        await using var batchStream = Fixture();
        await Assert.That(async () => await OrcFile.ReadBatchesAsync(batchStream, options, CancellationToken.None).ToArrayAsync())
            .Throws<KeyNotFoundException>();
    }

    /// <summary>Checks the root projection and dotted value.</summary>
    /// <param name="row">Projected row.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?> row)
    {
        string[] expectedNames = [Device, Dotted];
        await Assert.That(new List<string>(row.Keys)).IsEquivalentTo(expectedNames, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(row[Dotted]).IsEqualTo((object)DottedValue);
        await CheckNestedAsync((IReadOnlyDictionary<string, object?>)row[Device]!);
    }

    /// <summary>Checks distinct nested names and first-request order.</summary>
    /// <param name="nested">Projected nested structure.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckNestedAsync(IReadOnlyDictionary<string, object?> nested)
    {
        string[] expectedNames = [Upper, Lower, string.Empty];
        await Assert.That(new List<string>(nested.Keys)).IsEquivalentTo(expectedNames, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(nested[Upper]).IsEqualTo((object)UpperValue);
        await Assert.That(nested[Lower]).IsEqualTo((object)LowerValue);
        await Assert.That(nested[string.Empty]).IsEqualTo((object)EmptyValue);
    }

    /// <summary>Builds an independent one-row ORC file with ambiguous-looking literal names.</summary>
    /// <returns>Readable ORC stream.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture() => OrcFixture.Create(
        1,
        [
            (StructKind, [1, NestedColumn], [Dotted, Device]),
            (IntKind, [], []),
            (StructKind, [LowerColumn, UpperColumn, EmptyColumn], [Lower, Upper, string.Empty]),
            (IntKind, [], []),
            (IntKind, [], []),
            (IntKind, [], []),
        ],
        [(1, 1, [0xff, 0x0e]), (LowerColumn, 1, [0xff, 0x12]), (UpperColumn, 1, [0xff, 0x16]), (EmptyColumn, 1, [0xff, 0x1a])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
