// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text, list and binary length functions.</summary>
public sealed class TextLengthTests
{
    /// <summary>Counts scalar characters independently from encoded bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Unicode()
    {
        const long three = 3;
        const long seven = 7;
        const long bits = 56;
        const string sql = "SELECT length('aé😀'), char_length('aé😀'), character_length('aé😀'), len('aé😀'), "
            + "strlen('aé😀'), bit_length('aé😀'), strlen(''), bit_length(''), strlen(NULL), bit_length(NULL)";
        await GroupingAssertions.CheckAsync(sql, [[three, three, three, three, seven, bits, 0L, 0L, null, null]]);
    }

    /// <summary>Counts every list element including null and the bytes of a blob.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsAndBinary()
    {
        const long two = 2;
        const string sql = "SELECT len([1,NULL]), char_length([1,NULL]), character_length([1,NULL]), "
            + "len([]), octet_length(CAST('AB' AS BLOB)), octet_length(CAST('' AS BLOB)), octet_length(NULL)";
        await GroupingAssertions.CheckAsync(sql, [[two, two, two, 0L, two, 0L, null]]);
    }

    /// <summary>Rejects invalid function arguments and unsupported operand types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "SELECT strlen([1])", "SELECT bit_length([1])", "SELECT octet_length('a')", "SELECT length(CAST('a' AS BLOB))", "SELECT strlen()", "SELECT bit_length('a','b')" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
