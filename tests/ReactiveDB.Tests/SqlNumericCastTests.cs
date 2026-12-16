// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises numeric SQL conversions and their failure behavior.</summary>
public sealed class SqlNumericCastTests
{
    /// <summary>Converts to each signed and unsigned integer width.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IntegerWidthsRetainValuesAndTypes()
    {
        const sbyte tiny = sbyte.MinValue;
        const short small = short.MinValue;
        const int integer = int.MaxValue;
        const long big = long.MaxValue;
        const byte unsignedTiny = byte.MaxValue;
        const ushort unsignedSmall = ushort.MaxValue;
        const uint unsignedInteger = uint.MaxValue;
        const ulong unsignedBig = ulong.MaxValue;
        const string sql = "SELECT CAST('-128' AS TINYINT) AS a, CAST('-32768' AS SMALLINT) AS b, "
            + "CAST('2147483647' AS INTEGER) AS c, CAST('9223372036854775807' AS BIGINT) AS d, "
            + "CAST('255' AS UTINYINT) AS e, CAST('65535' AS USMALLINT) AS f, "
            + "CAST('4294967295' AS UINTEGER) AS g, CAST('18446744073709551615' AS UBIGINT) AS h";
        var row = await ReadAsync(sql);
        await Assert.That(row["a"]).IsEqualTo(tiny);
        await Assert.That(row["b"]).IsEqualTo(small);
        await Assert.That(row["c"]).IsEqualTo(integer);
        await Assert.That(row["d"]).IsEqualTo(big);
        await Assert.That(row["e"]).IsEqualTo(unsignedTiny);
        await Assert.That(row["f"]).IsEqualTo(unsignedSmall);
        await Assert.That(row["g"]).IsEqualTo(unsignedInteger);
        await Assert.That(row["h"]).IsEqualTo(unsignedBig);
    }

    /// <summary>Rounds decimal halves away from zero when converting to an integer.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DecimalToIntegerRounding()
    {
        const int positive = 3;
        const int negative = -3;
        const string sql = "SELECT CAST(2.5 AS INTEGER) AS positive, CAST(-2.5 AS INTEGER) AS negative, "
            + "CAST(2.4 AS INTEGER) AS below_half";
        var row = await ReadAsync(sql);
        await Assert.That(row["positive"]).IsEqualTo(positive);
        await Assert.That(row["negative"]).IsEqualTo(negative);
        await Assert.That(row["below_half"]).IsEqualTo(positive - 1);
    }

    /// <summary>Propagates null and turns failed conversions into null.</summary>
    /// <param name="expression">The TRY_CAST expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("TRY_CAST(NULL AS INTEGER)")]
    [Arguments("TRY_CAST('invalid' AS INTEGER)")]
    [Arguments("TRY_CAST('128' AS TINYINT)")]
    [Arguments("TRY_CAST('-129' AS TINYINT)")]
    [Arguments("TRY_CAST('-1' AS UTINYINT)")]
    [Arguments("TRY_CAST('256' AS UTINYINT)")]
    [Arguments("TRY_CAST('9223372036854775808' AS BIGINT)")]
    [Arguments("TRY_CAST('18446744073709551616' AS UBIGINT)")]
    public async Task TryCastReturnsNullOnFailure(string expression)
    {
        var row = await ReadAsync($"SELECT {expression} AS value");
        await Assert.That(row["value"]).IsNull();
    }

    /// <summary>Parses scientific numeric text using invariant notation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ScientificNotation()
    {
        const int expected = 125;
        const string sql = "SELECT CAST('1.25e2' AS INTEGER) AS value";
        var row = await ReadAsync(sql);
        await Assert.That(row["value"]).IsEqualTo(expected);
    }

    /// <summary>Reads the single projected row.</summary>
    /// <param name="sql">SQL query.</param>
    /// <returns>The projected row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> ReadAsync(string sql) =>
        new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
}
