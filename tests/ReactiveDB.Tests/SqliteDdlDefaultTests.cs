// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inert defaults used for columns absent from older SQLite records.</summary>
public sealed class SqliteDdlDefaultTests
{
    /// <summary>Preserves implicit and explicit null defaults.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NullDefaults()
    {
        await Assert.That(SqliteDdlDefault.Read(null, SqliteAffinity.Any)).IsNull();
        await Assert.That(SqliteDdlDefault.Read(" nUlL ", SqliteAffinity.Text)).IsNull();
    }

    /// <summary>Applies affinity to decimal literals and Boolean keywords.</summary>
    /// <param name="sql">Literal SQL.</param>
    /// <param name="affinity">Declared affinity.</param>
    /// <param name="expected">Expected stored value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("TRUE", SqliteAffinity.Any, 1L)]
    [Arguments("false", SqliteAffinity.Blob, 0L)]
    [Arguments("+ 42", SqliteAffinity.Integer, 42L)]
    [Arguments("(1)", SqliteAffinity.Integer, 1L)]
    [Arguments("(( - 0xA_B ))", SqliteAffinity.Integer, -171L)]
    [Arguments("(1_000)", SqliteAffinity.Integer, 1000L)]
    [Arguments("(('a)('))", SqliteAffinity.Text, "a)(")]
    [Arguments("0xA_B", SqliteAffinity.Integer, 171L)]
    [Arguments("+ 0xFF", SqliteAffinity.Integer, 255L)]
    [Arguments("- 0xFF", SqliteAffinity.Integer, -255L)]
    [Arguments("0xffffffffffffffff", SqliteAffinity.Integer, -1L)]
    [Arguments("0x8000000000000000", SqliteAffinity.Integer, long.MinValue)]
    [Arguments("1_000", SqliteAffinity.Integer, 1000L)]
    [Arguments("-1_000", SqliteAffinity.Integer, -1000L)]
    [Arguments("1.2_5e0_2", SqliteAffinity.Integer, 125L)]
    [Arguments("'1_000'", SqliteAffinity.Integer, "1_000")]
    [Arguments("'0xFF'", SqliteAffinity.Integer, "0xFF")]
    [Arguments("- 42", SqliteAffinity.Numeric, -42L)]
    [Arguments("42", SqliteAffinity.Real, 42D)]
    [Arguments("1.5", SqliteAffinity.Any, 1.5D)]
    [Arguments("2.0", SqliteAffinity.Numeric, 2L)]
    [Arguments("' 12 '", SqliteAffinity.Integer, 12L)]
    [Arguments("'word'", SqliteAffinity.Numeric, "word")]
    [Arguments("12", SqliteAffinity.Text, "12")]
    [Arguments("2.0", SqliteAffinity.Text, "2.0")]
    [Arguments("1.5", SqliteAffinity.Text, "1.5")]
    [Arguments("1e30", SqliteAffinity.Text, "1E+30")]
    [Arguments("'it''s'", SqliteAffinity.Text, "it's")]
    [Arguments("''", SqliteAffinity.Any, "")]
    [Arguments("-9223372036854775808", SqliteAffinity.Integer, long.MinValue)]
    [Arguments("9223372036854775808", SqliteAffinity.Numeric, 9223372036854775808D)]
    [Arguments("-1e30", SqliteAffinity.Numeric, -1e30D)]
    [Arguments("1e999", SqliteAffinity.Real, double.PositiveInfinity)]
    public async Task LiteralAffinity(string sql, object affinity, object expected) =>
        await Assert.That(SqliteDdlDefault.Read(sql, (SqliteAffinity)affinity)).IsEqualTo(expected);

    /// <summary>Preserves blob bytes under text and numeric affinities.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BlobDefaults()
    {
        const byte first = 0;
        const byte second = 255;
        byte[] expected = [first, second];
        await Assert.That((byte[])SqliteDdlDefault.Read("X'00FF'", SqliteAffinity.Text)!).IsEquivalentTo(expected);
        await Assert.That((byte[])SqliteDdlDefault.Read("x''", SqliteAffinity.Numeric)!).IsEmpty();
    }

    /// <summary>Rejects expressions, function calls, and malformed literals.</summary>
    /// <param name="sql">Unsupported SQL.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("'")]
    [Arguments("'abc")]
    [Arguments("'a' trailing")]
    [Arguments("'a''")]
    [Arguments("X'0'")]
    [Arguments("x'zz'")]
    [Arguments("x'00")]
    [Arguments("xyz")]
    [Arguments("x00")]
    [Arguments("CURRENT_TIMESTAMP")]
    [Arguments("random()")]
    [Arguments("()")]
    [Arguments("((1)")]
    [Arguments("(1))")]
    [Arguments("((1) + (2))")]
    [Arguments("(1); SELECT (2)")]
    [Arguments("1+2")]
    [Arguments("+")]
    [Arguments("..1")]
    [Arguments("1__2")]
    [Arguments("0x1_")]
    [Arguments("-0x8000000000000000")]
    [Arguments("+0xFF + 1")]
    public async Task RejectUnsupported(string sql) =>
        await Assert.That(() => SqliteDdlDefault.Read(sql, SqliteAffinity.Any)).Throws<NotSupportedException>();
}
