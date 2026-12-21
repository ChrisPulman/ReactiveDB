// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks typed arguments, temporary scope, and schema resolution for macros in published applications.</summary>
internal static class MacroScopeChecks
{
    /// <summary>Verifies defaults and that dropping a temporary macro reveals the permanent definition.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether all macro results match their expected values.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const string defaultName = "default_value";
        const string explicitName = "explicit_value";
        const int permanentDefault = 5;
        const int permanentExplicit = 10;
        const int temporaryDefault = 6;
        const int temporaryExplicit = 21;
        const string query = "SELECT smoke_offset(3) AS default_value, smoke_offset(3, 7) AS explicit_value";
        var token = CancellationToken.None;

        _ = await database.ExecuteSqlAsync("CREATE MACRO smoke_offset(x INTEGER, y := 2) AS x + y", token).ConfigureAwait(false);
        var permanent = await database.Current.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);

        _ = await database.ExecuteSqlAsync("CREATE TEMP MACRO smoke_offset(x INTEGER, y := 2) AS x * y", token).ConfigureAwait(false);
        var temporary = await database.Current.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);

        _ = await database.ExecuteSqlAsync("DROP MACRO smoke_offset", token).ConfigureAwait(false);
        var restored = await database.Current.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("DROP MACRO smoke_offset", token).ConfigureAwait(false);

        return permanent[defaultName] is permanentDefault && permanent[explicitName] is permanentExplicit
            && temporary[defaultName] is temporaryDefault && temporary[explicitName] is temporaryExplicit
            && restored[defaultName] is permanentDefault && restored[explicitName] is permanentExplicit
            && await VerifySchemaResolutionAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks qualified lookup and search path precedence for macros with the same name.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>Whether both path orders and explicitly qualified calls resolve correctly.</returns>
    private static async Task<bool> VerifySchemaResolutionAsync(Database database, CancellationToken token)
    {
        const int MainValue = 4;
        const int ReportingValue = 13;
        const string query = "SELECT smoke_schema_offset(3) AS path_value, main.smoke_schema_offset(3) AS main_value, "
            + "smoke_reporting.smoke_schema_offset(3) AS reporting_value";
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA smoke_reporting", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE MACRO main.smoke_schema_offset(x) AS x + 1", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE MACRO smoke_reporting.smoke_schema_offset(x) AS x + 10", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("SET search_path = 'smoke_reporting,main'", token).ConfigureAwait(false);
        var reportingFirst = await database.Current.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("SET search_path = 'main,smoke_reporting'", token).ConfigureAwait(false);
        var mainFirst = await database.Current.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("RESET search_path", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("DROP MACRO smoke_reporting.smoke_schema_offset", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("DROP MACRO main.smoke_schema_offset", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("DROP SCHEMA smoke_reporting", token).ConfigureAwait(false);

        return reportingFirst["path_value"] is ReportingValue && mainFirst["path_value"] is MainValue
            && reportingFirst["main_value"] is MainValue && mainFirst["main_value"] is MainValue
            && reportingFirst["reporting_value"] is ReportingValue && mainFirst["reporting_value"] is ReportingValue;
    }
}
