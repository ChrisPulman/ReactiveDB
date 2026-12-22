// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table-function discovery against captured connection catalogs.</summary>
public sealed class SqlPragmaPinnedTablesTests
{
    /// <summary>First alias.</summary>
    private const string FirstAlias = "alpha";

    /// <summary>Projects the identity of each discovered relation under new names.</summary>
    private const string Query = "SELECT database AS catalog_alias, schema AS schema_alias, name AS relation_alias FROM pragma_show_tables_expanded()";

    /// <summary>A captured query retains duplicate relation names and catalog identities after changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandedTableFunctionPinsCatalogsBeforeEnumeration()
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var alpha = new Database();
        var beta = new Database();
        var replacement = new Database();
        _ = await primary.ExecuteSqlAsync("CREATE TABLE shared (id INTEGER)", token);
        _ = await alpha.ExecuteBatchAsync("CREATE TABLE shared (id INTEGER); CREATE SCHEMA reporting; CREATE TABLE reporting.shared (id INTEGER)", token);
        _ = await beta.ExecuteSqlAsync("CREATE TABLE shared (id INTEGER)", token);
        _ = await replacement.ExecuteSqlAsync("CREATE TABLE replacement (id INTEGER)", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(FirstAlias, alpha, false, token);
        await connection.AttachAsync("beta", beta, false, token);

        var captured = connection.QuerySql(Query, token);
        _ = await primary.ExecuteSqlAsync("CREATE TABLE later (id INTEGER)", token);
        _ = await alpha.ExecuteSqlAsync("CREATE TABLE later (id INTEGER)", token);
        await connection.DetachAsync(FirstAlias, token);
        await connection.AttachAsync(FirstAlias, replacement, false, token);

        const string expected = "alpha.main.shared,alpha.reporting.shared,beta.main.shared,reactivedb.main.shared";
        await Assert.That(await IdentitiesAsync(captured)).IsEqualTo(expected);
        await Assert.That(await IdentitiesAsync(captured)).IsEqualTo(expected);
        await Assert.That(await IdentitiesAsync(connection.QuerySql(Query, token)))
            .IsEqualTo("alpha.main.replacement,beta.main.shared,reactivedb.main.later,reactivedb.main.shared");
    }

    /// <summary>Reads projected identities in a deterministic order.</summary>
    /// <param name="rows">Rows from the projected table function.</param>
    /// <returns>Comma-separated identities.</returns>
    private static async Task<string> IdentitiesAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        var names = new List<string>();
        await foreach (var row in rows)
        {
            names.Add($"{row["catalog_alias"]}.{row["schema_alias"]}.{row["relation_alias"]}");
        }

        names.Sort(StringComparer.Ordinal);
        return string.Join(',', names);
    }
}
