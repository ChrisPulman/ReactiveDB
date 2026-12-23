// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks scan parameter numbering, limit bounds and literal identifiers.</summary>
public sealed class LiveScanLimitsTests
{
    /// <summary>Number of filter parameters, exceeding one decimal digit.</summary>
    private const int FilterCount = 12;

    /// <summary>MySQL provider selection.</summary>
    private const int MySql = 2;

    /// <summary>SQL Server provider selection.</summary>
    private const int SqlServer = 3;

    /// <summary>Schema name containing a dot.</summary>
    private const string Schema = "sch.ma";

    /// <summary>Table name containing a dot, star and punctuation.</summary>
    private const string Table = "tab.*;drop";

    /// <summary>Column name containing a dot, star and punctuation.</summary>
    private const string Column = "c.*-;!";

    /// <summary>Every provider quotes each whole name and uses invariant parameter suffixes.</summary>
    /// <param name="dialect">Provider selection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(MySql)]
    [Arguments(SqlServer)]
    public async Task LongParameterIndexesAndLiteralIdentifiers(int dialect)
    {
        var filters = new RelationalFilter[FilterCount];
        for (var index = 0; index < filters.Length; index++)
        {
            filters[index] = new(Column, RelationalComparison.Equal, index);
        }

        var options = new RelationalScan { Columns = [Column], Filters = filters, Limit = long.MaxValue };
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var rows = dialect switch
        {
            0 => SqliteLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
            1 => PostgreSqlLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
            MySql => MySqlLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
            _ => SqlServerLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
        };
        await Assert.That((await rows.ToArrayAsync()).Length).IsEqualTo(0);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(ExpectedSql(dialect));
        await Assert.That(command.Parameters.Count).IsEqualTo(FilterCount + 1);
        await Assert.That(command.Parameters.Contains("@p10")).IsTrue();
        await Assert.That(command.Parameters.Contains("@p11")).IsTrue();
        for (var index = 0; index < FilterCount; index++)
        {
            var name = $"@p{index.ToString(CultureInfo.InvariantCulture)}";
            await Assert.That(command.Parameters[name].Value).IsEqualTo(index);
        }

        await Assert.That(command.Parameters["@limit"].Value).IsEqualTo(long.MaxValue);
    }

    /// <summary>Builds the expected SQL from independent literal quoted names.</summary>
    /// <param name="dialect">Provider selection.</param>
    /// <returns>Expected SQL text.</returns>
    private static string ExpectedSql(int dialect)
    {
        var table = dialect switch
        {
            MySql => "`sch.ma`.`tab.*;drop`",
            SqlServer => "[sch.ma].[tab.*;drop]",
            _ => "\"sch.ma\".\"tab.*;drop\"",
        };
        var column = dialect switch
        {
            MySql => $"{table}.`c.*-;!`",
            SqlServer => $"{table}.[c.*-;!]",
            _ => $"{table}.\"c.*-;!\"",
        };
        var conditions = new string[FilterCount];
        for (var index = 0; index < conditions.Length; index++)
        {
            conditions[index] = $"{column} = @p{index.ToString(CultureInfo.InvariantCulture)}";
        }

        var top = dialect == SqlServer ? "TOP (@limit) " : string.Empty;
        var limit = dialect == SqlServer ? string.Empty : " LIMIT @limit";
        return $"SELECT {top}{column} FROM {table} WHERE {string.Join(" AND ", conditions)}{limit}";
    }
}
