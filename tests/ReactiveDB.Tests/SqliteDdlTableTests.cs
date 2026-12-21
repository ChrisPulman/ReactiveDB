// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite table definition parsing and rejection of ambiguous schemas.</summary>
public sealed class SqliteDdlTableTests
{
    /// <summary>Checks table headers, quoting, column splitting and trailing options.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsesTableDefinitions()
    {
        const string expectedName = "items";
        const int expectedColumnCount = 2;
        foreach (var header in new[] { "CREATE TABLE", "create temp table if not exists", "CREATE TEMPORARY TABLE", "CREATE TABLE IF NOT EXISTS" })
        {
            foreach (var name in new[] { "items", "\"items\"", "[items]", "`items`" })
            {
                var table = SqliteDdlTable.Parse($"{header} {name} (id INTEGER, value TEXT DEFAULT 'a,b');");
                await Assert.That(table.Name).IsEqualTo(expectedName);
                await Assert.That(table.Columns.Length).IsEqualTo(expectedColumnCount);
                await Assert.That(table.Key.Length).IsEqualTo(0);
                await Assert.That(table.WithoutRowId).IsFalse();
                await Assert.That(table.Strict).IsFalse();
            }
        }
    }

    /// <summary>Checks either order of supported SQLite table options.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsesOptionsAndCompositeKey()
    {
        const int expectedKeyCount = 2;
        foreach (var options in new[] { "WITHOUT ROWID, STRICT", "STRICT, WITHOUT ROWID" })
        {
            var table = SqliteDdlTable.Parse($"CREATE TABLE items (a INTEGER, b TEXT, CONSTRAINT pk PRIMARY KEY (b, a)) {options};");
            await Assert.That(table.WithoutRowId).IsTrue();
            await Assert.That(table.Strict).IsTrue();
            await Assert.That(table.Key.Length).IsEqualTo(expectedKeyCount);
            await Assert.That(table.Key[0]).IsEqualTo("b");
            await Assert.That(table.Key[1]).IsEqualTo("a");
        }

        await Assert.That(SqliteDdlTable.Parse("CREATE TABLE t (id INT, PRIMARY KEY (id DESC))").Key[0]).IsEqualTo("id");
        await Assert.That(SqliteDdlTable.Parse("CREATE TABLE t (id INTEGER) STRICT").Strict).IsTrue();
        await Assert.That(SqliteDdlTable.Parse("CREATE TABLE t (id INTEGER PRIMARY KEY) WITHOUT ROWID").WithoutRowId).IsTrue();
    }

    /// <summary>Checks rejection of unsupported table creation forms.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsUnsupportedDefinitions()
    {
        await Assert.That(static () => SqliteDdlTable.Parse("CREATE VIRTUAL TABLE t USING fts5(value)")).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteDdlTable.Parse("CREATE TABLE t AS SELECT 1")).Throws<NotSupportedException>();
        await Assert.That(SqliteDdlTable.Parse("CREATE TABLE main.t (id INTEGER, UNIQUE (id))").Name).IsEqualTo("t");
    }

    /// <summary>Checks malformed headers, declarations, keys and unsupported trailing options.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMalformedDefinitions()
    {
        foreach (var sql in new[]
        {
            string.Empty, "CREATE TABLE t (", "CREATE", "CREATE INDEX t (id)", "CREATE TABLE", "CREATE TABLE IF t (id INT)",
            "CREATE TABLE t", "CREATE TABLE t ()", "CREATE TABLE t (id INT", "CREATE TABLE t (id INT,)",
            "CREATE TABLE t (,id INT)", "CREATE TABLE t (id INT) UNKNOWN", "CREATE TABLE t (id INT) WITHOUT",
            "CREATE TABLE t (id INT) WITHOUT VALUE", "CREATE TABLE t (id INT) STRICT STRICT",
            "CREATE TABLE t (id INT) STRICT,", "CREATE TABLE main.",
            "CREATE TABLE (id INT)", "CREATE TABLE t (PRIMARY KEY (id))",
            "CREATE TABLE t (id INT) WITHOUT ROWID, WITHOUT ROWID", "CREATE TABLE t (id INT); garbage",
            "CREATE TABLE t (id INT, PRIMARY KEY ())", "CREATE TABLE t (id INT, PRIMARY KEY (id), PRIMARY KEY (id))",
            "CREATE TABLE t (id INT, PRIMARY KEY (id + 1))",
        })
        {
            await Assert.That(() => SqliteDdlTable.Parse(sql)).Throws<InvalidDataException>();
        }
    }
}
