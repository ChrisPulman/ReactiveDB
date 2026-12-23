// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite live scan SQL and bound values.</summary>
public sealed class LiveScanSqliteTests
{
    /// <summary>Schema containing a quote.</summary>
    private const string Schema = "s\"p";

    /// <summary>Table containing both a quote and a literal dot.</summary>
    private const string Table = "t\"ab.le";

    /// <summary>Quoted column name.</summary>
    private const string Id = "id\"x";

    /// <summary>Other projected column.</summary>
    private const string Value = "val";

    /// <summary>Filter value that must remain a parameter.</summary>
    private const string FilterValue = "literal' OR 1=1 --";

    /// <summary>Both overloads snapshot options and bind values separately from escaped identifiers.</summary>
    /// <param name="projected">Whether to use the typed projection overload.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task QuotedIdentifiersFiltersAndPagination(bool projected)
    {
        const int minimum = 7;
        const int resultId = 42;
        const long limit = 10;
        const long offset = 3;
        var columns = new List<string> { Id, Value };
        var filters = new List<RelationalFilter>
        {
            new(Value, RelationalComparison.Equal, FilterValue),
            new(Id, RelationalComparison.NotEqual, null),
            new(Id, RelationalComparison.GreaterThanOrEqual, minimum),
        };
        var ordering = new List<RelationalOrder> { new(Id, true), new(Value, false) };
        var options = new RelationalScan { Columns = columns, Filters = filters, OrderBy = ordering, Limit = limit, Offset = offset };
        var table = new DataTable();
        _ = table.Columns.Add(Id, typeof(int));
        _ = table.Columns.Add(Value, typeof(string));
        _ = table.Rows.Add(resultId, "item");
        var connection = new RecordingConnection { Results = table };
        var database = SqliteLive.Connect(() => connection);
        var plain = projected ? null : SqliteLive.ScanAsync(database, Table, Schema, options, CancellationToken.None);
        var typed = projected ? SqliteLive.ScanAsync(database, Table, Schema, options, static record => record.GetInt32(0), CancellationToken.None) : null;
        columns.Clear();
        filters.Clear();
        ordering.Clear();
        if (projected)
        {
            var values = await typed!.ToArrayAsync();
            await Assert.That(values.Length).IsEqualTo(1);
            await Assert.That(values[0]).IsEqualTo(resultId);
        }
        else
        {
            var rows = await plain!.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0][Id]).IsEqualTo(resultId);
        }

        const string sql = "SELECT \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\", \"s\"\"p\".\"t\"\"ab.le\".\"val\" "
            + "FROM \"s\"\"p\".\"t\"\"ab.le\" WHERE \"s\"\"p\".\"t\"\"ab.le\".\"val\" = @p0 "
            + "AND \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\" IS NOT NULL AND \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\" >= @p2 "
            + "ORDER BY \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\" DESC, \"s\"\"p\".\"t\"\"ab.le\".\"val\" ASC LIMIT @limit OFFSET @offset";
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(sql);
        const int parameterCount = 4;
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        await Assert.That(command.Parameters["@p0"].Value).IsEqualTo(FilterValue);
        await Assert.That(command.Parameters["@p2"].Value).IsEqualTo(minimum);
        await Assert.That(command.Parameters["@limit"].Value).IsEqualTo(limit);
        await Assert.That(command.Parameters["@offset"].Value).IsEqualTo(offset);
    }

    /// <summary>SQLite offset-only scans use LIMIT -1 and keep the offset parameterized.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OffsetWithoutLimitUsesSqliteSentinel()
    {
        const long offset = 3;
        var connection = new RecordingConnection();
        var database = SqliteLive.Connect(() => connection);
        var options = new RelationalScan { OrderBy = [new(Id, false)], Offset = offset };
        _ = await SqliteLive.ScanAsync(database, Table, Schema, options, CancellationToken.None).ToArrayAsync();
        var command = connection.Commands[0];
        const string sql = "SELECT * FROM \"s\"\"p\".\"t\"\"ab.le\" ORDER BY \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\" ASC LIMIT -1 OFFSET @offset";
        await Assert.That(command.CommandText).IsEqualTo(sql);
        await Assert.That(command.Parameters.Count).IsEqualTo(1);
        await Assert.That(command.Parameters["@offset"].Value).IsEqualTo(offset);
    }
}
