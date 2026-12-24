// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises snapshots of nested ORC projection paths.</summary>
public sealed class OrcFieldSnapshotTests
{
    /// <summary>Projected struct name.</summary>
    private const string Field = "field";

    /// <summary>First struct child name.</summary>
    private const string First = "first";

    /// <summary>Second struct child name.</summary>
    private const string Other = "other";

    /// <summary>Projected scalar name.</summary>
    private const string Id = "id";

    /// <summary>Invalid name used after creating the read.</summary>
    private const string Missing = "missing";

    /// <summary>Expected root field order.</summary>
    private const string RootOrder = "field,id";

    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer kind.</summary>
    private const int IntKind = 3;

    /// <summary>First struct child column.</summary>
    private const int FirstChild = 2;

    /// <summary>Second struct child column.</summary>
    private const int OtherChild = 3;

    /// <summary>Scalar column.</summary>
    private const int IdColumn = 4;

    /// <summary>Expected first child value.</summary>
    private const int FirstValue = 7;

    /// <summary>Expected second child value.</summary>
    private const int OtherValue = 9;

    /// <summary>Expected scalar value.</summary>
    private const int IdValue = 42;

    /// <summary>Expected number of nested fields.</summary>
    private const int FieldCount = 2;

    /// <summary>Number of times the same read is enumerated.</summary>
    private const int EnumerationCount = 2;

    /// <summary>Both read APIs retain the original outer and inner path lists across enumerations.</summary>
    /// <param name="batches">Whether to exercise the batch API.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CapturesPathsAtCallTime(bool batches)
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1, IdColumn], [Field, Id]), (StructKind, [FirstChild, OtherChild], [First, Other]), (IntKind, [], []), (IntKind, [], []), (IntKind, [], [])],
            [(FirstChild, 1, [0xff, 0x0e]), (OtherChild, 1, [0xff, 0x12]), (IdColumn, 1, [0xff, 0x54])],
            [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
        List<string> otherPath = [Field, Other];
        List<string> idPath = [Id];
        List<string> firstPath = [Field, First];
        List<IReadOnlyList<string>> paths = [otherPath, idPath, firstPath];
        var options = new OrcReadOptions { FieldPaths = paths };
        var rows = batches ? null : OrcFile.ReadAsync(stream, options, CancellationToken.None);
        var groups = batches ? OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None) : null;

        otherPath[0] = Missing;
        idPath.Clear();
        firstPath[1] = Missing;
        paths.Clear();
        paths.Add([Missing]);

        for (var iteration = 0; iteration < EnumerationCount; iteration++)
        {
            stream.Position = 0;
            if (batches)
            {
                var batch = await groups!.SingleAsync();
                await Assert.That(batch.RowCount).IsEqualTo(1);
                await Assert.That(string.Join(",", batch.FieldNames)).IsEqualTo(RootOrder);
                await AssertNestedAsync((IReadOnlyDictionary<string, object?>)batch.GetColumn(0).ToArray()[0]!);
                await Assert.That(batch.GetColumn(1).ToArray()[0]).IsEqualTo((object)IdValue);
            }
            else
            {
                var row = await rows!.SingleAsync();
                await Assert.That(string.Join(",", row.Keys)).IsEqualTo(RootOrder);
                await AssertNestedAsync((IReadOnlyDictionary<string, object?>)row[Field]!);
                await Assert.That(row[Id]).IsEqualTo((object)IdValue);
            }

            otherPath.Clear();
            idPath.Add(Missing);
            firstPath.Clear();
            paths.Clear();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks the selected nested fields and their original request order.</summary>
    /// <param name="nested">Projected structure.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertNestedAsync(IReadOnlyDictionary<string, object?> nested)
    {
        await Assert.That(nested.Count).IsEqualTo(FieldCount);
        await Assert.That(string.Join(",", nested.Keys)).IsEqualTo("other,first");
        await Assert.That(nested[Other]).IsEqualTo((object)OtherValue);
        await Assert.That(nested[First]).IsEqualTo((object)FirstValue);
    }
}
