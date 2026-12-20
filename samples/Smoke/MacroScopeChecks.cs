// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks typed macro arguments and temporary macro scope in published applications.</summary>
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
        var permanent = await database.Current.QuerySql(query, token).SingleAsync().ConfigureAwait(false);

        _ = await database.ExecuteSqlAsync("CREATE TEMP MACRO smoke_offset(x INTEGER, y := 2) AS x * y", token).ConfigureAwait(false);
        var temporary = await database.Current.QuerySql(query, token).SingleAsync().ConfigureAwait(false);

        _ = await database.ExecuteSqlAsync("DROP MACRO smoke_offset", token).ConfigureAwait(false);
        var restored = await database.Current.QuerySql(query, token).SingleAsync().ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("DROP MACRO smoke_offset", token).ConfigureAwait(false);

        return permanent[defaultName] is permanentDefault && permanent[explicitName] is permanentExplicit
            && temporary[defaultName] is temporaryDefault && temporary[explicitName] is temporaryExplicit
            && restored[defaultName] is permanentDefault && restored[explicitName] is permanentExplicit;
    }
}
