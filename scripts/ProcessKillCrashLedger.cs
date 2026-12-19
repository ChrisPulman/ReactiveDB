// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Globalization;
using static ReactiveDB.Drills.ProcessKillCrashWorkload;

namespace ReactiveDB.Drills;

/// <summary>Records acknowledgements outside the killed process and checks the files left by each kill against them.</summary>
/// <param name="root">Working directory shared with the child.</param>
internal sealed class ProcessKillCrashLedger(string root)
{
    /// <summary>Highest acknowledged value per kind.</summary>
    private readonly Dictionary<string, long> _acknowledged = [];

    /// <summary>Acknowledged backups and restored databases, by file name.</summary>
    private readonly Dictionary<string, long> _copies = [];

    /// <summary>Gets the number of acknowledgements per kind.</summary>
    internal SortedDictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the number of published copies verified after the last kill.</summary>
    internal int VerifiedCopies { get; private set; }

    /// <summary>Records one acknowledgement line.</summary>
    /// <param name="line">Child output line.</param>
    /// <returns>The kind, or null for a line cut short by the kill.</returns>
    internal string? Record(string line)
    {
        if (line.Split(' ') is not [var kind, var number, var file, "."])
        {
            return null;
        }

        var value = long.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture);
        _acknowledged[kind] = Math.Max(_acknowledged.GetValueOrDefault(kind, -1), value);
        Counts[kind] = Counts.GetValueOrDefault(kind) + 1;
        if (file == NoFile)
        {
            return kind;
        }

        _copies[file] = value;
        return kind;
    }

    /// <summary>Requires the database, every acknowledged copy, and every published file to satisfy the contract.</summary>
    /// <param name="round">Kill round, for diagnostics.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">A check failed.</exception>
    internal async Task VerifyAsync(int round, CancellationToken token)
    {
        var path = Path.Combine(root, DatabaseName);
        var required = Math.Max(_acknowledged.GetValueOrDefault(Commit, -1), _acknowledged.GetValueOrDefault(Checkpoint, -1));
        var rows = await RequirePrefixAsync(await DatabaseIntegrity.CheckAsync(path, new(), token), required, $"round {round} integrity check");
        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await RequirePrefixAsync(reopened.Current, required, $"round {round} reopen");
        }

        await VerifyCopiesAsync(round, token);
        await VerifyExportAsync(round, rows, token);
        await VerifySnapshotAsync(round, rows, token);
    }

    /// <summary>Requires rows 1..n with exact contents at version n + 1, no older than the required version.</summary>
    /// <param name="snapshot">Recovered state.</param>
    /// <param name="required">Lowest acceptable version.</param>
    /// <param name="stage">Diagnostic stage.</param>
    /// <returns>The row count.</returns>
    private static async Task<long> RequirePrefixAsync(DatabaseSnapshot snapshot, long required, string stage)
    {
        long expected = 0;
        await foreach (var row in snapshot.QuerySql(RowsQuery, CancellationToken.None))
        {
            expected++;
            Require(Equals(row[IdColumn], expected) && Equals(row[PayloadColumn], Payload(expected)), $"{stage}: row {expected} differs");
        }

        Require(snapshot.Version == expected + 1 && snapshot.Version >= required, $"{stage}: version {snapshot.Version} with {expected} rows; acknowledged version {required}");
        return expected;
    }

    /// <summary>Fails the test with a description.</summary>
    /// <param name="condition">Required condition.</param>
    /// <param name="failure">Failure description.</param>
    /// <exception cref="InvalidOperationException">The condition is false.</exception>
    private static void Require(bool condition, string failure)
    {
        if (!condition)
        {
            throw new InvalidOperationException(failure);
        }
    }

    /// <summary>Requires every published backup and restored database to be complete at its named version, and every acknowledged one to exist.</summary>
    /// <param name="round">Kill round.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion.</returns>
    private async Task VerifyCopiesAsync(int round, CancellationToken token)
    {
        var verified = 0;
        foreach (var file in Directory.GetFiles(root, $"*{DatabaseFile.FileExtension}"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (string.Equals(Path.GetFileName(file), DatabaseName, StringComparison.Ordinal))
            {
                continue;
            }

            var version = long.Parse(name[(name.IndexOf('-', StringComparison.Ordinal) + 1)..], CultureInfo.InvariantCulture);
            var copy = await DatabaseIntegrity.CheckAsync(file, new(), token);
            _ = await RequirePrefixAsync(copy, version, $"round {round} {name}");
            Require(copy.Version == version, $"round {round} {name} recovered version {copy.Version}, not {version}");
            verified++;
        }

        foreach (var (name, _) in _copies)
        {
            Require(File.Exists(Path.Combine(root, name)), $"round {round}: acknowledged {name} is missing");
        }

        VerifiedCopies = verified;
    }

    /// <summary>Requires the latest Parquet export to be complete and no older than its acknowledgement.</summary>
    /// <param name="round">Kill round.</param>
    /// <param name="rows">Committed rows.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion.</returns>
    private async Task VerifyExportAsync(int round, long rows, CancellationToken token)
    {
        if (!_acknowledged.TryGetValue(Export, out var exported))
        {
            return;
        }

        await using var stream = File.OpenRead(Path.Combine(root, ExportName));
        long expected = 0;
        await foreach (var row in Parquet.ReadAsync(stream, token))
        {
            expected++;
            Require(Equals(row[IdColumn], expected) && Equals(row[PayloadColumn], Payload(expected)), $"round {round}: Parquet row {expected} differs");
        }

        Require(expected >= exported && expected <= rows, $"round {round}: Parquet export has {expected} rows; acknowledged {exported}, committed {rows}");
    }

    /// <summary>Requires the latest table snapshot to be complete and no older than its acknowledgement.</summary>
    /// <param name="round">Kill round.</param>
    /// <param name="rows">Committed rows.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion.</returns>
    private async Task VerifySnapshotAsync(int round, long rows, CancellationToken token)
    {
        if (!_acknowledged.TryGetValue(Snapshot, out var saved))
        {
            return;
        }

        var table = await TableStorage.LoadAsync(Path.Combine(root, TableName), static row => row, ProcessKillCrashJson.Default.Int32Array, token);
        var keys = new int[table.Current.Rows.Count];
        var position = 0;
        foreach (var key in table.Current.Rows.Keys)
        {
            keys[position] = key;
            position++;
        }

        Array.Sort(keys);
        for (var index = 0; index < keys.Length; index++)
        {
            Require(keys[index] == index + 1, $"round {round}: table snapshot row {index + 1} differs");
        }

        Require(keys.Length >= saved && keys.Length <= rows, $"round {round}: table snapshot has {keys.Length} rows; acknowledged {saved}, committed {rows}");
    }
}
