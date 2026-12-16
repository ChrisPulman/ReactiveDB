// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Queries metadata for named keys, foreign keys and checks.</summary>
public sealed class SqlConstraintMetadataTests
{
    /// <summary>Composite referenced key and a separately named unique key.</summary>
    private const string Parent = "CREATE TABLE parent (a INT, b INT, code INT, CONSTRAINT pk_parent PRIMARY KEY (a, b), CONSTRAINT uq_code UNIQUE (code), CHECK (code > 0))";

    /// <summary>References to the primary and unique keys.</summary>
    private const string Child = "CREATE TABLE child (id INT PRIMARY KEY, x INT, y INT, code INT, FOREIGN KEY (x, y) REFERENCES parent(a, b), FOREIGN KEY (code) REFERENCES parent(code))";

    /// <summary>Metadata column containing a constraint name.</summary>
    private const string ConstraintName = "constraint_name";

    /// <summary>Metadata column containing a source column name.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Metadata column containing a key position.</summary>
    private const string Position = "ordinal_position";

    /// <summary>Two rows or the second key position.</summary>
    private const int Two = 2;

    /// <summary>Named composite keys report their type and ordered columns.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NamedKeysAndColumnOrder()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Parent, token);
        var constraints = await db.Current.QuerySql(
            "SELECT constraint_name, constraint_type FROM information_schema.table_constraints WHERE table_name = 'parent' ORDER BY constraint_name",
            token).ToArrayAsync(token);
        var primary = false;
        var unique = false;
        foreach (var row in constraints)
        {
            primary |= Equals(row[ConstraintName], "pk_parent") && Equals(row["constraint_type"], "PRIMARY KEY");
            unique |= Equals(row[ConstraintName], "uq_code") && Equals(row["constraint_type"], "UNIQUE");
        }

        await Assert.That(primary).IsTrue();
        await Assert.That(unique).IsTrue();

        var columns = await db.Current.QuerySql(
            "SELECT column_name, ordinal_position FROM information_schema.key_column_usage WHERE constraint_name = 'pk_parent' ORDER BY ordinal_position",
            token).ToArrayAsync(token);
        await Assert.That(columns.Length).IsEqualTo(Two);
        await Assert.That(columns[0][ColumnName]).IsEqualTo("a");
        await Assert.That(columns[0][Position]).IsEqualTo(1);
        await Assert.That(columns[1][ColumnName]).IsEqualTo("b");
        await Assert.That(columns[1][Position]).IsEqualTo(Two);
    }

    /// <summary>Foreign-key metadata links each reference to its actual referenced constraint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ForeignKeysJoinToReferencedKeys()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Parent, token);
        _ = await db.ExecuteSqlAsync(Child, token);
        const string sql = "SELECT c.constraint_name, r.unique_constraint_name, r.update_rule, r.delete_rule FROM information_schema.table_constraints c "
            + "JOIN information_schema.referential_constraints r ON c.constraint_name = r.constraint_name "
            + "WHERE c.table_name = 'child' ORDER BY r.unique_constraint_name";
        var references = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(references.Length).IsEqualTo(Two);
        await Assert.That(references[0]["unique_constraint_name"]).IsEqualTo("pk_parent");
        await Assert.That(references[1]["unique_constraint_name"]).IsEqualTo("uq_code");
        foreach (var row in references)
        {
            await Assert.That(row["update_rule"]).IsEqualTo("NO ACTION");
            await Assert.That(row["delete_rule"]).IsEqualTo("NO ACTION");
        }

        const string usage = "SELECT u.table_name, u.column_name FROM information_schema.constraint_column_usage u "
            + "JOIN information_schema.referential_constraints r ON u.constraint_name = r.constraint_name "
            + "WHERE r.unique_constraint_name = 'pk_parent' ORDER BY u.column_name";
        var targets = await db.Current.QuerySql(usage, token).ToArrayAsync(token);
        await Assert.That(targets.Length).IsEqualTo(Two);
        await Assert.That(targets[0]["table_name"]).IsEqualTo("parent");
        await Assert.That(targets[0][ColumnName]).IsEqualTo("a");
        await Assert.That(targets[1][ColumnName]).IsEqualTo("b");
    }

    /// <summary>Check metadata exposes the stored predicate and links to its table constraint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CheckDefinition()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Parent, token);
        const string sql = "SELECT c.constraint_name, k.check_clause FROM information_schema.table_constraints c "
            + "JOIN information_schema.check_constraints k ON c.constraint_name = k.constraint_name "
            + "WHERE c.table_name = 'parent' AND c.constraint_type = 'CHECK'";
        var checks = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(checks.Length).IsEqualTo(1);
        await Assert.That((string)checks[0]["check_clause"]!).Contains("code > 0");
    }
}
