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
        var nested = await database.Current.QuerySql(nestedSql, token).SingleAsync(token).ConfigureAwait(false);
        const long expectedCount = 2L;
        if (nested["kind"] is not "ARRAY" || nested["count"] is not expectedCount
            || nested["name"] is not "sensor" || nested["reading"] is not "9" || nested["missing"] is not false)
        {
            return false;
        }

        return await VerifyScalarsAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks scalar retrieval and collection operations.</summary>
    /// <param name="database">Database used for the queries.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Whether scalar and aggregate checks passed.</returns>
    private static async Task<bool> VerifyScalarsAsync(Database database, CancellationToken token)
    {
        const string mixedSql = "SELECT VARIANT_TYPE(value) AS kind, CAST(value AS VARCHAR) AS text FROM variant_smoke WHERE id = 2";
        var number = await database.Current.QuerySql(mixedSql, token).SingleAsync(token).ConfigureAwait(false);
        const string textSql = "SELECT VARIANT_TYPE(value) AS kind, CAST(value AS VARCHAR) AS text FROM variant_smoke WHERE id = 3";
        var text = await database.Current.QuerySql(textSql, token).SingleAsync(token).ConfigureAwait(false);
        var nullRow = await database.Current.QuerySql("SELECT value FROM variant_smoke WHERE id = 4", token).SingleAsync(token).ConfigureAwait(false);
        if (number["kind"] is not "INT32" || number["text"] is not "42"
            || text["kind"] is not "VARCHAR" || text["text"] is not "ready" || nullRow["value"] is not null)
        {
            return false;
        }

        return await VerifyAggregatesAsync(database, token).ConfigureAwait(false)
            && await VerifyCanonicalValuesAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks variant array and object aggregates through scalar projections.</summary>
    /// <param name="database">Database containing the smoke data.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Whether both aggregates retain their contents.</returns>
    private static async Task<bool> VerifyAggregatesAsync(Database database, CancellationToken token)
    {
        const string arraySql = "SELECT VARIANT_TYPE(items) AS kind, VARIANT_ARRAY_LENGTH(items) AS count "
            + "FROM (SELECT VARIANT_GROUP_ARRAY(value) AS items FROM variant_smoke) grouped";
        var array = await database.Current.QuerySql(arraySql, token).SingleAsync(token).ConfigureAwait(false);
        const long expectedCount = 4L;

        const string objectSql = "SELECT VARIANT_TYPE(items) AS kind, VARIANT_EXTRACT_STRING(items, '$.sensor') AS sensor, "
            + "VARIANT_EXTRACT_STRING(items, '$.status') AS status FROM "
            + "(SELECT VARIANT_GROUP_OBJECT(name, value) AS items FROM "
            + "(VALUES ('sensor', CAST(42 AS VARIANT)), ('status', CAST('ready' AS VARIANT))) pairs(name, value)) grouped";
        var obj = await database.Current.QuerySql(objectSql, token).SingleAsync(token).ConfigureAwait(false);

        return array["kind"] is "ARRAY" && array["count"] is expectedCount
            && obj["kind"] is "OBJECT" && obj["sensor"] is "42" && obj["status"] is "ready";
    }

    /// <summary>Checks logical comparison and canonicalization of equivalent objects.</summary>
    /// <param name="database">Database used for the queries.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Whether equivalent objects compare and normalize equally.</returns>
    private static async Task<bool> VerifyCanonicalValuesAsync(Database database, CancellationToken token)
    {
        const string sql = "SELECT VARIANT_COMPARATOR(CAST(struct_pack(a := 1, b := 2) AS VARIANT)) = "
            + "VARIANT_COMPARATOR(CAST(struct_pack(b := 2, a := 1) AS VARIANT)) AS equal, "
            + "VARIANT_COMPARATOR(CAST(struct_pack(a := 1, b := 2) AS VARIANT)) = "
            + "VARIANT_COMPARATOR(CAST(struct_pack(a := 1, b := 3) AS VARIANT)) AS different, "
            + "CAST(VARIANT_NORMALIZE(CAST(struct_pack(a := 1, b := 2) AS VARIANT)) AS VARCHAR) = "
            + "CAST(VARIANT_NORMALIZE(CAST(struct_pack(b := 2, a := 1) AS VARIANT)) AS VARCHAR) AS normalized";
        var row = await database.Current.QuerySql(sql, token).SingleAsync(token).ConfigureAwait(false);
        return row["equal"] is true && row["different"] is false && row["normalized"] is true;
    }
}
