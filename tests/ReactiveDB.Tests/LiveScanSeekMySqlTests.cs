// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks MySQL keyset scans through the public adapter.</summary>
public sealed class LiveScanSeekMySqlTests
{
    /// <summary>Table with a quoted identifier delimiter.</summary>
    private const string Table = "t`x";

    /// <summary>First seek key.</summary>
    private const int FirstKey = 42;

    /// <summary>Seek page size.</summary>
    private const long PageSize = 7;

    /// <summary>Non-identifier value bound in the filter.</summary>
    private const string FilterValue = "x' OR 1=1 --";

    /// <summary>Seek value bound for the descending second key.</summary>
    private const string SecondKey = "z`tail";

    /// <summary>Both overloads preserve qualified quoting and parameter order.</summary>
    /// <param name="projected">Whether to use the typed projection.</param>
    /// <param name="schema">Optional schema with a delimiter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, null)]
    [Arguments(true, null)]
    [Arguments(false, "s`x")]
    [Arguments(true, "s`x")]
    public async Task AfterQuotesAndBinds(bool projected, string? schema)
    {
        const int parameterCount = 4;
        var connection = CreateConnection();
        var database = MySqlLive.Connect(() => connection);
        var options = new RelationalScan
        {
            Columns = ["i`d", "l`abel"],
            Filters = [new("f`lag", RelationalComparison.Equal, FilterValue)],
            OrderBy = [new("i`d", false), new("l`abel", true)],
            After = [FirstKey, SecondKey],
            Limit = PageSize,
        };
        if (projected)
        {
            var rows = await MySqlLive.ScanAsync(database, Table, schema, options, static row => row.GetInt32(0), CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]).IsEqualTo(FirstKey);
        }
        else
        {
            var rows = await MySqlLive.ScanAsync(database, Table, schema, options, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["value"]).IsEqualTo(FirstKey);
        }

        var table = schema is null ? "`t``x`" : "`s``x`.`t``x`";
        var id = $"{table}.`i``d`";
        var label = $"{table}.`l``abel`";
        var expected = $"SELECT {id}, {label} FROM {table} WHERE {table}.`f``lag` = @p0 "
            + $"AND ({id} > @after0 OR ({id} = @after0 AND ({label} < @after1 OR {label} IS NULL))) "
            + $"ORDER BY {id} ASC, {label} DESC LIMIT @limit";
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(expected);
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        await Assert.That(command.Parameters[0].ParameterName).IsEqualTo("@p0");
        await Assert.That(command.Parameters[0].Value).IsEqualTo(FilterValue);
        await Assert.That(command.Parameters[1].ParameterName).IsEqualTo("@after0");
        await Assert.That(command.Parameters[1].Value).IsEqualTo(FirstKey);
        await Assert.That(command.Parameters[2].ParameterName).IsEqualTo("@after1");
        await Assert.That(command.Parameters[2].Value).IsEqualTo(SecondKey);
        await Assert.That(command.Parameters[3].ParameterName).IsEqualTo("@limit");
        await Assert.That(command.Parameters[3].Value).IsEqualTo(PageSize);
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>A null ascending cursor is a lower bound without a cursor parameter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AfterNullUsesIsNotNull()
    {
        var connection = CreateConnection();
        var database = MySqlLive.Connect(() => connection);
        var options = new RelationalScan { OrderBy = [new("i`d", false)], After = [DBNull.Value], Limit = PageSize };
        _ = await MySqlLive.ScanAsync(database, Table, null, options, CancellationToken.None).ToArrayAsync();
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo("SELECT * FROM `t``x` WHERE (`t``x`.`i``d` IS NOT NULL) ORDER BY `t``x`.`i``d` ASC LIMIT @limit");
        await Assert.That(command.Parameters.Count).IsEqualTo(1);
        await Assert.That(command.Parameters[0].ParameterName).IsEqualTo("@limit");
        await Assert.That(command.Parameters[0].Value).IsEqualTo(PageSize);
    }

    /// <summary>Creates a provider row for the public scan overloads.</summary>
    /// <returns>A recording connection with one integer row.</returns>
    private static RecordingConnection CreateConnection()
    {
        var results = new DataTable();
        _ = results.Columns.Add("value", typeof(int));
        _ = results.Rows.Add(FirstKey);
        return new RecordingConnection { Results = results };
    }
}
