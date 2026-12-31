// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Paged;

namespace ReactiveDB.PowerLoss.Guest;

/// <summary>Writes and verifies a deterministic history of column-file commits.</summary>
internal static class PagedWorkload
{
    /// <summary>Rows in one commit, spanning three pages.</summary>
    private const int BatchSize = 2_048;

    /// <summary>Acknowledge the published file and then each complete multi-page batch.</summary>
    /// <param name="path">Column file.</param>
    /// <param name="commits">Number of batches.</param>
    /// <param name="device">Host acknowledgement port.</param>
    /// <param name="send">Writes one record to the port.</param>
    /// <returns>Completion of the workload.</returns>
    internal static async Task RunAsync(string path, int commits, string device, Func<FileStream, string, Task> send)
    {
        await using var ack = new FileStream(device, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1);
        await using var database = await OpenPagedAsync(path).ConfigureAwait(false);
        await send(ack, $"ACK {database.Current.Version} 0").ConfigureAwait(false);
        for (var batch = 1; batch <= commits; batch++)
        {
            var version = await database.AppendAsync(BatchAsync(batch), CancellationToken.None).ConfigureAwait(false);
            await send(ack, $"ACK {version} {database.Current.Count}").ConfigureAwait(false);
        }

        await send(ack, "DONE").ConfigureAwait(false);
    }

    /// <summary>Do not let OpenAsync create a missing database during verification.</summary>
    /// <param name="path">Column file.</param>
    /// <returns>Recovery report for the host.</returns>
    internal static async Task<string> CheckAsync(string path)
    {
        if (!File.Exists(path))
        {
            return "RESULT open=absent version=0 rows=0 prefix=ok integrity=absent";
        }

        await using var database = await OpenPagedAsync(path).ConfigureAwait(false);
        var snapshot = database.Current;
        var rows = 0L;
        await foreach (var row in snapshot.ScanAsync(CancellationToken.None).ConfigureAwait(false))
        {
            rows++;
            if (row[0] != rows || row[1] != ~rows)
            {
                return $"RESULT open=ok prefix=bad-row-{rows} integrity=failed";
            }
        }

        var prefix = rows == snapshot.Count && rows == checked(snapshot.Version * BatchSize) ? "ok" : "incomplete";
        return $"RESULT open=ok version={snapshot.Version} rows={rows} prefix={prefix} integrity=ok";
    }

    /// <summary>Derive keys from the intended batch, independently of the state of the file.</summary>
    /// <param name="batch">One-based commit number.</param>
    /// <returns>Rows in ascending key order.</returns>
    private static async IAsyncEnumerable<long[]> BatchAsync(int batch)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var key = ((batch - 1L) * BatchSize) + 1; key <= (long)batch * BatchSize; key++)
        {
            yield return [key, ~key];
        }
    }

    /// <summary>Share only the schema and cache size between the writer and checker.</summary>
    /// <param name="path">Column file.</param>
    /// <returns>Open database.</returns>
    private static Task<PagedDatabase> OpenPagedAsync(string path)
    {
        const int columns = 2;
        const long cacheBytes = 65_536;
        return PagedDatabase.OpenAsync(path, columns, cacheBytes, CancellationToken.None);
    }
}
