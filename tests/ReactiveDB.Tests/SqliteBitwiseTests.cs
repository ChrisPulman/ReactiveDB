// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite integer masks, shift distances and literal boundaries.</summary>
public sealed class SqliteBitwiseTests
{
    /// <summary>Shift counts reverse direction when negative and saturate at the word width.</summary>
    /// <param name="expression">Generated SQL expression.</param>
    /// <param name="expected">Expected signed storage value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("~0", -1L)]
    [Arguments("X'3135' & 7", 7L)]
    [Arguments("~x'202D343200FF'", 41L)]
    [Arguments("x'' | 1", 1L)]
    [Arguments("length(X'0000ff')", 3L)]
    [Arguments("X'FF' >> 1", 0L)]
    [Arguments("~0xffff_ffff_ffff_ffff", 0L)]
    [Arguments("0x8_000_000_000_000_000", long.MinValue)]
    [Arguments("0X0000FFFFFFFFFFFFFFFF", -1L)]
    [Arguments("-0xFFFFFFFFFFFFFFFF", 1L)]
    [Arguments("1 | 2 & 4", 0L)]
    [Arguments("3 << 2 + 1", 24L)]
    [Arguments("3 + 2 * 4 << 1 | 1", 23L)]
    [Arguments("1 << 63", long.MinValue)]
    [Arguments("1 << 64", 0L)]
    [Arguments("1 >> -64", 0L)]
    [Arguments("1 << -9223372036854775808", 0L)]
    [Arguments("-7 << -9223372036854775808", -1L)]
    [Arguments("-7 >> 64", -1L)]
    [Arguments("-7 >> 1", -4L)]
    [Arguments("-7 << -1", -4L)]
    [Arguments("8 >> -1", 16L)]
    [Arguments("8 << 0", 8L)]
    [Arguments("0xAB_CD & 0xff", 205L)]
    [Arguments("1_000 >> 3", 125L)]
    [Arguments("-9_223_372_036_854_775_808", long.MinValue)]
    [Arguments("1.2_5e0_2 & 255", 125L)]
    [Arguments("1e30 | 0", long.MaxValue)]
    [Arguments("-1e30 | 0", long.MinValue)]
    [Arguments("~2.9", -3L)]
    [Arguments("'12e2' | 0", 12L)]
    [Arguments("' -54.7' | 0", -54L)]
    [Arguments("'0xff' | 0", 0L)]
    [Arguments("'+123xx' | 0", 123L)]
    [Arguments("'' | 0", 0L)]
    [Arguments("'  \t\r\n' & -1", 0L)]
    [Arguments("'9223372036854775808' & -1", long.MaxValue)]
    [Arguments("'-9223372036854775809' & -1", long.MinValue)]
    [Arguments("'9223372036854775807' & -1", long.MaxValue)]
    [Arguments("'é' | 0", 0L)]
    [Arguments("1 || 2 & 7", 4L)]
    public async Task IntegerResults(string expression, long expected)
    {
        var evaluate = SqliteGeneratedExpression.Bind(expression, static _ => throw new InvalidOperationException());
        var value = evaluate(new(1, []));
        await Assert.That(value).IsTypeOf<long>();
        await Assert.That(value).IsEqualTo(expected);
    }

    /// <summary>Missing inputs produce SQL NULL even when masked with zero.</summary>
    /// <param name="expression">Generated expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("~NULL")]
    [Arguments("NULL & 0")]
    [Arguments("1 >> NULL")]
    public async Task NullOperands(string expression)
    {
        var evaluate = SqliteGeneratedExpression.Bind(expression, static _ => throw new InvalidOperationException());
        await Assert.That(evaluate(new(1, []))).IsNull();
    }

    /// <summary>Byte storage follows the decimal prefix rule without decoding the suffix.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryStorage()
    {
        const long expected = -42;
        var bytes = "  -42\0ignored"u8.ToArray();
        await Assert.That(SqliteBitwise.Integer(bytes)).IsEqualTo(expected);
        await Assert.That(SqliteBitwise.Integer(new Blob(bytes))).IsEqualTo(expected);
        await Assert.That(static () => SqliteBitwise.Integer(true)).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteBitwise.Apply("^", 1L, 1L)).Throws<NotSupportedException>();
    }

    /// <summary>Mutating a returned buffer must not change a subsequent evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BlobLiteralIsolation()
    {
        var evaluate = SqliteGeneratedExpression.Bind("X'01FF'", static _ => throw new InvalidOperationException());
        var row = new SqliteLogicalRow(1, []);
        var first = (byte[])evaluate(row)!;
        first[0] = 0;
        var second = (byte[])evaluate(row)!;
        await Assert.That(second[0]).IsEqualTo((byte)1);
        await Assert.That(second[1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks masked index lookup and virtual field migration on a SQLite-generated file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChannelLookupAndMigration()
    {
        const long channel = 5;
        const long inverse = -43;
        const long count = 4;
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(SqliteBitwiseFixture.Data(), false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var row = await source.SeekNamedIndexAsync("by_channel", [channel, 1L], token).SingleAsync();
        await Assert.That(row["inverted"]).IsEqualTo(inverse);
        await Assert.That(row["channel"]).IsEqualTo(channel);
        var database = new Database();
        var imported = await SqliteMigration.ImportTablesAsync(database, source, [], 1, token);
        await Assert.That(imported.Rows).IsEqualTo(count);
        var match = await database.Current.QuerySql("SELECT channel FROM devices WHERE id = 1", token).SingleAsync();
        await Assert.That(match["channel"]).IsEqualTo(channel);
    }

    /// <summary>Rejects malformed tokens and operators split by comments or whitespace.</summary>
    /// <param name="sql">Unsupported source text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("X'F'")]
    [Arguments("x'GG'")]
    [Arguments("1 < < 1")]
    [Arguments("1 >/* split */> 1")]
    [Arguments("1 ^ 3")]
    [Arguments("1__2")]
    [Arguments("1_")]
    [Arguments("0x")]
    [Arguments("0x_8")]
    [Arguments("0x11111111111111111")]
    [Arguments("-0x8000000000000000")]
    [Arguments(".")]
    public async Task RejectsInvalid(string sql) =>
        await Assert.That(() => SqliteGeneratedExpression.Bind(sql, static _ => static _ => null)).Throws<NotSupportedException>();
}
