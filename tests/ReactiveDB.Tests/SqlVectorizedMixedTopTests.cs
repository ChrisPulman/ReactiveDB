// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded multi-column ordering over mixed nullable keys.</summary>
public sealed class SqlVectorizedMixedTopTests
{
    /// <summary>Compares mixed-key pages across execution modes and checks that they are lowered.</summary>
    /// <param name="clause">Filter and ordering specification.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY a ASC NULLS FIRST, b DESC NULLS LAST, id ASC", "scan, top n, projection")]
    [Arguments("ORDER BY a DESC NULLS LAST, d ASC NULLS FIRST, id DESC", "scan, top n, projection")]
    [Arguments("ORDER BY a ASC NULLS LAST, s DESC NULLS FIRST, id ASC", "scan, top n, projection")]
    [Arguments("ORDER BY s DESC NULLS LAST, b ASC NULLS FIRST, d DESC NULLS LAST, id ASC", "scan, top n, projection")]
    [Arguments("ORDER BY b ASC NULLS FIRST, a DESC NULLS LAST, s ASC NULLS LAST, id DESC", "scan, top n, projection")]
    [Arguments("ORDER BY a ASC, a DESC, s ASC, id ASC", "scan, top n, projection")]
    [Arguments("WHERE id >= 500 ORDER BY a DESC NULLS FIRST, s ASC NULLS LAST, b DESC NULLS FIRST, id ASC", "scan, filter, top n, projection")]
    [Arguments("WHERE id >= 500 ORDER BY s ASC NULLS FIRST, d DESC NULLS LAST, id DESC", "scan, filter, top n, projection")]
    public async Task MixedKeyPagesMatchRowEngine(string clause, string operators)
    {
        const int RowCount = 3001;
        const int PageSize = 19;
        const int Offset = 7;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, b BIGINT, d DOUBLE, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL ELSE i % 5 END, "
            + "CASE WHEN i % 17 = 0 THEN NULL ELSE 4294967296 + i % 13 END, "
            + "CASE WHEN i % 19 = 0 THEN NULL ELSE (i % 7) * 0.5 END, "
            + "CASE WHEN i % 23 = 0 THEN NULL WHEN i % 3 = 0 THEN '' WHEN i % 3 = 1 THEN 'alpha' ELSE 'beta' END "
            + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"FROM range({RowCount}) r(i)"),
            CancellationToken.None);

        var sql = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"SELECT id, a, b, d, s FROM t {clause} LIMIT {PageSize} OFFSET {Offset}");
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(PageSize);
    }
}
