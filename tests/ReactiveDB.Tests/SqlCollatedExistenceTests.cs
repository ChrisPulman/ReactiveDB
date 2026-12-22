// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collated keys in semi and anti joins.</summary>
public sealed class SqlCollatedExistenceTests
{
    /// <summary>Left input with a collated key, duplicate values, and a null.</summary>
    private const string LeftRows = "(SELECT id, k COLLATE nocase.noaccent AS k FROM (VALUES (1, 'É'), (2, 'É'), (3, NULL), (4, 'z')) source(id, k)) l";

    /// <summary>Right input with duplicate matching keys and a null.</summary>
    private const string RightRows = "(VALUES ('e'), ('E'), (NULL)) r(k)";

    /// <summary>Left input without a collation policy.</summary>
    private const string PlainLeftRows = "(VALUES (1, 'É'), (2, 'É'), (3, NULL), (4, 'z')) l(id, k)";

    /// <summary>Right input carrying the comparison policy.</summary>
    private const string CollatedRightRows = "(SELECT k COLLATE nocase.noaccent AS k FROM (VALUES ('e'), ('E'), (NULL)) source(k)) r";

    /// <summary>Preserves left duplicates and excludes null matches for ordinary equality.</summary>
    /// <param name="join">The existence join kind.</param>
    /// <param name="expected">The expected left row identifiers.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SEMI", new[] { 1, 2 })]
    [Arguments("ANTI", new[] { 3, 4 })]
    public async Task CollatedEquality(string join, int[] expected)
    {
        var sql = $"SELECT l.id FROM {LeftRows} {join} JOIN {RightRows} ON l.k = r.k ORDER BY l.id";
        await CheckIdsAsync(sql, expected);
    }

    /// <summary>Matches nulls as well as collated text for null-safe equality.</summary>
    /// <param name="join">The existence join kind.</param>
    /// <param name="expected">The expected left row identifiers.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SEMI", new[] { 1, 2, 3 })]
    [Arguments("ANTI", new[] { 4 })]
    public async Task CollatedNullSafeEquality(string join, int[] expected)
    {
        var sql = $"SELECT l.id FROM {LeftRows} {join} JOIN {RightRows} ON l.k IS NOT DISTINCT FROM r.k ORDER BY l.id";
        await CheckIdsAsync(sql, expected);
    }

    /// <summary>Uses the right input's policy for a generated USING equality.</summary>
    /// <param name="join">The existence join kind.</param>
    /// <param name="expected">The expected left row identifiers.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SEMI", new[] { 1, 2 })]
    [Arguments("ANTI", new[] { 3, 4 })]
    public async Task UsingRightCollation(string join, int[] expected)
    {
        var sql = $"SELECT l.id FROM {PlainLeftRows} {join} JOIN {CollatedRightRows} USING (k) ORDER BY l.id";
        await CheckIdsAsync(sql, expected);
    }

    /// <summary>Checks the ordered left identifiers returned by a join.</summary>
    /// <param name="sql">The query to execute.</param>
    /// <param name="expected">Expected identifiers, including duplicates.</param>
    /// <returns>The test task.</returns>
    private static async Task CheckIdsAsync(string sql, int[] expected)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }
}
