// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks how queries are prepared before SQL Server stores them.</summary>
public sealed class SqlServerQueryTests
{
    /// <summary>An order that only sorts is removed, and one that selects rows stays.</summary>
    /// <param name="query">Query.</param>
    /// <param name="expected">Expected query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a FROM t ORDER BY a", "SELECT a FROM t")]
    [Arguments("SELECT a FROM t", "SELECT a FROM t")]
    [Arguments("SELECT TOP 5 a FROM t UNION SELECT a FROM [order] ORDER BY a DESC -- end", "SELECT TOP 5 a FROM t UNION SELECT a FROM [order]")]
    [Arguments("SELECT TOP (5) a FROM t ORDER BY a", "SELECT TOP (5) a FROM t ORDER BY a")]
    [Arguments("SELECT a FROM t ORDER BY a OFFSET 5 ROWS", "SELECT a FROM t ORDER BY a OFFSET 5 ROWS")]
    [Arguments("SELECT a FROM t ORDER BY a FOR XML AUTO", "SELECT a FROM t ORDER BY a FOR XML AUTO")]
    [Arguments("SELECT ROW_NUMBER() OVER (ORDER BY a) AS n FROM t", "SELECT ROW_NUMBER() OVER (ORDER BY a) AS n FROM t")]
    public async Task OrderIsRemoved(string query, string expected) => await Assert.That(SqlServerQuery.Unordered(query)).IsEqualTo(expected);

    /// <summary>The server creates a view from the query of a sorted table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SortedQueryBecomesView()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync("CREATE TABLE items (id INT PRIMARY KEY); INSERT INTO items VALUES (1), (2)", CancellationToken.None);
        var view = new TableModel(new(CatalogKind.View, "sorted", scope.Schema), [], [], [], [], []) { Definition = "SELECT id FROM items ORDER BY id DESC" };
        foreach (var step in scope.Session.Dialect.Create(view))
        {
            _ = await scope.Session.ExecuteAsync(step.Sql, CancellationToken.None);
        }

        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT count(*) FROM sorted")).IsEqualTo("2");
    }
}
