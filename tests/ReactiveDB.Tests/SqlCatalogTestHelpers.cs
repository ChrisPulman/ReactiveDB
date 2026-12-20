// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Runs SQL scripts and reads the first column as text for schema, temporary and macro tests.</summary>
internal static class SqlCatalogTestHelpers
{
    /// <summary>Runs a setup script, skipping an empty one.</summary>
    /// <param name="database">Database.</param>
    /// <param name="setup">Script.</param>
    /// <returns>Completion.</returns>
    internal static async Task SetupAsync(Database database, string setup)
    {
        if (setup.Length != 0)
        {
            _ = await database.ExecuteBatchAsync(setup, CancellationToken.None);
        }
    }

    /// <summary>Reads the first column of every row as comma-separated text.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Values, with NULL for null.</returns>
    internal static async Task<string> ReadAsync(DatabaseSnapshot snapshot, string sql)
    {
        var values = new List<string>();
        await foreach (var row in snapshot.QuerySql(sql, CancellationToken.None))
        {
            using var first = row.Values.GetEnumerator();
            _ = first.MoveNext();
            values.Add(first.Current is { } value ? Convert.ToString(value, CultureInfo.InvariantCulture)! : "NULL");
        }

        return string.Join(',', values);
    }

    /// <summary>Runs a query or a write script.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>Completion.</returns>
    internal static async Task RunAsync(Database database, string sql)
    {
        var head = sql.TrimStart();
        if (head.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || head.StartsWith("SHOW", StringComparison.OrdinalIgnoreCase)
            || head.StartsWith("DESCRIBE", StringComparison.OrdinalIgnoreCase))
        {
            _ = await ReadAsync(database.Current, sql);
            return;
        }

        _ = await database.ExecuteBatchAsync(sql, CancellationToken.None);
    }

    /// <summary>Checks the exact type of a failure.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="sql">Failing statement.</param>
    /// <param name="error">Expected exception type.</param>
    /// <returns>Completion.</returns>
    internal static async Task RejectsAsync(string setup, string sql, Type error)
    {
        var database = new Database();
        await SetupAsync(database, setup);
        var thrown = await Assert.That(async () => await RunAsync(database, sql)).Throws<Exception>();
        await Assert.That(thrown!.GetType()).IsEqualTo(error);
    }

    /// <summary>Checks the result of a query after a setup script.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="query">Query.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>Completion.</returns>
    internal static async Task ReadsAsync(string setup, string query, string expected)
    {
        var database = new Database();
        await SetupAsync(database, setup);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
    }

    /// <summary>Runs an action with a database path in a fresh directory.</summary>
    /// <param name="action">Action.</param>
    /// <returns>Completion.</returns>
    internal static async Task WithPathAsync(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await action(Path.Combine(directory, "catalog.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
