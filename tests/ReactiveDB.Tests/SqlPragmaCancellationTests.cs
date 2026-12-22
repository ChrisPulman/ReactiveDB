// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation while reading metadata across attached catalogs.</summary>
public sealed class SqlPragmaCancellationTests
{
    /// <summary>Catalog count.</summary>
    private const int CatalogCount = 3;

    /// <summary>Both query and enumerator cancellation stop a scan after its first row.</summary>
    /// <param name="sql">Metadata table-function query.</param>
    /// <param name="producer">Whether to cancel the query token instead of the enumerator token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM pragma_database_list()", false)]
    [Arguments("SELECT * FROM pragma_database_list()", true)]
    [Arguments("SELECT * FROM pragma_show_tables_expanded()", false)]
    [Arguments("SELECT * FROM pragma_show_tables_expanded()", true)]
    public async Task CancellationAfterFirstRowStopsScan(string sql, bool producer)
    {
        var primary = new Database();
        var alpha = new Database();
        var zeta = new Database();
        var none = CancellationToken.None;
        _ = await primary.ExecuteSqlAsync("CREATE TABLE primary_item (id INTEGER)", none);
        _ = await alpha.ExecuteSqlAsync("CREATE TABLE alpha_item (id INTEGER)", none);
        _ = await zeta.ExecuteSqlAsync("CREATE TABLE zeta_item (id INTEGER)", none);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("alpha", alpha, false, none);
        await connection.AttachAsync("zeta", zeta, false, none);

        var expected = await connection.QuerySql(sql, none).ToArrayAsync();
        await Assert.That(expected.Length).IsEqualTo(CatalogCount);
        using var queryToken = new CancellationTokenSource();
        using var enumeratorToken = new CancellationTokenSource();
        var rows = connection.QuerySql(sql, queryToken.Token);
        await using (var cursor = rows.GetAsyncEnumerator(enumeratorToken.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await (producer ? queryToken : enumeratorToken).CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        var retry = await connection.QuerySql(sql, none).ToArrayAsync();
        await Assert.That(retry.Length).IsEqualTo(expected.Length);
    }
}
