// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises nested and mixed SQL VARIANT values in a packaged application.</summary>
internal static class VariantChecks
{
    /// <summary>Checks nested paths and heterogeneous values stored in a VARIANT column.</summary>
    /// <returns>Whether the values retain their types and contents.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE variant_smoke (id INTEGER, value VARIANT)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO variant_smoke VALUES (1, CAST(struct_pack(name := 'sensor', readings := [7, 9]) AS VARIANT)), "
            + "(2, CAST(42 AS VARIANT)), (3, CAST('ready' AS VARIANT)), (4, NULL)", token).ConfigureAwait(false);

        const string nestedSql = "SELECT VARIANT_TYPE(value, '$.readings') AS kind, "
            + "VARIANT_ARRAY_LENGTH(value, '$.readings') AS count, "
            + "VARIANT_EXTRACT_STRING(value, '$.name') AS name, "
            + "VARIANT_EXTRACT_STRING(value, '$.readings[1]') AS reading, "
            + "VARIANT_EXISTS(value, '$.missing') AS missing FROM variant_smoke WHERE id = 1";
        var nested = await database.Current.QuerySql(nestedSql, token).SingleAsync().ConfigureAwait(false);
        const long expectedCount = 2L;
        if (nested["kind"] is not "ARRAY" || nested["count"] is not expectedCount
            || nested["name"] is not "sensor" || nested["reading"] is not "9" || nested["missing"] is not false)
        {
            return false;
        }

        const string mixedSql = "SELECT VARIANT_TYPE(value) AS kind, CAST(value AS VARCHAR) AS text FROM variant_smoke WHERE id = 2";
        var number = await database.Current.QuerySql(mixedSql, token).SingleAsync().ConfigureAwait(false);
        var text = await database.Current.QuerySql("SELECT VARIANT_TYPE(value) AS kind, CAST(value AS VARCHAR) AS text FROM variant_smoke WHERE id = 3", token).SingleAsync().ConfigureAwait(false);
        var nullRow = await database.Current.QuerySql("SELECT value FROM variant_smoke WHERE id = 4", token).SingleAsync().ConfigureAwait(false);
        return number["kind"] is "INT32" && number["text"] is "42"
            && text["kind"] is "VARCHAR" && text["text"] is "ready" && nullRow["value"] is null;
    }
}
