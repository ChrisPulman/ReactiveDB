// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks joins and keyed recursion that spill in published applications.</summary>
internal static class PackedExecutionChecks
{
    /// <summary>Compares each spilled operator with the same query without a memory budget.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether every plan and result matches.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const string probe = "(SELECT i AS id, i % 90 AS k FROM range(120) t(i)) a";
        const string build = "(SELECT (i * 7) % 110 AS k, i AS v FROM range(400) t(i)) b";
        const string keyed = """
            WITH RECURSIVE t(id, v, p) USING KEY (id) AS (
                SELECT i, 0, REPEAT('x', 40) FROM range(160) s(i)
                UNION SELECT id, v + 1, p FROM t WHERE v < id % 3)
            SELECT id, v FROM t
            """;

        return await VerifyQueryAsync(database, $"SELECT id, v FROM {probe} FULL JOIN {build} USING (k)", "join", "packed key join").ConfigureAwait(false)
            && await VerifyQueryAsync(database, $"SELECT id, v FROM {probe} LEFT JOIN {build} ON a.k > b.k + 80", "join", "packed predicate join").ConfigureAwait(false)
            && await VerifyQueryAsync(database, keyed, "recursion_execution", "packed-batch-spill").ConfigureAwait(false);
    }

    /// <summary>Runs one query without a budget and again under a budget that forces temporary files.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="query">Query to compare.</param>
    /// <param name="field">Plan field.</param>
    /// <param name="expected">Expected plan value under the budget.</param>
    /// <returns>Whether the plan, the spill and the ordered rows match.</returns>
    private static async Task<bool> VerifyQueryAsync(Database database, string query, string field, string expected)
    {
        var token = CancellationToken.None;
        var rows = await ReadAsync(database, query).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 65536", token).ConfigureAwait(false);
        try
        {
            var planned = false;
            var spilled = false;
            await foreach (var row in database.Current.QuerySql($"EXPLAIN ANALYZE {query}", token).ConfigureAwait(false))
            {
                planned |= Equals(row["explain_key"], field) && Equals(row["explain_value"], expected);
                spilled |= row["explain_key"] is "spill_bytes_written" && row["explain_value"] is not "0";
            }

            return planned && spilled && rows.Count != 0 && rows.SequenceEqual(await ReadAsync(database, query).ConfigureAwait(false));
        }
        finally
        {
            _ = await database.ExecuteSqlAsync("RESET query_memory_bytes", token).ConfigureAwait(false);
        }
    }

    /// <summary>Reads both result columns in order.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="query">Query to read.</param>
    /// <returns>Ordered result values.</returns>
    private static async Task<List<(object? Id, object? Value)>> ReadAsync(Database database, string query)
    {
        var rows = new List<(object? Id, object? Value)>();
        await foreach (var row in database.Current.QuerySql(query, CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add((row["id"], row["v"]));
        }

        return rows;
    }
}
