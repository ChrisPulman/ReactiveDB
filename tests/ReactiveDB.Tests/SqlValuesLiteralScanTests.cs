// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal scanning across INSERT VALUES rows.</summary>
public sealed class SqlValuesLiteralScanTests
{
    /// <summary>Expected number of inserted rows.</summary>
    private const int Five = 5;

    /// <summary>The second identifier.</summary>
    private const int Two = 2;

    /// <summary>The identifier produced by addition.</summary>
    private const int Four = 4;

    /// <summary>The last identifier.</summary>
    private const int Six = 6;

    /// <summary>Preserves quoted delimiters, escapes and empty values across multiple rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertPreservesQuotedPayloadsAndExpressionBoundaries()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE literal_scan (id INTEGER, payload TEXT)", token);
        const string sql = "INSERT INTO literal_scan (id, payload) VALUES\n"
            + " (1, 'comma, close) open( [brackets]'),\n"
            + " (2, '  it''s , ) (  '),\n"
            + " (3 + 1, 'left' || ',' || 'right'),\n"
            + " (5, ''),\n"
            + " (6, 'la'\n 'st' )";
        var affected = await database.ExecuteSqlAsync(sql, token);
        var rows = await database.Current.QuerySql("SELECT id, payload FROM literal_scan ORDER BY id", token).ToArrayAsync(token);

        (int Id, string Payload)[] expected = [(1, "comma, close) open( [brackets]"), (Two, "  it's , ) (  "), (Four, "left,right"), (Five, string.Empty), (Six, "last")];
        await Assert.That(affected).IsEqualTo((long)expected.Length);
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index].Id);
            await Assert.That(rows[index]["payload"]).IsEqualTo(expected[index].Payload);
        }
    }

    /// <summary>Reads nested list delimiters without splitting the surrounding VALUES rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedListValues() =>
        GroupingAssertions.CheckAsync("SELECT a[1][2] AS x, a[2][1] AS y, label FROM (VALUES ([[1,2],[4]], 'a,b'), ([[2,1],[5]], 'it''s )')) t(a,label)", [[Two, Four, "a,b"], [1, Five, "it's )"]]);
}
