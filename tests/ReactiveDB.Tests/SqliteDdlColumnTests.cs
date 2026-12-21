// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite column declarations independently of table parsing.</summary>
public sealed class SqliteDdlColumnTests
{
    /// <summary>The SQLite integer type.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Preserves decoded names and multiword parameterized types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NamesAndTypes()
    {
        await Check("\"odd name\" DOUBLE PRECISION", "odd name", "DOUBLE PRECISION");
        await Check("[amount] DECIMAL(10,2)", "amount", "DECIMAL ( 10 , 2 )");
        await Check("`plain`", "plain", string.Empty);
        await Check("x custom((a),b)", "x", "custom ( ( a ) , b )");
    }

    /// <summary>Reads inline constraints and skips nested checks and foreign key clauses.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Constraints()
    {
        await Check("id INTEGER PRIMARY KEY DESC NOT NULL", "id", IntegerType, true, true, true);
        await Check("id INTEGER PRIMARY KEY ASC AUTOINCREMENT", "id", IntegerType, primaryKey: true);
        await Check("id INTEGER PRIMARY KEY", "id", IntegerType, primaryKey: true);
        await Check("x TEXT CONSTRAINT required NOT NULL ON CONFLICT FAIL UNIQUE COLLATE nocase CHECK ((x IS NOT NULL))", "x", "TEXT", notNull: true);
        await Check("x INTEGER REFERENCES parent(id) ON DELETE CASCADE NOT NULL", "x", IntegerType, notNull: true);
        await Check("x INTEGER REFERENCES parent", "x", IntegerType);
        await Check("x INTEGER REFERENCES parent ON DELETE CASCADE", "x", IntegerType);
        await Check("x TEXT NULL UNIQUE", "x", "TEXT");
    }

    /// <summary>Retains default tokens without interpreting SQL values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Defaults()
    {
        await Check("x TEXT DEFAULT 'a b' NOT NULL", "x", "TEXT", notNull: true, defaultSql: "'a b'");
        await Check("x INTEGER DEFAULT -12", "x", IntegerType, defaultSql: "- 12");
        await Check("x INTEGER DEFAULT +12", "x", IntegerType, defaultSql: "+ 12");
        await Check("x TEXT NULL", "x", "TEXT");
        await Check("x TEXT DEFAULT NULL", "x", "TEXT", defaultSql: "NULL");
        await Check("x TEXT DEFAULT (lower('A')) UNIQUE", "x", "TEXT", defaultSql: "( lower ( 'A' ) )");
    }

    /// <summary>Preserves generated expressions and explicit or default persistence.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GeneratedColumns()
    {
        var full = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize("x INTEGER GENERATED ALWAYS AS ((a + 1) * 2) STORED NOT NULL"));
        await Assert.That(full.GeneratedSql).IsEqualTo("( a + 1 ) * 2");
        await Assert.That(full.IsStored).IsTrue();
        await Assert.That(full.NotNull).IsTrue();
        var abbreviated = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize("x TEXT AS (lower(\"a\") || 'a | | b')"));
        await Assert.That(abbreviated.GeneratedSql).IsEqualTo("lower ( \"a\" ) || 'a | | b'");
        await Assert.That(abbreviated.IsStored).IsFalse();
        var virtualColumn = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize("x AS (1) VIRTUAL"));
        await Assert.That(virtualColumn.GeneratedSql).IsEqualTo("1");
        await Assert.That(virtualColumn.IsStored).IsFalse();
        var ordinary = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize("x INTEGER"));
        await Assert.That(ordinary.GeneratedSql).IsNull();
        await Assert.That(ordinary.IsStored).IsFalse();
    }

    /// <summary>Rejects malformed, duplicated and conflicting generated declarations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidGeneratedColumns()
    {
        string[] declarations =
        [
            "x AS", "x AS 1", "x AS ()", "x AS (1", "x GENERATED AS (1)",
            "x GENERATED ALWAYS (1)", "x AS (1) AS (2)", "x AS (1) GENERATED ALWAYS AS (2)",
            "x AS (1) VIRTUAL STORED", "x AS (1) STORED VIRTUAL",
            "x AS (1) DEFAULT 2", "x DEFAULT 2 AS (1)",
            "x AS (1) PRIMARY KEY", "x PRIMARY KEY AS (1)"
        ];
        foreach (var sql in declarations)
        {
            await Assert.That(() => SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize(sql))).Throws<InvalidDataException>();
        }
    }

    /// <summary>Rejects incomplete constraints and malformed groups.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MalformedColumns()
    {
        string[] invalid =
        [
            string.Empty,
            "x INTEGER )",
            "x INTEGER ,",
            "x INTEGER(",
            "x INTEGER PRIMARY",
            "x INTEGER PRIMARY nope",
            "x INTEGER NOT",
            "x INTEGER NOT nope",
            "x INTEGER DEFAULT",
            "x INTEGER DEFAULT -",
            "x INTEGER DEFAULT ,",
            "x INTEGER DEFAULT )",
            "x INTEGER DEFAULT (1",
            "x INTEGER CHECK",
            "x INTEGER CHECK nope",
            "x INTEGER CHECK (1",
            "x INTEGER COLLATE",
            "x INTEGER COLLATE (",
            "x INTEGER CONSTRAINT",
            "x INTEGER REFERENCES",
            "x INTEGER UNIQUE ON",
            "x INTEGER UNIQUE ON nope",
            "x INTEGER UNIQUE ON CONFLICT",
            "x INTEGER UNIQUE unexpected"
        ];
        foreach (var sql in invalid)
        {
            await Assert.That(() => SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize(sql))).Throws<InvalidDataException>();
        }

        await Assert.That(static () => SqliteDdlColumn.Parse(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks each field of a parsed column.</summary>
    /// <param name="sql">Column SQL.</param>
    /// <param name="name">Expected name.</param>
    /// <param name="type">Expected type.</param>
    /// <param name="notNull">Expected null restriction.</param>
    /// <param name="primaryKey">Expected key declaration.</param>
    /// <param name="descending">Expected descending key.</param>
    /// <param name="defaultSql">Expected default SQL.</param>
    /// <returns>Completion.</returns>
    private static async Task Check(string sql, string name, string type, bool notNull = false, bool primaryKey = false, bool descending = false, string? defaultSql = null)
    {
        var column = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize(sql));
        await Assert.That(column.Name).IsEqualTo(name);
        await Assert.That(column.DeclaredType).IsEqualTo(type);
        await Assert.That(column.NotNull).IsEqualTo(notNull);
        await Assert.That(column.PrimaryKey).IsEqualTo(primaryKey);
        await Assert.That(column.Descending).IsEqualTo(descending);
        await Assert.That(column.DefaultSql).IsEqualTo(defaultSql);
    }
}
