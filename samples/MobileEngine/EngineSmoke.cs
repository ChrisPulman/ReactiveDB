// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace MobileEngine;

/// <summary>Runs the same durable engine flow in each native mobile application.</summary>
internal static class EngineSmoke
{
    /// <summary>Commits a row, receives a pushed snapshot, checkpoints, and reopens the file.</summary>
    /// <param name="directory">Private writable application directory.</param>
    /// <param name="token">Application lifetime or timeout cancellation.</param>
    /// <returns>The result to display and retain in the application sandbox.</returns>
    /// <exception cref="InvalidOperationException">The engine returned an unexpected result.</exception>
    internal static async Task<string> RunAsync(string directory, CancellationToken token)
    {
        if (!Environment.Is64BitProcess)
        {
            throw new InvalidOperationException("The mobile engine sample requires a 64-bit process.");
        }

        const int expectedValue = 42;
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"smoke-{Guid.NewGuid():N}.dbrx");
        var schema = new DatabaseSchema();
        long committed;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, token).ConfigureAwait(false))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER)", token).ConfigureAwait(false);
            await using var watch = database.WatchAsync(token).GetAsyncEnumerator(token);
            if (!await watch.MoveNextAsync().ConfigureAwait(false))
            {
                throw new InvalidOperationException("The initial snapshot was not delivered.");
            }

            var before = watch.Current.Version;
            var pending = watch.MoveNextAsync().AsTask();
            _ = await database.ExecuteSqlAsync("INSERT INTO readings VALUES (1, 42)", token).ConfigureAwait(false);
            if (!await pending.ConfigureAwait(false) || watch.Current.Version <= before)
            {
                throw new InvalidOperationException("The committed snapshot was not pushed.");
            }

            var pushed = await watch.Current.QuerySql("SELECT value FROM readings WHERE id = 1", token).SingleAsync(token).ConfigureAwait(false);
            if (Convert.ToInt64(pushed["value"], System.Globalization.CultureInfo.InvariantCulture) != expectedValue)
            {
                throw new InvalidOperationException("The pushed snapshot did not contain the committed row.");
            }

            committed = database.Current.Version;
            await database.CheckpointAsync(token).ConfigureAwait(false);
        }

        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
        {
            var row = await reopened.Current.QuerySql("SELECT value FROM readings WHERE id = 1", token).SingleAsync(token).ConfigureAwait(false);
            if (reopened.Current.Version != committed || Convert.ToInt64(row["value"], System.Globalization.CultureInfo.InvariantCulture) != expectedValue)
            {
                throw new InvalidOperationException("Reopening the checkpoint did not restore the committed row and version.");
            }
        }

        var result = $"PASS: push, checkpoint and reopen; {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}; version {committed}; {path}";
        await File.WriteAllTextAsync(Path.Combine(directory, "result.txt"), result, token).ConfigureAwait(false);
        return result;
    }
}
