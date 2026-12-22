// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks projected dictionary streams separated by unselected columns.</summary>
public sealed class OrcProjectionDictionaryTests
{
    /// <summary>ORC structure type.</summary>
    private const int StructKind = 12;

    /// <summary>ORC string type.</summary>
    private const int StringKind = 7;

    /// <summary>ORC integer type.</summary>
    private const int IntegerKind = 3;

    /// <summary>Second column identifier and length stream kind.</summary>
    private const int Second = 2;

    /// <summary>Third column identifier and dictionary stream kind.</summary>
    private const int Third = 3;

    /// <summary>Fourth column identifier and row count.</summary>
    private const int Fourth = 4;

    /// <summary>Retains nulls and dictionary indexes when paging projected rows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DictionaryProjectionWithOffset()
    {
        // The four logical values are red, null, blue, red. The omitted streams
        // sit between every pair of selected streams in the stripe.
        await using var stream = OrcFixture.Create(
            Fourth,
            [(StructKind, [1, Second, Third, Fourth], ["v", "x", "y", "z"]), (StringKind, [], []), (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], [])],
            [(1, 0, [0xff, 0xb0]), (Second, 1, [1, 0, 0x54]), (1, 1, [0xfd, 0, 1, 0]),
             (Third, 1, [1, 0, 0x56]), (1, Second, [0xfe, Third, Fourth]), (Fourth, 1, [1, 0, 0x58]), (1, Third, "redblue"u8.ToArray())],
            [(0, 0), (1, Second), (0, 0), (0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"], Offset = 1, Limit = Second }, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(Second);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsNull();
        await Assert.That(rows[1].Count).IsEqualTo(1);
        await Assert.That(rows[1]["v"]).IsEqualTo("blue");
    }
}
