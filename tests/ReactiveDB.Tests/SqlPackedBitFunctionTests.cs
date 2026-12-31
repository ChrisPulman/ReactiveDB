// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises composition of SQL functions on packed bit values.</summary>
public sealed class SqlPackedBitFunctionTests
{
    /// <summary>The one-based position of a match crossing a byte boundary.</summary>
    private const int CrossBytePosition = 8;

    /// <summary>Composes creation, replacement and lookup without changing the source value.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SetBitPreservesSourceAndProducesTypedValue()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT bits AS original, SET_BIT(bits, 8, 1) AS changed, GET_BIT(bits, 8) AS before_bit, GET_BIT(SET_BIT(bits, 8, 1), 8) AS after_bit FROM (SELECT BITSTRING('1', 10) AS bits) AS t",
            CancellationToken.None).ToArrayAsync();

        var original = await Assert.That(rows[0]["original"]).IsTypeOf<BitString>();
        var changed = await Assert.That(rows[0]["changed"]).IsTypeOf<BitString>();
        await Assert.That(original!.ToString()).IsEqualTo("0000000001");
        await Assert.That(changed!.ToString()).IsEqualTo("0000000011");
        await Assert.That(rows[0]["before_bit"]).IsEqualTo(0);
        await Assert.That(rows[0]["after_bit"]).IsEqualTo(1);
    }

    /// <summary>Verifies shorthand and aggregate spellings preserve interior gaps.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ListAliases()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT LIST_BITSTRING([1, 3]) AS short_name, LIST_BITSTRING_AGG([1, 3]) AS full_name",
            CancellationToken.None).SingleAsync();
        var expected = BitString.Parse("101");
        await Assert.That(row["short_name"]).IsEqualTo(expected);
        await Assert.That(row["full_name"]).IsEqualTo(expected);
    }

    /// <summary>Finds typed and text patterns across packed byte boundaries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BitPositionSearchesMixedOperandsAcrossBytes()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT BIT_POSITION(CAST('110' AS BIT), "
            + "CAST('0000000110000000' AS BIT)) AS typed_match, "
            + "BIT_POSITION('110', "
            + "CAST('0000000110000000' AS BIT)) AS text_pattern, "
            + "BIT_POSITION(CAST('110' AS BIT), '0000000110000000') AS text_source, "
            + "BIT_POSITION(CAST('111' AS BIT), "
            + "CAST('0000000110000000' AS BIT)) AS missing, "
            + "BIT_POSITION(CAST('' AS BIT), "
            + "CAST('1' AS BIT)) AS empty_pattern",
            CancellationToken.None).ToArrayAsync();

        await Assert.That(rows[0]["typed_match"]).IsEqualTo(CrossBytePosition);
        await Assert.That(rows[0]["text_pattern"]).IsEqualTo(CrossBytePosition);
        await Assert.That(rows[0]["text_source"]).IsEqualTo(CrossBytePosition);
        await Assert.That(rows[0]["missing"]).IsEqualTo(0);
        await Assert.That(rows[0]["empty_pattern"]).IsEqualTo(1);
    }

    /// <summary>Decodes non-byte-aligned packed values with numeric left padding.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BinaryDecodersAcceptTypedValues()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT UNBIN(BITSTRING('100000001', 9)) AS decoded, FROM_BINARY(SET_BIT(CAST('100000000' AS BIT), 8, 1)) AS alias_value, UNBIN(CAST('' AS BIT)) AS empty_value",
            CancellationToken.None).ToArrayAsync();

        await Assert.That(Convert.ToHexString(((Blob)rows[0]["decoded"]!).Bytes)).IsEqualTo("0101");
        await Assert.That(Convert.ToHexString(((Blob)rows[0]["alias_value"]!).Bytes)).IsEqualTo("0101");
        await Assert.That(((Blob)rows[0]["empty_value"]!).Bytes.Length).IsEqualTo(0);
    }

    /// <summary>Propagates null through each packed bit function and argument position.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PackedFunctionsPropagateNulls()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT GET_BIT(CAST(NULL AS BIT), 0) AS get_source, "
            + "GET_BIT(CAST('1' AS BIT), NULL) AS get_index, "
            + "SET_BIT(CAST(NULL AS BIT), 0, 1) AS set_source, "
            + "SET_BIT(CAST('1' AS BIT), NULL, 1) AS set_index, "
            + "SET_BIT(CAST('1' AS BIT), 0, NULL) AS set_value, "
            + "BIT_POSITION(CAST(NULL AS BIT), "
            + "CAST('1' AS BIT)) AS position_pattern, "
            + "BIT_POSITION(CAST('1' AS BIT), "
            + "CAST(NULL AS BIT)) AS position_source, "
            + "BITSTRING(CAST(NULL AS BIT), 2) AS make_source, "
            + "BITSTRING(CAST('1' AS BIT), NULL) AS make_length, "
            + "UNBIN(CAST(NULL AS BIT)) AS decoded, "
            + "FROM_BINARY(CAST(NULL AS BIT)) AS alias_value",
            CancellationToken.None).ToArrayAsync();

        foreach (var value in rows[0].Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Rejects invalid arguments to operations on typed bit sequences.</summary>
    /// <param name="sql">The invalid query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT GET_BIT(CAST('1' AS BIT), -1)")]
    [Arguments("SELECT GET_BIT(CAST('1' AS BIT), 1)")]
    [Arguments("SELECT SET_BIT(CAST('1' AS BIT), 1, 0)")]
    [Arguments("SELECT SET_BIT(CAST('1' AS BIT), 0, 2)")]
    [Arguments("SELECT BITSTRING(CAST('11' AS BIT), 1)")]
    [Arguments("SELECT BIT_POSITION('2', CAST('1' AS BIT))")]
    [Arguments("SELECT BIT_POSITION(CAST('1' AS BIT), '2')")]
    public async Task InvalidPackedFunctionArgumentsThrow(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
