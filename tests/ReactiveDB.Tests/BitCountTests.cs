// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer bit counts at each supported width.</summary>
public sealed class BitCountTests
{
    /// <summary>Checks signed and unsigned conversions, null and sparse values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerWidths()
    {
        const sbyte byteBits = 8;
        const sbyte shortBits = 16;
        const sbyte integerBits = 32;
        const sbyte longBits = 64;
        const sbyte two = 2;
        const string sql = "SELECT bit_count(CAST(-1 AS TINYINT)), bit_count(CAST(255 AS UTINYINT)), "
            + "bit_count(CAST(-1 AS SMALLINT)), bit_count(CAST(65535 AS USMALLINT)), "
            + "bit_count(CAST(-1 AS INTEGER)), bit_count(CAST(4294967295 AS UINTEGER)), "
            + "bit_count(CAST(-1 AS BIGINT)), bit_count(CAST('18446744073709551615' AS UBIGINT)), "
            + "bit_count(0), bit_count(5), bit_count(NULL)";
        await GroupingAssertions.CheckAsync(sql, [[byteBits, byteBits, shortBits, shortBits, integerBits, integerBits, longBits, longBits, (sbyte)0, two, null]]);
    }

    /// <summary>Rejects values outside the integral domain and invalid arity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "SELECT bit_count('x')", "SELECT bit_count(1.5)", "SELECT bit_count()", "SELECT bit_count(1,2)" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
