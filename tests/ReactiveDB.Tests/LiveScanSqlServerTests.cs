// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL Server live scan SQL and bound values through both public overloads.</summary>
public sealed class LiveScanSqlServerTests
{
    /// <summary>Schema containing a closing bracket.</summary>
    private const string Schema = "s]x";

    /// <summary>Table containing a closing bracket.</summary>
    private const string Table = "t]y";

    /// <summary>Fully quoted source identifier.</summary>
    private const string Source = "[s]]x].[t]]y]";

    /// <summary>Qualified escaped integer column.</summary>
    private const string IntegerColumn = $"{Source}.[x]]col]";

    /// <summary>Qualified text column.</summary>
    private const string TextColumn = $"{Source}.[name]";

    /// <summary>Unquoted integer column name.</summary>
    private const string KeyName = "x]col";

    /// <summary>Unquoted text column name.</summary>
    private const string TextName = "name";

    /// <summary>Limit parameter name.</summary>
    private const string LimitParameter = "@limit";

    /// <summary>Expected recorded row value.</summary>
    private const int RowValue = 7;

    /// <summary>Typed filter value.</summary>
    private const int FilterValue = 42;

    /// <summary>Bound top count.</summary>
    private const long Limit = 5;

    /// <summary>Bound offset count.</summary>
    private const long Offset = 3;

    /// <summary>Untrusted value must be bound instead of inserted into command text.</summary>
    private const string TextValue = "x' OR 1=1 --";

    /// <summary>Checks TOP, escaped identifiers, null filters and original filter-index parameter names.</summary>
    /// <param name="projected">Whether to use the typed projection overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TopWithFilters(bool projected)
    {
        var connection = Connection();
        var database = SqlServerLive.Connect(() => connection);
        var options = new RelationalScan
        {
            Columns = [KeyName, TextName],
            Filters =
            [
                new(KeyName, RelationalComparison.GreaterThanOrEqual, FilterValue),
                new(TextName, RelationalComparison.NotEqual, null),
                new("note", RelationalComparison.Equal, DBNull.Value),
                new(TextName, RelationalComparison.Equal, TextValue),
            ],
            OrderBy = [new(TextName, true), new(KeyName, false)],
            Limit = Limit,
        };
        await ReadAsync(database, connection, options, projected);
        var command = connection.Commands[0];
        const string sql = $"SELECT TOP (@limit) {IntegerColumn}, {TextColumn} FROM {Source} "
            + $"WHERE {IntegerColumn} >= @p0 AND {TextColumn} IS NOT NULL AND {Source}.[note] IS NULL AND {TextColumn} = @p3 "
            + $"ORDER BY {TextColumn} DESC, {IntegerColumn} ASC";
        await Assert.That(command.CommandText).IsEqualTo(sql);
        const int parameterCount = 3;
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        await Assert.That(command.Parameters["@p0"].Value).IsEqualTo(FilterValue);
        await Assert.That(command.Parameters["@p3"].Value).IsEqualTo(TextValue);
        await Assert.That(command.Parameters[LimitParameter].Value).IsEqualTo(Limit);
        await Assert.That(command.CommandText.Contains(TextValue, StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>Checks OFFSET with and without FETCH NEXT on each overload.</summary>
    /// <param name="projected">Whether to use the typed projection overload.</param>
    /// <param name="fetch">Whether the window has a limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task OffsetPaging(bool projected, bool fetch)
    {
        const int fetchParameterCount = 2;
        var connection = Connection();
        var database = SqlServerLive.Connect(() => connection);
        var options = new RelationalScan { OrderBy = [new(KeyName, true)], Offset = Offset, Limit = fetch ? Limit : null };
        await ReadAsync(database, connection, options, projected);
        var command = connection.Commands[0];
        var sql = $"SELECT * FROM {Source} ORDER BY {IntegerColumn} DESC OFFSET @offset ROWS"
            + (fetch ? " FETCH NEXT @limit ROWS ONLY" : string.Empty);
        await Assert.That(command.CommandText).IsEqualTo(sql);
        await Assert.That(command.Parameters.Count).IsEqualTo(fetch ? fetchParameterCount : 1);
        await Assert.That(command.Parameters["@offset"].Value).IsEqualTo(Offset);
        if (fetch)
        {
            await Assert.That(command.Parameters[LimitParameter].Value).IsEqualTo(Limit);
        }
    }

    /// <summary>A limit alone uses TOP without adding an ordering requirement.</summary>
    /// <param name="projected">Whether to use the typed projection overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TopWithoutOrdering(bool projected)
    {
        var connection = Connection();
        var database = SqlServerLive.Connect(() => connection);
        await ReadAsync(database, connection, new RelationalScan { Limit = Limit }, projected);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo($"SELECT TOP (@limit) * FROM {Source}");
        await Assert.That(command.Parameters.Count).IsEqualTo(1);
        await Assert.That(command.Parameters[LimitParameter].Value).IsEqualTo(Limit);
    }

    /// <summary>Creates one detached row for the recording provider.</summary>
    /// <returns>Connection with query results.</returns>
    private static RecordingConnection Connection()
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(RowValue);
        return new RecordingConnection { Results = table };
    }

    /// <summary>Enumerates a scan using the requested API and checks deferred connection ownership.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="connection">Recording provider connection.</param>
    /// <param name="options">Scan options.</param>
    /// <param name="projected">Whether to use the typed overload.</param>
    /// <returns>Test completion.</returns>
    private static async Task ReadAsync(RelationalDatabase database, RecordingConnection connection, RelationalScan options, bool projected)
    {
        if (projected)
        {
            var query = SqlServerLive.ScanAsync(database, Table, Schema, options, static row => row.GetInt32(0), CancellationToken.None);
            await Assert.That(connection.Commands.Count).IsEqualTo(0);
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]).IsEqualTo(RowValue);
        }
        else
        {
            var query = SqlServerLive.ScanAsync(database, Table, Schema, options, CancellationToken.None);
            await Assert.That(connection.Commands.Count).IsEqualTo(0);
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["value"]).IsEqualTo(RowValue);
        }

        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Disposed).IsTrue();
    }
}
