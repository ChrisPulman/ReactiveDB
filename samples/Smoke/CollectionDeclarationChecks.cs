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
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE collection_source (items INTEGER[], entries MAP(VARCHAR, BIGINT))", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE collection_results AS SELECT list_sort(items) AS sorted_items, map_keys(entries) AS entry_keys FROM collection_source",
            token).ConfigureAwait(false);
        var sorted = await database.Current.QuerySql(
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'collection_results' AND column_name = 'sorted_items'",
            token).SingleAsync().ConfigureAwait(false);
        var keys = await database.Current.QuerySql(
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'collection_results' AND column_name = 'entry_keys'",
            token).SingleAsync().ConfigureAwait(false);
        var rows = await database.Current.QuerySql("SELECT * FROM collection_results", token).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != 0 || sorted["data_type"] is not "INTEGER[]" || keys["data_type"] is not "VARCHAR[]")
        {
            throw new InvalidOperationException("Empty collection CTAS declarations were not preserved.");
        }
    }
}
