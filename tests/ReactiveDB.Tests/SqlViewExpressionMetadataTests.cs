// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Describes view expressions without evaluating row or scalar inputs.</summary>
public sealed class SqlViewExpressionMetadataTests
{
    /// <summary>SQL integer declaration.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Standalone fields retain their declared types through aliases and database recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribeRecoveredViews()
    {
        var token = CancellationToken.None;
        using var root = new TransferRoot();
        var path = root.Combine("view-metadata.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync(
                "CREATE VIEW constants (hazard, note, flag) AS SELECT CAST('bad' AS INTEGER), 'a FROM b', TRUE",
                token);
            _ = await database.ExecuteSqlAsync(
                "CREATE VIEW projected AS SELECT CAST(c.hazard AS BIGINT) AS n, c.note, c.flag FROM constants c",
                token);
            await VerifyAsync(database.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
        }

        await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(recovered.Current);
    }

    /// <summary>Catalog inspection leaves unsupported query shapes unresolved.</summary>
    /// <param name="definition">Unresolvable definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("VALUES (1)")]
    [Arguments("SELECT 1 UNION ALL SELECT 2")]
    [Arguments("SELECT * FROM (SELECT 1 AS n) t")]
    public async Task UnsupportedDefinition(string definition)
    {
        var view = new SqlView(definition, ["n"]);
        await Assert.That(view.DeclaredTypes(static _ => null)).IsNull();
    }

    /// <summary>Mutating an output buffer cannot affect later catalog readers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StandaloneDeclarationsAreIsolated()
    {
        var view = new SqlView("SELECT 42 AS n", ["n"]);
        var first = view.DeclaredTypes(static _ => null);
        first![0] = null;
        var second = view.DeclaredTypes(static _ => null);
        await Assert.That(second![0]).IsEqualTo(IntegerType);
        second[0] = null;
        var third = view.DeclaredTypes(static _ => null);
        await Assert.That(third![0]).IsEqualTo(IntegerType);
    }

    /// <summary>Unknown expressions do not erase known declarations in sibling positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownExpressions()
    {
        var view = new SqlView("SELECT missing AS a, unavailable(1) AS b, NULL AS c", ["a", "b", "c"]);
        var types = view.DeclaredTypes(static _ => null);
        await Assert.That(types![0]).IsNull();
        await Assert.That(types[1]).IsNull();
        await Assert.That(types[2]).IsEqualTo(IntegerType);
    }

    /// <summary>Checks the direct and chained catalog projections.</summary>
    /// <param name="snapshot">Current database snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        const string type = "column_type";
        const string data = "data_type";
        var token = CancellationToken.None;
        var direct = await snapshot.QuerySql("DESCRIBE constants", token).ToArrayAsync(token);
        await Assert.That(direct[0][type]).IsEqualTo(IntegerType);
        await Assert.That(direct[1][type]).IsEqualTo("VARCHAR");
        await Assert.That(direct[2][type]).IsEqualTo("BOOLEAN");
        const string query = "SELECT data_type FROM information_schema.columns WHERE table_name = 'projected' ORDER BY ordinal_position";
        var chained = await snapshot.QuerySql(query, token).ToArrayAsync(token);
        await Assert.That(chained[0][data]).IsEqualTo("BIGINT");
        await Assert.That(chained[1][data]).IsEqualTo("VARCHAR");
        await Assert.That(chained[2][data]).IsEqualTo("BOOLEAN");
    }
}
