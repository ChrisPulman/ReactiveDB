// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks secondary text ordering and stable peers across ordered execution paths.</summary>
public sealed class SqlVectorizedTextPeerTests
{
    /// <summary>Checks bounded pages, full sorts and ties with nullable Unicode text peers.</summary>
    /// <param name="clause">Ordering and optional page clause.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <param name="ids">Expected IDs in result order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY k ASC NULLS LAST, s DESC NULLS LAST", "scan, sort, projection", "7,2,9,4,8,1,6,3,5,10,11")]
    [Arguments("ORDER BY k ASC NULLS LAST, s DESC NULLS LAST LIMIT 4 OFFSET 1", "scan, top n, projection", "2,9,4,8")]
    [Arguments("ORDER BY k ASC NULLS LAST, s DESC NULLS LAST FETCH FIRST 1 ROW WITH TIES", "scan, sort, projection", "7,2")]
    [Arguments("ORDER BY k DESC NULLS FIRST, s ASC NULLS FIRST", "scan, sort, projection", "10,11,5,6,3,1,4,8,9,7,2")]
    [Arguments("ORDER BY k DESC NULLS FIRST, s ASC NULLS FIRST LIMIT 3 OFFSET 2", "scan, top n, projection", "5,6,3")]
    [Arguments("ORDER BY k DESC NULLS FIRST, s ASC NULLS FIRST FETCH FIRST 1 ROW WITH TIES", "scan, sort, projection", "10,11")]
    public async Task SecondaryTextPeersMatchRowEngine(string clause, string operators, string ids)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT id, s AS first_text, s AS second_text FROM t {clause}",
            operators);
        await Assert.That(result.StartsWith('!')).IsFalse();

        var lines = result.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var actualIds = Array.ConvertAll(lines, static line => line.Split(';')[0].Split(':')[1]);
        await Assert.That(string.Join(',', actualIds)).IsEqualTo(ids);
    }

    /// <summary>Creates text peers, nulls and supplementary Unicode in insertion order.</summary>
    /// <returns>The input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (7, 1, '😀'), (2, 1, '😀'), (9, 1, 'é'), (4, 1, NULL), (8, 1, NULL), "
            + "(1, 2, 'z'), (6, 2, 'a'), (3, 2, 'a'), (5, 2, NULL), (10, NULL, 'x'), (11, NULL, 'x')",
            CancellationToken.None);
        return db;
    }
}
