// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises OPS-05 and the session time zone in the installed Native AOT consumer.</summary>
internal static class SessionZoneChecks
{
    /// <summary>Checks settings and stored instants through journal replay and checkpoint recovery.</summary>
    /// <returns>Completion of the packaged consumer checks.</returns>
    internal static async Task VerifyAsync()
    {
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory("reactivedb-settings-");
        var path = Path.Combine(directory.FullName, "settings.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                await file.CheckpointAsync(token).ConfigureAwait(false);
                await CheckSettingsAsync(file).ConfigureAwait(false);
                _ = await file.ExecuteSqlAsync("CREATE TABLE moments (z TIMESTAMPTZ DEFAULT '2024-07-01 00:00:00')", token).ConfigureAwait(false);
                _ = await file.ExecuteSqlAsync("INSERT INTO moments VALUES ('2024-07-01 12:00:00')", token).ConfigureAwait(false);
                await CheckAsync(file, "2024-07-01 12:00:00-04:00").ConfigureAwait(false);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                await CheckAsync(replayed, "2024-07-01 16:00:00+00:00").ConfigureAwait(false);
                await replayed.CheckpointAsync(token).ConfigureAwait(false);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
            await CheckAsync(recovered, "2024-07-01 16:00:00+00:00").ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the normalized capacity, a rejected value, reset and the zone name.</summary>
    /// <param name="file">Open file.</param>
    /// <returns>Completion of value checks.</returns>
    /// <exception cref="InvalidOperationException">A setting differs from its expected value.</exception>
    private static async Task CheckSettingsAsync(DatabaseFile file)
    {
        const long capacity = 128_000_000;
        const string sql = "SELECT current_setting('memory_limit') AS memory, current_setting('TimeZone') AS zone";
        var token = CancellationToken.None;
        _ = await file.ExecuteSqlAsync("SET memory_limit = '128MB'", token).ConfigureAwait(false);
        _ = await file.ExecuteSqlAsync("SET SESSION TimeZone = 'america/new_york'", token).ConfigureAwait(false);
        var rejected = false;
        try
        {
            _ = await file.ExecuteSqlAsync("SET memory_limit = -1", token).ConfigureAwait(false);
        }
        catch (FormatException)
        {
            rejected = true;
        }

        var changed = await file.Current.QuerySql(sql, token).SingleAsync().ConfigureAwait(false);
        _ = await file.ExecuteSqlAsync("RESET memory_limit", token).ConfigureAwait(false);
        var reset = await file.Current.QuerySql(sql, token).SingleAsync().ConfigureAwait(false);
        if (!rejected || changed["memory"] is not capacity || changed["zone"] is not "America/New_York" || reset["memory"] is not long.MaxValue)
        {
            throw new InvalidOperationException("OPS-05 session settings failed.");
        }
    }

    /// <summary>Checks the stored instant in the zone of the handle.</summary>
    /// <param name="file">Open file.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Completion of the check.</returns>
    /// <exception cref="InvalidOperationException">The instant differs from its expected text.</exception>
    private static async Task CheckAsync(DatabaseFile file, string expected)
    {
        var row = await file.Current.QuerySql("SELECT z::VARCHAR AS z FROM moments", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["z"] as string != expected)
        {
            throw new InvalidOperationException("Session time zone recovery failed.");
        }
    }
}
