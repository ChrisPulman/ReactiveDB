// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks PostgreSQL live scan SQL and parameter binding.</summary>
public sealed class LiveScanPostgreSqlTests
{
    /// <summary>Escaped schema and table in PostgreSQL SQL.</summary>
    private const string Qualified = "\"sch\"\"ema\".\"ta\"\"ble\"";

    /// <summary>Identifier containing a double quote.</summary>
    private const string Identifier = "i\"d";

    /// <summary>Unquoted table name used by the scan.</summary>
    private const string TableName = "ta\"ble";

    /// <summary>Unquoted schema name used by the scan.</summary>
    private const string SchemaName = "sch\"ema";

    /// <summary>Second selected and ordered column.</summary>
    private const string NameColumn = "name";

    /// <summary>Parameter count with a limit.</summary>
    private const int LimitedParameters = 4;

    /// <summary>Parameter count without a limit.</summary>
    private const int OffsetParameters = 3;

    /// <summary>Number of skipped rows.</summary>
    private const long Offset = 2;

    /// <summary>Maximum number of returned rows.</summary>
    private const long Limit = 5;

    /// <summary>Filter and provider fixture value.</summary>
    private const int Minimum = 7;

    /// <summary>String filter value.</summary>
    private const string Excluded = "blocked";

    /// <summary>Both scan overloads use quoted identifiers and parameterized filters and paging.</summary>
    /// <param name="typed">Whether to use the typed projection overload.</param>
    /// <param name="limited">Whether to include a limit before the offset.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task EscapingFiltersAndPaging(bool typed, bool limited)
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(Minimum);
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        var options = new RelationalScan
        {
            Columns = [Identifier, NameColumn],
            Filters =
            [
                new(Identifier, RelationalComparison.GreaterThanOrEqual, Minimum),
                new("null\"col", RelationalComparison.Equal, null),
                new("flag", RelationalComparison.NotEqual, DBNull.Value),
                new(NameColumn, RelationalComparison.NotEqual, Excluded),
            ],
            OrderBy = [new(NameColumn, true), new(Identifier, false)],
            Offset = Offset,
            Limit = limited ? Limit : null,
        };

        if (typed)
        {
            var stream = PostgreSqlLive.ScanAsync(database, TableName, SchemaName, options, static record => record.GetInt32(0), CancellationToken.None);
            await Assert.That(connection.Commands.Count).IsEqualTo(0);
            var rows = await stream.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]).IsEqualTo(Minimum);
        }
        else
        {
            var stream = PostgreSqlLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None);
            await Assert.That(connection.Commands.Count).IsEqualTo(0);
            var rows = await stream.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["value"]).IsEqualTo(Minimum);
        }

        var sql = $"SELECT {Qualified}.\"i\"\"d\", {Qualified}.\"name\" FROM {Qualified} "
            + $"WHERE {Qualified}.\"i\"\"d\" >= @p0 AND {Qualified}.\"null\"\"col\" IS NULL AND {Qualified}.\"flag\" IS NOT NULL "
            + $"AND {Qualified}.\"name\" <> @p3 ORDER BY {Qualified}.\"name\" DESC, {Qualified}.\"i\"\"d\" ASC"
            + (limited ? " LIMIT @limit" : string.Empty) + " OFFSET @offset";
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(sql);
        await Assert.That(command.Parameters.Count).IsEqualTo(limited ? LimitedParameters : OffsetParameters);
        await Assert.That(command.Parameters["@p0"].Value).IsEqualTo(Minimum);
        await Assert.That(command.Parameters["@p3"].Value).IsEqualTo(Excluded);
        await Assert.That(command.Parameters["@offset"].Value).IsEqualTo(Offset);
        if (limited)
        {
            await Assert.That(command.Parameters["@limit"].Value).IsEqualTo(Limit);
        }

        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>A default scan selects all columns and does not add paging parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultScan()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        _ = await PostgreSqlLive.ScanAsync(database, TableName, SchemaName, new(), CancellationToken.None).ToArrayAsync();
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo($"SELECT * FROM {Qualified}");
        await Assert.That(connection.Commands[0].Parameters.Count).IsEqualTo(0);
    }
}
