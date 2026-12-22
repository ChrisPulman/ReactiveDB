// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks inferred JSON declarations and transformed values under Native AOT.</summary>
internal static class JsonSchemaChecks
{
    /// <summary>Checks empty aggregate and literal transformation table schemas.</summary>
    /// <returns>Whether the declarations and transformed values match.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE json_source (n INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE json_empty AS SELECT JSON_GROUP_ARRAY(n) AS items FROM json_source GROUP BY n",
            token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE json_struct AS SELECT FROM_JSON('{\"name\":\"Ada\",\"scores\":[1,2]}', "
            + "'{\"name\":\"VARCHAR\",\"scores\":[\"INTEGER\"]}') AS value",
            token).ConfigureAwait(false);

        var aggregateColumns = await database.Current.QuerySql("DESCRIBE json_empty", token).ToArrayAsync().ConfigureAwait(false);
        var aggregateRows = await database.Current.QuerySql("SELECT * FROM json_empty", token).ToArrayAsync().ConfigureAwait(false);
        var structColumns = await database.Current.QuerySql("DESCRIBE json_struct", token).ToArrayAsync().ConfigureAwait(false);
        var structRows = await database.Current.QuerySql("SELECT TO_JSON(value) AS result FROM json_struct", token).ToArrayAsync().ConfigureAwait(false);

        return aggregateRows.Length == 0 && aggregateColumns.Length == 1
            && Equals(aggregateColumns[0]["column_name"], "items") && Equals(aggregateColumns[0]["column_type"], "JSON")
            && structColumns.Length == 1 && Equals(structColumns[0]["column_type"], "STRUCT(name VARCHAR, scores INTEGER[])")
            && structRows.Length == 1 && Equals(structRows[0]["result"], "{\"name\":\"Ada\",\"scores\":[1,2]}");
    }
}
