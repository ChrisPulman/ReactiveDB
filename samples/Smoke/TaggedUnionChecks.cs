// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks tagged union promotion and typed inactive members under Native AOT.</summary>
internal static class TaggedUnionChecks
{
    /// <summary>Verifies distinct UNION_VALUE tags survive UNION ALL and preserve extract declarations.</summary>
    /// <returns>Completion of tagged union verification.</returns>
    /// <exception cref="InvalidOperationException">Tags, active members or inactive member types are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const int member = 42;
        const int expectedRows = 2;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE tagged_choices AS SELECT union_value(number := 42) AS choice UNION ALL SELECT union_value(text := 'hello') AS choice",
            token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(
            "SELECT union_tag(choice) AS tag, union_extract(choice, 'number') AS n, union_extract(choice, 'text') AS s FROM tagged_choices ORDER BY tag",
            token).ToArrayAsync(token).ConfigureAwait(false);
        if (rows.Length != expectedRows || !ValidMembers(rows, member))
        {
            throw new InvalidOperationException("Tagged union promotion smoke failed.");
        }

        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE inactive_members AS SELECT union_extract(choice, 'number') AS n FROM tagged_choices WHERE union_tag(choice) = 'text'",
            token).ConfigureAwait(false);
        var inactive = await database.Current.QuerySql("SELECT n FROM inactive_members", token).SingleAsync(token).ConfigureAwait(false);
        var column = await database.Current.QuerySql(
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'inactive_members' AND column_name = 'n'",
            token).SingleAsync(token).ConfigureAwait(false);
        if (inactive["n"] is not null || column["data_type"] is not "INTEGER")
        {
            throw new InvalidOperationException("Inactive union member declaration smoke failed.");
        }
    }

    /// <summary>Checks tag labels, active values and inactive nulls for both promoted variants.</summary>
    /// <param name="rows">Results sorted by tag label.</param>
    /// <param name="member">Expected numeric payload.</param>
    /// <returns>Whether both variants retain their values.</returns>
    private static bool ValidMembers(IReadOnlyDictionary<string, object?>[] rows, int member) =>
        rows[0]["tag"] is "number" && Equals(rows[0]["n"], member) && rows[0]["s"] is null
        && rows[1]["tag"] is "text" && rows[1]["n"] is null && rows[1]["s"] is "hello";
}
