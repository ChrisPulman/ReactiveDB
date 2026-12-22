// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks file table calls bound alongside SQL relations.</summary>
public sealed class FileCallTests
{
    /// <summary>First CSV source with explicit schema.</summary>
    private const string People = "read_csv('people.csv', header=true, columns={'id':'INTEGER','name':'VARCHAR'})";

    /// <summary>Second CSV source with explicit schema.</summary>
    private const string Scores = "read_csv('scores.csv', header=true, columns={'id':'INTEGER','score':'INTEGER'})";

    /// <summary>Number of fixture rows or files.</summary>
    private const int Two = 2;

    /// <summary>CSV name column.</summary>
    private const string NameColumn = "name";

    /// <summary>Glob result column.</summary>
    private const string FileColumn = "file";

    /// <summary>First fixture name.</summary>
    private const string Ada = "Ada";

    /// <summary>Second fixture name.</summary>
    private const string Bea = "Bea";

    /// <summary>Joins a file relation to a catalog table without exposing binding columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileAndCatalogJoin()
    {
        using var root = await FixtureAsync();
        var db = root.Database;
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE catalog (id INTEGER, label VARCHAR)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO catalog VALUES (1, 'first'), (2, 'second')", token);
        const string sql = $"SELECT c.id, p.name FROM catalog c JOIN {People} p ON c.id = p.id ORDER BY c.id";
        var rows = await db.QueryFilesSqlAsync(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0].Count).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0][NameColumn]).IsEqualTo(Ada);
        await Assert.That(rows[1]["id"]).IsEqualTo(Two);
        await Assert.That(rows[1][NameColumn]).IsEqualTo(Bea);
        var star = await db.QueryFilesSqlAsync($"SELECT * FROM {People}", token).ToArrayAsync();
        await Assert.That(star.Length).IsEqualTo(Two);
        await Assert.That(star[0].Count).IsEqualTo(Two);
        await Assert.That(star[0][NameColumn]).IsEqualTo(Ada);
    }

    /// <summary>Independently binds two file calls and their aliases in one join.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleFileCallsJoin()
    {
        using var root = await FixtureAsync();
        const string sql = $"SELECT p.name, s.score FROM {People} AS p JOIN {Scores} AS s ON p.id = s.id ORDER BY p.id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int firstScore = 11;
        const int secondScore = 22;
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][NameColumn]).IsEqualTo(Ada);
        await Assert.That(rows[0]["score"]).IsEqualTo(firstScore);
        await Assert.That(rows[1][NameColumn]).IsEqualTo(Bea);
        await Assert.That(rows[1]["score"]).IsEqualTo(secondScore);
    }

    /// <summary>Preserves SQL literals and quoted aliases through a CTE and derived relation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CteSubqueryAndLiteralAreBoundSafely()
    {
        using var root = await FixtureAsync();
        const string sql = $"WITH c AS (SELECT id, name FROM {People} AS \"source\") SELECT q.id, q.name, 'FROM read_csv(''missing.csv'')' AS note FROM (SELECT id, name FROM c) q ORDER BY q.id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int outputColumns = 3;
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0].Count).IsEqualTo(outputColumns);
        await Assert.That(rows[0][NameColumn]).IsEqualTo(Ada);
        await Assert.That(rows[1][NameColumn]).IsEqualTo(Bea);
        await Assert.That(rows[0]["note"]).IsEqualTo("FROM read_csv('missing.csv')");
    }

    /// <summary>Glob returns root-relative paths with SQL-visible forward slashes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobReturnsRelativeNames()
    {
        using var root = await FixtureAsync();
        var db = root.Database;
        var rows = await db.QueryFilesSqlAsync("SELECT file FROM glob('*.csv') ORDER BY file", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][FileColumn]).IsEqualTo("people.csv");
        await Assert.That(rows[1][FileColumn]).IsEqualTo("scores.csv");
        var nested = await db.QueryFilesSqlAsync("SELECT file FROM glob('sub/*.csv')", CancellationToken.None).SingleAsync();
        await Assert.That(nested[FileColumn]).IsEqualTo("sub/third.csv");
    }

    /// <summary>Rejects malformed or unsupported options before attempting to discover files.</summary>
    /// <param name="sql">Invalid file call with a nonexistent source path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM read_json('missing.json', header=true)")]
    [Arguments("SELECT * FROM read_parquet('missing.parquet', delim=';')")]
    [Arguments("SELECT * FROM glob('missing/*.csv', filename=true)")]
    [Arguments("SELECT * FROM glob('missing/*.csv', hive_partitioning=true)")]
    [Arguments("SELECT * FROM glob('missing/*.csv', union_by_name=true)")]
    [Arguments("SELECT * FROM read_csv('missing.csv'")]
    public async Task InvalidCallsFailBeforeDiscovery(string sql)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates two CSV sources and a nested glob entry.</summary>
    /// <returns>Owned file root and database.</returns>
    private static async Task<TransferRoot> FixtureAsync()
    {
        var root = new TransferRoot();
        try
        {
            await File.WriteAllTextAsync(root.Combine("people.csv"), "id,name\n1,Ada\n2,Bea\n");
            await File.WriteAllTextAsync(root.Combine("scores.csv"), "id,score\n1,11\n2,22\n");
            _ = Directory.CreateDirectory(root.Combine("sub"));
            await File.WriteAllTextAsync(root.Combine("sub/third.csv"), "id\n3\n");
            return root;
        }
        catch
        {
            root.Dispose();
            throw;
        }
    }
}
