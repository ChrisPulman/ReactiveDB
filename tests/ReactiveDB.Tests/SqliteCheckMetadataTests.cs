// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks metadata for SQLite predicates retained during import.</summary>
public sealed class SqliteCheckMetadataTests
{
    /// <summary>Supported predicates are visible and an unsupported function predicate is omitted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportedChecksAppearInInformationSchema()
    {
        const string ddl = "CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER, label TEXT, CHECK (value > 0), CHECK (value < 100), CHECK (hex(label) <> ''))";
        const string sql = "SELECT k.check_clause FROM information_schema.table_constraints c "
            + "JOIN information_schema.check_constraints k ON c.constraint_name = k.constraint_name "
            + "WHERE c.table_name = 'readings' AND c.constraint_type = 'CHECK' ORDER BY k.check_clause";
        const string clause = "check_clause";
        const int expectedChecks = 3;
        var token = CancellationToken.None;
        await using var data = SqliteCheckFixture.Open(ddl);
        await using var source = await SqliteSnapshot.OpenAsync(data, true, token);
        var destination = new Database();
        _ = await SqliteMigration.ImportTablesAsync(destination, source, ["readings"], 1, token);

        var checks = await destination.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(checks.Length).IsEqualTo(expectedChecks);
        await Assert.That((string)checks[^1][clause]!).IsEqualTo("id IS NOT NULL");
        await Assert.That((string)checks[0][clause]!).Contains("\"value\" < 100");
        await Assert.That((string)checks[1][clause]!).Contains("\"value\" > 0");
    }
}
