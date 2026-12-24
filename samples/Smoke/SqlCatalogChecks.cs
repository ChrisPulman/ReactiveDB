// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks SQL catalog discovery in published applications.</summary>
internal static class SqlCatalogChecks
{
    /// <summary>Verifies standalone SQL features in the package consumer.</summary>
    /// <returns>Whether each check succeeded.</returns>
    internal static async Task<bool> VerifyAsync() =>
        await VerifyCatalogAsync().ConfigureAwait(false)
        && await Bm25DeltaChecks.VerifyAsync().ConfigureAwait(false)
        && await SqlFtsChecks.VerifyAsync().ConfigureAwait(false)
        && await AttachedDatabaseChecks.VerifyAsync().ConfigureAwait(false);

    /// <summary>Verifies a schema, its relations, and the active schema setting.</summary>
    /// <returns>Whether the catalog and setting expose the expected names.</returns>
    private static async Task<bool> VerifyCatalogAsync()
    {
        await SignatureChecks.VerifyAsync().ConfigureAwait(false);
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA smoke_catalog", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_catalog.items (id INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE VIEW smoke_catalog.item_view AS SELECT id FROM smoke_catalog.items", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("SET schema = 'smoke_catalog'", token).ConfigureAwait(false);

        var schema = await database.Current.QuerySql("SELECT schema_name FROM reactivedb_schemas() WHERE schema_name = 'smoke_catalog'", token).SingleAsync().ConfigureAwait(false);
        var table = await database.Current.QuerySql("SELECT table_name FROM reactivedb_tables() WHERE table_name = 'items'", token).SingleAsync().ConfigureAwait(false);
        var view = await database.Current.QuerySql("SELECT view_name FROM reactivedb_views() WHERE view_name = 'item_view'", token).SingleAsync().ConfigureAwait(false);
        var setting = await database.Current.QuerySql("SELECT current_setting('schema') AS active_schema", token).SingleAsync().ConfigureAwait(false);
        return schema["schema_name"] is "smoke_catalog" && table["table_name"] is "items"
            && view["view_name"] is "item_view" && setting["active_schema"] is "smoke_catalog";
    }
}
