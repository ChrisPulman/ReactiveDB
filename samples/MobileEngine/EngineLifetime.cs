// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB;

namespace MobileEngine;

/// <summary>Keeps one database across launches, so that a test can suspend or end the application at any time and compare what was reported with what is restored.</summary>
internal static class EngineLifetime
{
    /// <summary>Restores the rows of earlier launches, checks that none is missing, and then commits rows until it is cancelled.</summary>
    /// <param name="directory">Private writable application directory.</param>
    /// <param name="report">Receives <c>RESTORED</c> once and <c>COMMITTED</c> after each finished commit.</param>
    /// <param name="token">Application lifetime.</param>
    /// <returns>Completion after cancellation.</returns>
    /// <exception cref="InvalidOperationException">A row of an earlier launch is missing.</exception>
    internal static async Task RunAsync(string directory, Action<string> report, CancellationToken token)
    {
        const int pause = 20;
        _ = Directory.CreateDirectory(directory);
        await using var database = await DatabaseFile.OpenAsync(Path.Combine(directory, "lifetime.dbrx"), new(), token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS marks (id INTEGER PRIMARY KEY, written BIGINT)", token).ConfigureAwait(false);
        var state = await database.Current.QuerySql("SELECT count(*) AS n, coalesce(max(id), 0) AS last FROM marks", token).SingleAsync(token).ConfigureAwait(false);
        var last = Convert.ToInt64(state["last"], CultureInfo.InvariantCulture);
        if (Convert.ToInt64(state["n"], CultureInfo.InvariantCulture) != last)
        {
            throw new InvalidOperationException("A committed row of an earlier launch is missing.");
        }

        report(string.Create(CultureInfo.InvariantCulture, $"RESTORED {last}"));
        while (!token.IsCancellationRequested)
        {
            last++;
            var statement = string.Create(CultureInfo.InvariantCulture, $"INSERT INTO marks VALUES ({last}, {Environment.TickCount64})");
            _ = await database.ExecuteSqlAsync(statement, token).ConfigureAwait(false);
            report(string.Create(CultureInfo.InvariantCulture, $"COMMITTED {last}"));
            await Task.Delay(pause, token).ConfigureAwait(false);
        }
    }
}
