// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises compound ORC values through the public reader.</summary>
public sealed class OrcNestedTests
{
    /// <summary>Struct Kind.</summary>
    private const int StructKind = 12;

    /// <summary>List Kind.</summary>
    private const int ListKind = 10;

    /// <summary>Map Kind.</summary>
    private const int MapKind = 11;

    /// <summary>Union Kind.</summary>
    private const int UnionKind = 13;

    /// <summary>Int Kind.</summary>
    private const int IntKind = 3;

    /// <summary>Collection length stream.</summary>
    private const int LengthStream = 2;

    /// <summary>Second child index.</summary>
    private const int Second = 2;

    /// <summary>First Value.</summary>
    private const int FirstValue = 7;

    /// <summary>Other Value.</summary>
    private const int OtherValue = 9;

    /// <summary>Preserves nested structures and multiple root fields.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsNestedStructAndRootFields()
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1, IntKind], ["nested", "other"]), (StructKind, [Second], ["value"]), (IntKind, [], []), (IntKind, [], [])],
            [(Second, 1, [0xff, 0x0e]), (IntKind, 1, [0xff, 0x12])],
            [(0, 0), (0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        var nested = (IReadOnlyDictionary<string, object?>)rows[0]["nested"]!;
        await Assert.That(nested["value"]).IsEqualTo((object)FirstValue);
        await Assert.That(rows[0]["other"]).IsEqualTo((object)OtherValue);
    }

    /// <summary>Reads lists including empty lists and null children.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsListsWithNullChildren()
    {
        await using var stream = OrcFixture.Create(
            Second,
            [(StructKind, [1], ["v"]), (ListKind, [Second], []), (IntKind, [], [])],
            [(1, LengthStream, [0xfe, 0x02, 0x00]), (Second, 0, [0xff, 0x80]), (Second, 1, [0xff, 0x0e])],
            [(0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        var values = (object?[])rows[0]["v"]!;
        await Assert.That(values.Length).IsEqualTo(Second);
        await Assert.That(values[0]).IsEqualTo((object)FirstValue);
        await Assert.That(values[1]).IsNull();
        await Assert.That(((object?[])rows[1]["v"]!).Length).IsEqualTo(0);
    }

    /// <summary>Reads map keys and nullable values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsMapWithNullValue()
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1], ["v"]), (MapKind, [Second, IntKind], []), (IntKind, [], []), (IntKind, [], [])],
            [(1, LengthStream, [0xff, 0x01]), (Second, 1, [0xff, 0x0e]), (IntKind, 0, [0xff, 0x00])],
            [(0, 0), (0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        var map = (IReadOnlyDictionary<object, object?>)rows[0]["v"]!;
        await Assert.That(map.Count).IsEqualTo(1);
        await Assert.That(map[FirstValue]).IsNull();
    }

    /// <summary>Rejects missing map keys and duplicate map keys.</summary>
    /// <param name="nullKey">Whether the key is null.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsMalformedMapKeys(bool nullKey)
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1], ["v"]), (MapKind, [Second, IntKind], []), (IntKind, [], []), (IntKind, [], [])],
            [(1, LengthStream, [0xff, 0x02]), (Second, 0, [0xff, nullKey ? (byte)0 : (byte)0xc0]), (Second, 1, nullKey ? [] : [0xfe, 0x0e, 0x0e]), (IntKind, 1, [0xfe, 0x02, 0x04])],
            [(0, 0), (0, 0), (0, 0), (0, 0)]);
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Preserves the selected union tag and value.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsUnion()
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1], ["v"]), (UnionKind, [Second], []), (IntKind, [], [])],
            [(1, 1, [0xff, 0x00]), (Second, 1, [0xff, 0x02])],
            [(0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo(new OrcUnion(0, 1));
    }
}
