// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks safe translation of SQLite defaults to destination declarations.</summary>
public sealed class SqliteImportDefaultTests
{
    /// <summary>Destination real type.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Translates compatible literals after applying SQLite affinity.</summary>
    /// <param name="source">SQLite default SQL.</param>
    /// <param name="affinity">SQLite storage affinity.</param>
    /// <param name="type">Destination SQL type.</param>
    /// <param name="expected">Expected declaration suffix.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null, SqliteAffinity.Integer, "BIGINT", "")]
    [Arguments("NULL", SqliteAffinity.Integer, "BIGINT", " DEFAULT NULL")]
    [Arguments("((NULL))", SqliteAffinity.Integer, "BIGINT", " DEFAULT NULL")]
    [Arguments("(( - 0xA_B ))", SqliteAffinity.Integer, "BIGINT", " DEFAULT -171")]
    [Arguments("(1_000)", SqliteAffinity.Integer, "BIGINT", " DEFAULT 1000")]
    [Arguments("(( 'a)(' ))", SqliteAffinity.Text, "VARCHAR", " DEFAULT 'a)('")]
    [Arguments("(X'4142')", SqliteAffinity.Blob, "BLOB", " DEFAULT 'AB'")]
    [Arguments("null", SqliteAffinity.Text, "VARCHAR", " DEFAULT NULL")]
    [Arguments("42", SqliteAffinity.Integer, "BIGINT", " DEFAULT 42")]
    [Arguments("- 42", SqliteAffinity.Integer, "BIGINT", " DEFAULT -42")]
    [Arguments("+ 42", SqliteAffinity.Integer, "BIGINT", " DEFAULT 42")]
    [Arguments("'42'", SqliteAffinity.Integer, "BIGINT", " DEFAULT 42")]
    [Arguments("TRUE", SqliteAffinity.Integer, "BIGINT", " DEFAULT 1")]
    [Arguments("FALSE", SqliteAffinity.Integer, "BIGINT", " DEFAULT 0")]
    [Arguments("9223372036854775807", SqliteAffinity.Integer, "BIGINT", " DEFAULT 9223372036854775807")]
    [Arguments("-9223372036854775808", SqliteAffinity.Integer, "BIGINT", " DEFAULT -9223372036854775808")]
    [Arguments("1.25", SqliteAffinity.Real, DoubleType, " DEFAULT '1.25'")]
    [Arguments("2", SqliteAffinity.Integer, DoubleType, " DEFAULT '2'")]
    [Arguments("'hello'", SqliteAffinity.Text, "VARCHAR", " DEFAULT 'hello'")]
    [Arguments("'it''s safe'", SqliteAffinity.Text, "VARCHAR", " DEFAULT 'it''s safe'")]
    [Arguments("'x''); DROP TABLE items;--'", SqliteAffinity.Text, "VARCHAR", " DEFAULT 'x''); DROP TABLE items;--'")]
    [Arguments("42", SqliteAffinity.Text, "VARCHAR", " DEFAULT '42'")]
    [Arguments("X'4142'", SqliteAffinity.Blob, "BLOB", " DEFAULT 'AB'")]
    [Arguments("x'0001FF'", SqliteAffinity.Blob, "BLOB", " DEFAULT '\\x00\\x01\\xFF'")]
    public async Task CompatibleDefaults(string? source, SqliteAffinity affinity, string type, string expected) =>
        await Assert.That(SqliteImportDefault.Clause(Column(source, affinity), type)).IsEqualTo(expected);

    /// <summary>Only integers exactly representable as DOUBLE are emitted for a DOUBLE destination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleIntegerPrecisionBoundary()
    {
        const long exactlyRepresentable = 9_007_199_254_740_992L;
        const string inexact = "9007199254740993";
        var exact = exactlyRepresentable.ToString(CultureInfo.InvariantCulture);
        var rendered = ((double)exactlyRepresentable).ToString("R", CultureInfo.InvariantCulture);
        await Assert.That(SqliteImportDefault.Clause(Column(exact, SqliteAffinity.Integer), DoubleType)).IsEqualTo($" DEFAULT '{rendered}'");
        await Assert.That(SqliteImportDefault.Clause(Column(inexact, SqliteAffinity.Integer), DoubleType)).IsEqualTo(string.Empty);
        await Assert.That(SqliteImportDefault.Clause(Column("9223372036854775807", SqliteAffinity.Integer), DoubleType)).IsEqualTo(string.Empty);
    }

    /// <summary>Unsupported expressions, malformed tokens and incompatible stored values are omitted.</summary>
    /// <param name="source">Unsupported or incompatible SQLite default SQL.</param>
    /// <param name="affinity">SQLite storage affinity.</param>
    /// <param name="type">Destination type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CURRENT_TIMESTAMP", SqliteAffinity.Text, "VARCHAR")]
    [Arguments("(1 + 2)", SqliteAffinity.Integer, "BIGINT")]
    [Arguments("((abs(-7)))", SqliteAffinity.Integer, "BIGINT")]
    [Arguments("(1); SELECT (2)", SqliteAffinity.Integer, "BIGINT")]
    [Arguments("('safe' OR 'other')", SqliteAffinity.Text, "VARCHAR")]
    [Arguments("lower('A')", SqliteAffinity.Text, "VARCHAR")]
    [Arguments("'safe' OR 1=1", SqliteAffinity.Text, "VARCHAR")]
    [Arguments("'safe'; DROP TABLE t;--", SqliteAffinity.Text, "VARCHAR")]
    [Arguments("'unterminated", SqliteAffinity.Text, "VARCHAR")]
    [Arguments("X'ABC'", SqliteAffinity.Blob, "BLOB")]
    [Arguments("1e999", SqliteAffinity.Real, DoubleType)]
    [Arguments("9223372036854775808", SqliteAffinity.Integer, "BIGINT")]
    [Arguments("'text'", SqliteAffinity.Integer, "BIGINT")]
    [Arguments("1.5", SqliteAffinity.Real, "BIGINT")]
    [Arguments("'text'", SqliteAffinity.Text, DoubleType)]
    [Arguments("42", SqliteAffinity.Integer, "VARCHAR")]
    [Arguments("'text'", SqliteAffinity.Text, "BLOB")]
    [Arguments("X'41'", SqliteAffinity.Blob, "VARCHAR")]
    [Arguments("1", SqliteAffinity.Integer, "UNKNOWN")]
    public async Task UnsupportedDefaultsAreOmitted(string source, SqliteAffinity affinity, string type) =>
        await Assert.That(SqliteImportDefault.Clause(Column(source, affinity), type)).IsEqualTo(string.Empty);

    /// <summary>Builds column metadata without parsing untrusted default text as DDL.</summary>
    /// <param name="source">Raw SQLite default SQL.</param>
    /// <param name="affinity">Resolved SQLite affinity.</param>
    /// <returns>Fixture column.</returns>
    private static SqliteColumnInfo Column(string? source, SqliteAffinity affinity) =>
        new("value", string.Empty, affinity, 0, 0, 0, false, false, source);
}
