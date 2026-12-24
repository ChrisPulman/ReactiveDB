// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite scan-plan diagnostics with a recording provider.</summary>
public sealed class SqliteDiagnosticsExplainTests
{
    /// <summary>Schema containing a quote.</summary>
    private const string Schema = "s\"p";

    /// <summary>Table containing a quote and literal dot.</summary>
    private const string Table = "t\"ab.le";

    /// <summary>Quoted identifier column.</summary>
    private const string Id = "id\"x";

    /// <summary>Text column.</summary>
    private const string Value = "val";

    /// <summary>Filter value kept separate from SQL text.</summary>
    private const string FilterValue = "literal' OR 1=1 --";

    /// <summary>Example plan detail returned by the provider.</summary>
    private const string Detail = "SEARCH t USING INDEX ix";

    /// <summary>Minimum identifier bound to the scan.</summary>
    private const int Minimum = 7;

    /// <summary>Limit bound to the scan.</summary>
    private const long Limit = 10;

    /// <summary>Offset bound to the scan.</summary>
    private const long Offset = 3;

    /// <summary>Number of non-null filter and pagination parameters.</summary>
    private const int ParameterCount = 4;

    /// <summary>Preserves the exact scan SQL and bindings after adding the EXPLAIN prefix.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainUsesIdenticalScanAndParameters()
    {
        var columns = new List<string> { Id, Value };
        var filters = new List<RelationalFilter>
        {
            new(Value, RelationalComparison.Equal, FilterValue),
            new(Id, RelationalComparison.NotEqual, null),
            new(Id, RelationalComparison.GreaterThanOrEqual, Minimum),
        };
        var ordering = new List<RelationalOrder> { new(Id, true), new(Value, false) };
        var options = new RelationalScan { Columns = columns, Filters = filters, OrderBy = ordering, Limit = Limit, Offset = Offset };
        var planConnection = CreateConnection();
        var scanConnection = CreateConnection();
        var planDatabase = SqliteLive.Connect(() => planConnection);
        var scanDatabase = SqliteLive.Connect(() => scanConnection);
        var plan = SqliteLive.ExplainScanAsync(planDatabase, Table, Schema, options, CancellationToken.None);
        var scan = SqliteLive.ScanAsync(scanDatabase, Table, Schema, options, CancellationToken.None);
        await Assert.That(planConnection.Commands.Count).IsEqualTo(0);
        await Assert.That(scanConnection.Commands.Count).IsEqualTo(0);
        columns.Clear();
        filters.Clear();
        ordering.Clear();
        var rows = await plan.ToArrayAsync();
        _ = await scan.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["detail"]).IsEqualTo(Detail);
        var explain = planConnection.Commands[0];
        var ordinary = scanConnection.Commands[0];
        const string sql = "SELECT \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\", \"s\"\"p\".\"t\"\"ab.le\".\"val\" "
            + "FROM \"s\"\"p\".\"t\"\"ab.le\" WHERE \"s\"\"p\".\"t\"\"ab.le\".\"val\" = @p0 "
            + "AND \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\" IS NOT NULL AND \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\" >= @p2 "
            + "ORDER BY \"s\"\"p\".\"t\"\"ab.le\".\"id\"\"x\" DESC, \"s\"\"p\".\"t\"\"ab.le\".\"val\" ASC LIMIT @limit OFFSET @offset";
        await Assert.That(ordinary.CommandText).IsEqualTo(sql);
        await Assert.That(explain.CommandText).IsEqualTo($"EXPLAIN QUERY PLAN {sql}");
        await CheckParametersAsync(explain);
        await CheckParametersAsync(ordinary);
        await Assert.That(explain.Reader!.IsClosed).IsTrue();
        await Assert.That(explain.Disposed).IsTrue();
        await Assert.That(planConnection.Disposed).IsTrue();
        await Assert.That(scanConnection.Disposed).IsTrue();
    }

    /// <summary>Explains a default wildcard scan with no parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainDefaultScan()
    {
        var connection = CreateConnection();
        var database = SqliteLive.Connect(() => connection);
        _ = await SqliteLive.ExplainScanAsync(database, Table, Schema, new(), CancellationToken.None).ToArrayAsync();
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo("EXPLAIN QUERY PLAN SELECT * FROM \"s\"\"p\".\"t\"\"ab.le\"");
        await Assert.That(connection.Commands[0].Parameters.Count).IsEqualTo(0);
    }

    /// <summary>Checks the bound scan values and null-filter parameter gap.</summary>
    /// <param name="command">Recorded provider command.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckParametersAsync(RecordingCommand command)
    {
        await Assert.That(command.Parameters.Count).IsEqualTo(ParameterCount);
        await Assert.That(command.Parameters["@p0"].Value).IsEqualTo(FilterValue);
        await Assert.That(command.Parameters["@p2"].Value).IsEqualTo(Minimum);
        await Assert.That(command.Parameters["@limit"].Value).IsEqualTo(Limit);
        await Assert.That(command.Parameters["@offset"].Value).IsEqualTo(Offset);
    }

    /// <summary>Creates a fake provider row with SQLite query-plan columns.</summary>
    /// <returns>Recording connection.</returns>
    private static RecordingConnection CreateConnection()
    {
        var results = new DataTable();
        _ = results.Columns.Add("id", typeof(long));
        _ = results.Columns.Add("parent", typeof(long));
        _ = results.Columns.Add("notused", typeof(long));
        _ = results.Columns.Add("detail", typeof(string));
        _ = results.Rows.Add(1L, 0L, 0L, Detail);
        return new RecordingConnection { Results = results };
    }
}
