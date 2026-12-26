// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks metadata-only join view declarations and recovery.</summary>
public sealed class SqlViewJoinDeclarationTests
{
    /// <summary>Key declaration.</summary>
    private const string KeySchema = "id INTEGER";

    /// <summary>Expected key type.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Empty inputs retain qualified, coalesced and computed declarations.</summary>
    /// <param name="query">Join projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a.id, b.amount FROM a LEFT JOIN b ON a.id = b.id")]
    [Arguments("SELECT id, amount FROM a FULL JOIN b USING (id)")]
    [Arguments("SELECT * FROM a NATURAL JOIN b")]
    [Arguments("SELECT a.*, b.amount FROM a JOIN b ON a.id = b.id")]
    [Arguments("SELECT a.id, CAST(b.amount AS DECIMAL(38,2)) AS amount FROM a CROSS JOIN b")]
    [Arguments("SELECT a.id, c.amount FROM a JOIN b ON a.id = b.id JOIN b c ON a.id = c.id")]
    public async Task EmptyJoin(string query)
    {
        var sources = new Dictionary<string, ISqlSource> { ["a"] = new SqlTable(KeySchema), ["b"] = new SqlTable("id INTEGER, amount DECIMAL(38,2)") };
        var view = new SqlView(query, ["key", "money"]);
        var types = view.DeclaredTypes(name => sources.GetValueOrDefault(name));
        await Assert.That(types).IsNotNull();
        await Assert.That(types![0]).IsEqualTo(IntegerType);
        await Assert.That(types[1]).IsEqualTo("DECIMAL(38,2)");
    }

    /// <summary>Missing, generated and recursive inputs stay unresolved without row access.</summary>
    /// <param name="query">Unsupported source shape.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a.id FROM missing a JOIN b ON a.id = b.id")]
    [Arguments("SELECT a.id FROM a JOIN missing b ON a.id = b.id")]
    [Arguments("SELECT a.id FROM a CROSS JOIN range(2) b")]
    [Arguments("SELECT a.id FROM range(2) a CROSS JOIN b")]
    public async Task UnavailableMetadata(string query)
    {
        var table = new SqlTable(KeySchema);
        var view = new SqlView(query, ["id"]);
        await Assert.That(view.DeclaredTypes(name => name is "a" or "b" ? table : null)).IsNull();
        var recursive = new SqlView("SELECT a.id FROM recursive a CROSS JOIN b", ["id"]);
        await Assert.That(recursive.DeclaredTypes(name => name == "recursive" ? recursive : table)).IsNull();
    }

    /// <summary>Incompatible shared keys fail binding instead of inventing a declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompatibleSharedKeys()
    {
        var left = new SqlTable(KeySchema);
        var right = new SqlTable("id INTEGER[]");
        var view = new SqlView("SELECT id FROM a JOIN b USING (id)", ["id"]);
        await Assert.That(() => view.DeclaredTypes(name => name == "a" ? left : right)).Throws<ArgumentException>();
    }

    /// <summary>Join declarations survive journal replay and checkpoint reopen without evaluating invalid casts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoveredJoin()
    {
        using var root = new TransferRoot();
        var path = root.Combine("join-declarations.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE empty_rows (id INTEGER)", token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW hazardous AS SELECT CAST('bad' AS BIGINT) AS value", token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW joined (key, value) AS SELECT e.id, h.value FROM empty_rows e CROSS JOIN hazardous h", token);
            await VerifyAsync(database.Current);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(database.Current);
            await database.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(reopened.Current);
    }

    /// <summary>Inspects declarations through both catalog surfaces.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        var rows = await snapshot.QuerySql("DESCRIBE joined", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["column_type"]).IsEqualTo(IntegerType);
        await Assert.That(rows[1]["column_type"]).IsEqualTo("BIGINT");
        var columns = await snapshot.QuerySql("SELECT data_type FROM information_schema.columns WHERE table_name = 'joined' ORDER BY ordinal_position", CancellationToken.None).ToArrayAsync();
        await Assert.That(columns[0]["data_type"]).IsEqualTo(IntegerType);
        await Assert.That(columns[1]["data_type"]).IsEqualTo("BIGINT");
    }
}
