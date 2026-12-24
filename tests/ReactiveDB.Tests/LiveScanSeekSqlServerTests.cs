// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL Server seek scans through the public APIs.</summary>
public sealed class LiveScanSeekSqlServerTests
{
    /// <summary>Quoted schema and table with escaped closing brackets.</summary>
    private const string Source = "[s]]x].[t]]y]";

    /// <summary>Quoted and qualified ordering column.</summary>
    private const string Key = $"{Source}.[i]]d]";

    /// <summary>Quoted and qualified filter column.</summary>
    private const string Name = $"{Source}.[name]]]";

    /// <summary>Untrusted filter value that must remain a parameter.</summary>
    private const string Filter = "x' OR 1=1 --";

    /// <summary>Lower exclusive bound.</summary>
    private const int Lower = 11;

    /// <summary>Upper exclusive bound.</summary>
    private const int Upper = 25;

    /// <summary>Maximum number of rows.</summary>
    private const long Limit = 5;

    /// <summary>Checks TOP, both bounds, escaped identifiers and parameter order.</summary>
    /// <param name="projected">Whether to use the projected scan overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PublicScanBindsBothExclusiveBounds(bool projected)
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(Lower);
        var connection = new RecordingConnection { Results = table };
        var database = SqlServerLive.Connect(() => connection);
        var options = new RelationalScan
        {
            Columns = ["i]d", "name]"],
            Filters = [new("name]", RelationalComparison.Equal, Filter)],
            OrderBy = [new("i]d", false)],
            After = [Lower],
            Before = [Upper],
            Limit = Limit,
        };

        if (projected)
        {
            var rows = await SqlServerLive.ScanAsync(database, "t]y", "s]x", options, static row => row.GetInt32(0), CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]).IsEqualTo(Lower);
        }
        else
        {
            var rows = await SqlServerLive.ScanAsync(database, "t]y", "s]x", options, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["value"]).IsEqualTo(Lower);
        }

        var command = connection.Commands[0];
        const string sql = $"SELECT TOP (@limit) {Key}, {Name} FROM {Source} "
            + $"WHERE {Name} = @p0 AND ({Key} > @after0) AND ({Key} < @before0 OR {Key} IS NULL) "
            + $"ORDER BY {Key} ASC";
        await Assert.That(command.CommandText).IsEqualTo(sql);
        const int parameterCount = 4;
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        await Assert.That(command.Parameters[0].ParameterName).IsEqualTo("@p0");
        await Assert.That(command.Parameters[0].Value).IsEqualTo(Filter);
        await Assert.That(command.Parameters[1].ParameterName).IsEqualTo("@after0");
        await Assert.That(command.Parameters[1].Value).IsEqualTo(Lower);
        await Assert.That(command.Parameters[2].ParameterName).IsEqualTo("@before0");
        await Assert.That(command.Parameters[2].Value).IsEqualTo(Upper);
        await Assert.That(command.Parameters[3].ParameterName).IsEqualTo("@limit");
        await Assert.That(command.Parameters[3].Value).IsEqualTo(Limit);
        await Assert.That(command.CommandText.Contains(Filter, StringComparison.Ordinal)).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
