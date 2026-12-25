// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Verifies collection result declarations in the published Native AOT consumer.</summary>
internal static class CollectionDeclarationChecks
{
    /// <summary>Checks that empty typed inputs retain list element declarations in CTAS.</summary>
    /// <returns>Completion of collection declaration verification.</returns>
    /// <exception cref="InvalidOperationException">An empty CTAS loses its collection declaration.</exception>
    internal static async Task VerifyAsync()
    {
        const string dataType = "data_type";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE collection_source (items INTEGER[], entries MAP(VARCHAR, BIGINT))", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE collection_results AS SELECT list_sort(items) AS sorted_items, map_keys(entries) AS entry_keys, list_sum(items) AS total FROM collection_source",
            token).ConfigureAwait(false);
        var sorted = await database.Current.QuerySql(
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'collection_results' AND column_name = 'sorted_items'",
            token).SingleAsync().ConfigureAwait(false);
        var keys = await database.Current.QuerySql(
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'collection_results' AND column_name = 'entry_keys'",
            token).SingleAsync().ConfigureAwait(false);
        var total = await database.Current.QuerySql(
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'collection_results' AND column_name = 'total'",
            token).SingleAsync().ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO collection_source VALUES ([1,NULL,2],NULL)", token).ConfigureAwait(false);
        var average = await database.Current.QuerySql("SELECT array_aggr(items,'mean') AS result FROM collection_source", token).SingleAsync().ConfigureAwait(false);
        const decimal expected = 1.5M;
        if (total[dataType] is not "HUGEINT" || average["result"] is not expected)
        {
            throw new InvalidOperationException("Typed list total or average was not preserved.");
        }

        var rows = await database.Current.QuerySql("SELECT * FROM collection_results", token).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != 0 || sorted[dataType] is not "INTEGER[]" || keys[dataType] is not "VARCHAR[]")
        {
            throw new InvalidOperationException("Empty collection CTAS declarations were not preserved.");
        }
    }
}
