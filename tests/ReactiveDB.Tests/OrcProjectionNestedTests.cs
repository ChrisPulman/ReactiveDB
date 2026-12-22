// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises projection of compound ORC columns and their descendants.</summary>
public sealed class OrcProjectionNestedTests
{
    /// <summary>ValueName in the fixture.</summary>
    private const string ValueName = "value";

    /// <summary>FieldName in the fixture.</summary>
    private const string FieldName = "field";

    /// <summary>Structure type kind.</summary>
    private const int StructKind = 12;

    /// <summary>List type kind.</summary>
    private const int ListKind = 10;

    /// <summary>Map type kind.</summary>
    private const int MapKind = 11;

    /// <summary>Integer type kind.</summary>
    private const int IntKind = 3;

    /// <summary>First nested child column.</summary>
    private const int Child = 2;

    /// <summary>Second nested child column.</summary>
    private const int OtherChild = 3;

    /// <summary>Column following the selected descendants.</summary>
    private const int Skipped = 4;

    /// <summary>Column following map descendants.</summary>
    private const int MapSkipped = 5;

    /// <summary>Collection length stream kind.</summary>
    private const int LengthStream = 2;

    /// <summary>Expected first integer.</summary>
    private const int FirstValue = 7;

    /// <summary>Expected second integer.</summary>
    private const int OtherValue = 9;

    /// <summary>Number of fields in the projected structure.</summary>
    private const int StructFieldCount = 2;

    /// <summary>Retains every field of a projected struct while skipping a malformed sibling.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectsStructDescendants()
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1, Skipped], [FieldName, "bad"]), (StructKind, [Child, OtherChild], ["first", "other"]), (IntKind, [], []), (IntKind, [], []), (IntKind, [], [])],
            [(Child, 1, [0xff, 0x0e]), (OtherChild, 1, [0xff, 0x12]), (Skipped, 1, [0xff])],
            [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = [FieldName] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        var nested = (IReadOnlyDictionary<string, object?>)rows[0][FieldName]!;
        await Assert.That(nested.Count).IsEqualTo(StructFieldCount);
        await Assert.That(nested["first"]).IsEqualTo((object)FirstValue);
        await Assert.That(nested["other"]).IsEqualTo((object)OtherValue);
    }

    /// <summary>Retains structures inside a projected list.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectsListDescendants()
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1, Skipped], [FieldName, "bad"]), (ListKind, [Child], []), (StructKind, [OtherChild], [ValueName]), (IntKind, [], []), (IntKind, [], [])],
            [(1, LengthStream, [0xff, 0x01]), (OtherChild, 1, [0xff, 0x0e]), (Skipped, 1, [0xff])],
            [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = [FieldName] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        var values = (object?[])rows[0][FieldName]!;
        await Assert.That(values.Length).IsEqualTo(1);
        var nested = (IReadOnlyDictionary<string, object?>)values[0]!;
        await Assert.That(nested[ValueName]).IsEqualTo((object)FirstValue);
    }

    /// <summary>Retains keys and nested values inside a projected map.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectsMapDescendants()
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1, MapSkipped], [FieldName, "bad"]), (MapKind, [Child, OtherChild], []), (IntKind, [], []), (StructKind, [Skipped], [ValueName]), (IntKind, [], []), (IntKind, [], [])],
            [(1, LengthStream, [0xff, 0x01]), (Child, 1, [0xff, 0x0e]), (Skipped, 1, [0xff, 0x12]), (MapSkipped, 1, [0xff])],
            [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = [FieldName] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        var map = (IReadOnlyDictionary<object, object?>)rows[0][FieldName]!;
        await Assert.That(map.Count).IsEqualTo(1);
        var nested = (IReadOnlyDictionary<string, object?>)map[FirstValue]!;
        await Assert.That(nested[ValueName]).IsEqualTo((object)OtherValue);
    }
}
