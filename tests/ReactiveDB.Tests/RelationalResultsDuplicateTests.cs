// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks duplicate result names in later provider result sets.</summary>
public sealed class RelationalResultsDuplicateTests
{
    /// <summary>Initial result value.</summary>
    private const int FirstValue = 9;

    /// <summary>First duplicate column value.</summary>
    private const int SecondValue = 2;

    /// <summary>Second duplicate column value.</summary>
    private const int ThirdValue = 3;

    /// <summary>Expected sum of values in the duplicate-named result.</summary>
    private const int CombinedValue = 5;

    /// <summary>Provider command text.</summary>
    private const string Sql = "query";

    /// <summary>Dictionary scans reject duplicate names in a later result, even if it is empty.</summary>
    /// <param name="session">Whether to scan inside a transaction session.</param>
    /// <param name="empty">Whether the second result has no rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task DictionaryRejectsLaterDuplicateNames(bool session, bool empty)
    {
        using var first = FirstTable();
        using var second = SecondTable(empty);
        var connection = CreateConnection(first, second);
        var database = new RelationalDatabase(() => connection);
        if (session)
        {
            await database.TransactionAsync(
                static async (scope, token) =>
                {
                    await CheckRejectedAsync(scope.QueryMultipleAsync(static command => command.CommandText = Sql, null, token));
                    _ = await scope.ExecuteAsync(static command => command.CommandText = Sql, null, token);
                },
                CancellationToken.None);
            await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        }
        else
        {
            await CheckRejectedAsync(database.QueryMultipleAsync(static command => command.CommandText = Sql, null, CancellationToken.None));
        }

        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Ordinal projections accept duplicate names and retain result indexes.</summary>
    /// <param name="session">Whether to scan inside a transaction session.</param>
    /// <param name="empty">Whether the second result has no rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task TypedProjectionAcceptsDuplicateNames(bool session, bool empty)
    {
        using var first = FirstTable();
        using var second = SecondTable(empty);
        var connection = CreateConnection(first, second);
        var database = new RelationalDatabase(() => connection);
        if (session)
        {
            await database.TransactionAsync(
                async (scope, token) =>
                {
                    var rows = await scope.QueryMultipleAsync(static command => command.CommandText = Sql, null, Project, token).ToArrayAsync(token);
                    await CheckTypedAsync(rows, empty);
                },
                CancellationToken.None);
            await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        }
        else
        {
            var rows = await database.QueryMultipleAsync(static command => command.CommandText = Sql, null, Project, CancellationToken.None).ToArrayAsync();
            await CheckTypedAsync(rows, empty);
        }

        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Checks successful initial rows followed by schema rejection.</summary>
    /// <param name="rows">Result stream.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckRejectedAsync(IAsyncEnumerable<RelationalResult<IReadOnlyDictionary<string, object?>>> rows)
    {
        await using var cursor = rows.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.ResultIndex).IsEqualTo(0);
        await Assert.That(cursor.Current.RowIndex).IsEqualTo(0L);
        await Assert.That(cursor.Current.Value["start"]).IsEqualTo(FirstValue);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks projected values and per-result row indices.</summary>
    /// <param name="rows">Projected result rows.</param>
    /// <param name="empty">Whether the second result was empty.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckTypedAsync(RelationalResult<int>[] rows, bool empty)
    {
        await Assert.That(rows.Length).IsEqualTo(empty ? 1 : SecondValue);
        await Assert.That(rows[0].ResultIndex).IsEqualTo(0);
        await Assert.That(rows[0].RowIndex).IsEqualTo(0L);
        await Assert.That(rows[0].Value).IsEqualTo(FirstValue);
        if (empty)
        {
            return;
        }

        await Assert.That(rows[1].ResultIndex).IsEqualTo(1);
        await Assert.That(rows[1].RowIndex).IsEqualTo(0L);
        await Assert.That(rows[1].Value).IsEqualTo(CombinedValue);
    }

    /// <summary>Projects by ordinal without consulting column names.</summary>
    /// <param name="index">Result-set index.</param>
    /// <param name="record">Current record.</param>
    /// <returns>Projected value.</returns>
    private static int Project(int index, IDataRecord record) => index == 0 ? record.GetInt32(0) : record.GetInt32(0) + record.GetInt32(1);

    /// <summary>Creates a connection whose reader exposes both tables.</summary>
    /// <param name="first">First result set.</param>
    /// <param name="second">Second result set.</param>
    /// <returns>Recording connection.</returns>
    private static RecordingConnection CreateConnection(DataTable first, DataTable second) =>
        new() { ReaderFactory = _ => new DataTableReader([first, second]) };

    /// <summary>Creates one uniquely named first-result row.</summary>
    /// <returns>First table.</returns>
    private static DataTable FirstTable()
    {
        var table = new DataTable();
        _ = table.Columns.Add("start", typeof(int));
        _ = table.Rows.Add(FirstValue);
        return table;
    }

    /// <summary>Creates a result whose names differ only by case.</summary>
    /// <param name="empty">Whether to omit its data row.</param>
    /// <returns>Second table.</returns>
    private static DataTable SecondTable(bool empty)
    {
        var table = new DataTable();
        _ = table.Columns.Add("Name", typeof(int));
        _ = table.Columns.Add("name", typeof(int));
        if (!empty)
        {
            _ = table.Rows.Add(SecondValue, ThirdValue);
        }

        return table;
    }
}
