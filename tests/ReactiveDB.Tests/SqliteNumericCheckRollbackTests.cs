// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks atomic rollback when imported rows violate a cross-column numeric CHECK.</summary>
public sealed class SqliteNumericCheckRollbackTests
{
    /// <summary>A violation in the second batch leaves the original destination intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrossColumnViolationInSecondBatchRollsBackCatalog()
    {
        await using var stream = SqliteCheckFixture.Open("CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER, label TEXT, CHECK (value BETWEEN id AND 10))");
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        _ = await destination.ExecuteSqlAsync("CREATE TABLE existing (id INTEGER PRIMARY KEY, label TEXT)", CancellationToken.None);
        _ = await destination.ExecuteSqlAsync("INSERT INTO existing VALUES (1, 'retained')", CancellationToken.None);
        var before = destination.Current;

        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(destination, source, ["readings"], 1, CancellationToken.None))
            .Throws<InvalidOperationException>();

        await Assert.That(destination.Current).IsSameReferenceAs(before);
        await Assert.That(string.Join(",", destination.Current.Names)).IsEqualTo("existing");
        var rows = await destination.Current.QuerySql("SELECT id, label FROM existing", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["label"]).IsEqualTo("retained");
    }
}
