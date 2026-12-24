// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite explain scans reflect real index selection for parameterized filters.</summary>
public sealed class LiveRealExplainTests
{
    /// <summary>Relation under inspection.</summary>
    private const string Table = "records";

    /// <summary>SQLite default schema.</summary>
    private const string Schema = "main";

    /// <summary>Filter value used by the scan.</summary>
    private const long Category = 42;

    /// <summary>Projected text column.</summary>
    private const string Payload = "payload";

    /// <summary>Adding an index changes a filtered table scan into an indexed search without changing results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredScanChangesToIndexSearch()
    {
        var connectionString = $"Data Source=explain-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var keeper = new SqliteConnection(connectionString);
        await keeper.OpenAsync();
        await using (var command = keeper.CreateCommand())
        {
            command.CommandText = "CREATE TABLE records(id INTEGER PRIMARY KEY, category INTEGER, payload TEXT);"
                + " INSERT INTO records VALUES(1,42,'first'),(2,7,'other'),(3,42,'last');";
            _ = await command.ExecuteNonQueryAsync();
        }

        var database = SqliteLive.Connect(() => new SqliteConnection(connectionString));
        var options = new RelationalScan { Columns = ["id", Payload], Filters = [new("category", RelationalComparison.Equal, Category)], OrderBy = [new("id", false)] };
        var before = await SqliteLive.ExplainScanAsync(database, Table, Schema, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(HasDetail(before, "SCAN")).IsTrue();
        await Assert.That(HasDetail(before, "ix_records_category")).IsFalse();
        var original = await SqliteLive.ScanAsync(database, Table, Schema, options, CancellationToken.None).ToArrayAsync();
        await using (var command = keeper.CreateCommand())
        {
            command.CommandText = "CREATE INDEX ix_records_category ON records(category)";
            _ = await command.ExecuteNonQueryAsync();
        }

        var after = await SqliteLive.ExplainScanAsync(database, Table, Schema, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(HasDetail(after, "SEARCH")).IsTrue();
        await Assert.That(HasDetail(after, "ix_records_category")).IsTrue();
        var indexed = await SqliteLive.ScanAsync(database, Table, Schema, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(indexed.Length).IsEqualTo(original.Length);
        const int expectedRows = 2;
        await Assert.That(indexed.Length).IsEqualTo(expectedRows);
        for (var index = 0; index < indexed.Length; index++)
        {
            await Assert.That(indexed[index]["id"]).IsEqualTo(original[index]["id"]);
            await Assert.That(indexed[index][Payload]).IsEqualTo(original[index][Payload]);
        }
    }

    /// <summary>Checks a stable plan feature without depending on the complete provider detail text.</summary>
    /// <param name="rows">Explain rows.</param>
    /// <param name="feature">Expected feature fragment.</param>
    /// <returns>Whether any plan detail contains the feature.</returns>
    private static bool HasDetail(IReadOnlyDictionary<string, object?>[] rows, string feature)
    {
        foreach (var row in rows)
        {
            if (row["detail"] is string detail && detail.Contains(feature, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
