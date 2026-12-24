// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks actual attached-schema plans with quoted identifiers and hostile bound values.</summary>
public sealed class LiveRealExplainAttachedTests
{
    /// <summary>Literal attached database name.</summary>
    private const string SchemaName = "aux.\"quoted";

    /// <summary>Literal table name containing a dot.</summary>
    private const string TableName = "order.items";

    /// <summary>Literal indexed field name containing a quote.</summary>
    private const string FilterColumn = "key\"field";

    /// <summary>Index name expected somewhere in provider plan detail.</summary>
    private const string IndexName = "chosen.index";

    /// <summary>Literal filter value that must remain a bound parameter.</summary>
    private const string HostileValue = "' OR 1=1 --";

    /// <summary>A real index plan survives quoting while the filter value remains data.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExplainAttachedQuotedIndexUsesBoundLiteral()
    {
        var database = SqliteLive.Connect(Connection);
        var options = new RelationalScan { Columns = ["id"], Filters = [new(FilterColumn, RelationalComparison.Equal, HostileValue)] };
        var plan = await SqliteLive.ExplainScanAsync(database, TableName, SchemaName, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(plan.Length).IsGreaterThan(0);
        var usesIndex = false;
        foreach (var row in plan)
        {
            await Assert.That(row.ContainsKey("id")).IsTrue();
            await Assert.That(row.ContainsKey("parent")).IsTrue();
            await Assert.That(row.ContainsKey("notused")).IsTrue();
            var detail = (string)row["detail"]!;
            usesIndex |= detail.Contains(IndexName, StringComparison.Ordinal);
            await Assert.That(detail.Contains(HostileValue, StringComparison.Ordinal)).IsFalse();
        }

        await Assert.That(usesIndex).IsTrue();
        var rows = await SqliteLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo((object)1L);
    }

    /// <summary>Creates a private memory database and initializes its own attached memory schema on open.</summary>
    /// <returns>Closed provider connection with deterministic setup.</returns>
    private static SqliteConnection Connection()
    {
        var settings = new SqliteConnectionStringBuilder { DataSource = ":memory:", Mode = SqliteOpenMode.Memory, Pooling = false };
        var connection = new SqliteConnection(settings.ToString());
        connection.StateChange += (_, args) =>
        {
            if (args.CurrentState == ConnectionState.Open)
            {
                Initialize(connection);
            }
        };
        return connection;
    }

    /// <summary>Creates a named index in a quoted attachment without accessing disk.</summary>
    /// <param name="connection">Just-opened in-memory provider connection.</param>
    private static void Initialize(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            ATTACH DATABASE ':memory:' AS "aux.""quoted";
            CREATE TABLE "aux.""quoted"."order.items" (id INTEGER PRIMARY KEY, "key""field" TEXT);
            CREATE INDEX "aux.""quoted"."chosen.index" ON "order.items" ("key""field");
            INSERT INTO "aux.""quoted"."order.items" VALUES (1,''' OR 1=1 --'), (2,'other');
            """;
        _ = command.ExecuteNonQuery();
    }
}
