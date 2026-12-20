// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks the token-level relation binder on statement shapes that need no execution.</summary>
public sealed class SqlNameBinderTests
{
    /// <summary>Catalog keys visible to the test scope: s.t, temp.x and main m.</summary>
    private static readonly ImmutableHashSet<string> Keys = ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "s⁀t", "temp⁀x", "m");

    /// <summary>Definitions with schema s and macro twice.</summary>
    private static readonly SqlDefinitions Definitions = SqlDefinitions.Empty with
    {
        Schemas = SqlDefinitions.Empty.Schemas.Add("s"),
        Macros = SqlDefinitions.Empty.Macros.Add("twice", SqlMacro.Parse("CREATE MACRO twice(x) AS x + x")).Add("pick", SqlMacro.Parse("CREATE MACRO pick(p) AS q.p + p")),
    };

    /// <summary>Relation positions are rewritten and other names are left unchanged.</summary>
    /// <param name="sql">Input statement.</param>
    /// <param name="expected">Bound statement, with a dot standing for the internal separator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'it''s' FROM s.t", "SELECT 'it''s' FROM s.t")]
    [Arguments("SELECT 'abc", "SELECT 'abc")]
    [Arguments("SELECT 'a'", "SELECT 'a'")]
    [Arguments("DESCRIBE s.t", "DESCRIBE s.t")]
    [Arguments("DESCRIBE x", "DESCRIBE temp.x")]
    [Arguments("MERGE INTO s.t USING x ON s.t.i = x.i", "MERGE INTO s.t USING temp.x ON s.t.i = x.i")]
    [Arguments("SELECT a FROM m WHERE a IS NOT DISTINCT FROM x", "SELECT a FROM m WHERE a IS NOT DISTINCT FROM x")]
    [Arguments("SELECT count(x FROM m", "SELECT count(x FROM m")]
    [Arguments("SELECT 1) FROM x", "SELECT 1) FROM temp.x")]
    [Arguments("SELECT * FROM reactivedb.information_schema.tables", "SELECT * FROM information_schema.tables")]
    [Arguments("SELECT * FROM a.b.c.d", "SELECT * FROM a.b.c.d")]
    [Arguments("CREATE INDEX x ON s.t (a)", "CREATE INDEX x ON s.t (a)")]
    [Arguments("DROP INDEX x", "DROP INDEX x")]
    [Arguments("CREATE SEQUENCE x", "CREATE SEQUENCE x")]
    [Arguments("SHOW TABLES FROM x", "SHOW TABLES FROM x")]
    [Arguments("CREATE TYPE x AS ENUM ('a')", "CREATE TYPE x AS ENUM ('a')")]
    [Arguments("DROP TEMP TABLE x", "DROP TEMP TABLE temp.x")]
    [Arguments("ALTER TABLE x RENAME COLUMN a TO b", "ALTER TABLE temp.x RENAME COLUMN a TO b")]
    [Arguments("UPDATE m SET a = 1 FROM x", "UPDATE m SET a = 1 FROM temp.x")]
    [Arguments("SELECT * FROM \"s\".\"t\"", "SELECT * FROM s.t")]
    [Arguments("CREATE TABLE \"s\".n (a INTEGER REFERENCES x(a))", "CREATE TABLE s.n (a INTEGER REFERENCES temp.x(a))")]
    [Arguments("SELECT * FROM range(3) JOIN x ON true", "SELECT * FROM range(3) JOIN temp.x ON true")]
    [Arguments("SELECT * FROM (SELECT * FROM x) q", "SELECT * FROM (SELECT * FROM temp.x) q")]
    [Arguments("SELECT extract(year FROM x.y)", "SELECT extract(year FROM x.y)")]
    [Arguments("SELECT * FROM s⁀t", "SELECT * FROM s.t")]
    [Arguments("SELECT q.twice(1), twice(2) FROM m", "SELECT q.twice(1), ((2) + (2)) FROM m")]
    [Arguments("SELECT current_schema", "SELECT current_schema")]
    [Arguments("SELECT pick(1)", "SELECT (q.p + (1))")]
    public async Task Binds(string sql, string expected)
    {
        var scope = new SqlNameScope(Definitions, ["main"], new KeySet(Keys), true);
        await Assert.That(SqlSchemaNames.Display(SqlNameBinder.Bind(sql, scope))).IsEqualTo(expected);
    }

    /// <summary>A changed path replaces <c>current_schema</c> and places unqualified creations.</summary>
    /// <param name="sql">Input statement.</param>
    /// <param name="expected">Bound statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT current_schema(), current_schema", "SELECT 's', 's'")]
    [Arguments("SELECT current_schema(1)", "SELECT 's'(1)")]
    [Arguments("SELECT t.current_schema FROM t", "SELECT t.current_schema FROM s.t")]
    [Arguments("CREATE TABLE n (a INTEGER)", "CREATE TABLE s.n (a INTEGER)")]
    public async Task BindsWithPath(string sql, string expected)
    {
        var scope = new SqlNameScope(Definitions, ["s", "main"], new KeySet(Keys), false);
        await Assert.That(SqlSchemaNames.Display(SqlNameBinder.Bind(sql, scope))).IsEqualTo(expected);
    }

    /// <summary>An inactive scope returns ordinary statements unchanged without tokenizing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InactiveScopeSkipsBinding()
    {
        const string sql = "SELECT 1";
        var scope = new SqlNameScope(SqlDefinitions.Empty, ["main"], new KeySet(Keys), false);
        await Assert.That(ReferenceEquals(SqlNameBinder.Bind(sql, scope), sql)).IsTrue();
    }

    /// <summary>Catalog keys backed by a set.</summary>
    /// <param name="keys">Visible keys.</param>
    private sealed class KeySet(ImmutableHashSet<string> keys) : ISqlCatalogKeys
    {
        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool Contains(string key) => keys.Contains(key);
    }
}
