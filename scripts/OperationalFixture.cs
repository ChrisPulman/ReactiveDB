// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB;

namespace OperationalDrill;

/// <summary>Runs one fault against a new database, then reopens the file and compares every row.</summary>
/// <param name="root">Disposable directory of this run.</param>
/// <param name="name">Drill name.</param>
internal sealed class OperationalFixture(string root, string name)
{
    /// <summary>Value of every row that a fault must discard.</summary>
    internal const string Uncommitted = "uncommitted";

    /// <summary>Statement that adds a row which must not survive.</summary>
    internal const string Insert = $"INSERT INTO \"drill rows\" VALUES (9001, '{Uncommitted}')";

    /// <summary>Every committed row in key order.</summary>
    private const string Content = "SELECT \"row id\", \"the value\" FROM \"drill rows\" ORDER BY \"row id\"";

    /// <summary>Checkpoint formats that the reopened file is written in.</summary>
    private static readonly Func<DatabaseFile, CancellationToken, ValueTask>[] Checkpoints =
    [
        static (file, token) => file.CheckpointAsync(token),
        static (file, token) => file.CheckpointPagedAsync(token),
        static (file, token) => file.CheckpointFormat3Async(token),
    ];

    /// <summary>Gets the directory of this drill.</summary>
    internal string Folder { get; } = Path.Combine(root, name);

    /// <summary>Gets the database path.</summary>
    internal string DatabasePath => Path.Combine(Folder, "drill.dbrx");

    /// <summary>Stops the drill when an expectation is not met.</summary>
    /// <param name="condition">Expectation.</param>
    /// <param name="message">Failure text.</param>
    /// <exception cref="InvalidOperationException">The expectation is not met.</exception>
    internal static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    /// <summary>Requires an operation to fail with one of the expected exceptions.</summary>
    /// <param name="operation">Operation to run.</param>
    /// <param name="expected">Checks the exception.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">The operation succeeded.</exception>
    internal static async Task RejectAsync(Func<ValueTask> operation, Func<Exception, bool> expected)
    {
        try
        {
            await operation();
        }
        catch (Exception error) when (expected(error))
        {
            return;
        }

        throw new InvalidOperationException("The fault did not stop the operation.");
    }

    /// <summary>Reads every row as one comparable text.</summary>
    /// <param name="snapshot">Database state.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <returns>Rows in key order.</returns>
    internal static async Task<string> ReadAsync(DatabaseSnapshot snapshot, CancellationToken token)
    {
        var text = new StringBuilder();
        await foreach (var row in snapshot.QuerySql(Content, token))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{row["row id"]}={row["the value"]}\n");
        }

        return text.ToString();
    }

    /// <summary>Creates the data, applies the fault and verifies the file after each reopen.</summary>
    /// <param name="fault">Fault to apply. It must leave the committed rows unchanged.</param>
    /// <param name="token">Cancels the drill.</param>
    /// <returns>Completion.</returns>
    internal async Task RunAsync(Func<OperationalFixture, DatabaseFile, CancellationToken, Task> fault, CancellationToken token)
    {
        _ = Directory.CreateDirectory(Folder);
        var logs = Path.Combine(Folder, "logs");
        string expected;
        await using (var file = await DatabaseFile.OpenAsync(DatabasePath, new(), token))
        {
            await CreateAsync(file, token);
            file.Current.SetLogDirectory(logs);
            await file.ExecuteSqlAsync("SET logging_level = 'debug'", token);
            await file.ExecuteSqlAsync("SET logging_storage = 'file'", token);
            await file.ExecuteSqlAsync("SET enable_logging = true", token);
            expected = await ReadAsync(file.Current, token);
            await fault(this, file, token);
            Require(await ReadAsync(file.Current, token) == expected, "The fault changed the rows of the open database.");
        }

        await VerifyLogAsync(logs, token);
        foreach (var checkpoint in Checkpoints)
        {
            await using var file = await DatabaseFile.OpenAsync(DatabasePath, new(), token);
            Require(await ReadAsync(file.Current, token) == expected, "The reopened file has different rows.");
            await checkpoint(file, token);
        }

        await VerifyWriteAsync(expected, token);
        var left = Directory.GetFiles(Folder, "*.tmp", SearchOption.AllDirectories);
        Require(left.Length == 0, "The fault left a staging file.");
    }

    /// <summary>Creates rows in the checkpoint and in the journal.</summary>
    /// <param name="file">New database.</param>
    /// <param name="token">Cancels the write.</param>
    /// <returns>Completion.</returns>
    private static async Task CreateAsync(DatabaseFile file, CancellationToken token)
    {
        await file.ExecuteSqlAsync("CREATE TABLE \"drill rows\" (\"row id\" INTEGER PRIMARY KEY, \"the value\" VARCHAR)", token);
        await file.ExecuteSqlAsync("INSERT INTO \"drill rows\" SELECT i, 'checkpoint ' || i FROM range(500) source(i)", token);
        await file.CheckpointAsync(token);
        await file.ExecuteSqlAsync("CREATE INDEX \"drill index\" ON \"drill rows\" (\"the value\")", token);
        await file.ExecuteSqlAsync("INSERT INTO \"drill rows\" VALUES (501, 'journal')", token);
    }

    /// <summary>Requires the shutdown event and rejects names, values and paths in the log file.</summary>
    /// <param name="directory">Log directory.</param>
    /// <param name="token">Cancels the read.</param>
    /// <returns>Completion.</returns>
    private static async Task VerifyLogAsync(string directory, CancellationToken token)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(directory, "reactive.log"), token);
        Require(text.Contains(" storage shutdown ", StringComparison.Ordinal), "The log has no shutdown event.");
        foreach (var secret in (string[])["drill", "INSERT", "SELECT", "checkpoint 1", Uncommitted, directory])
        {
            Require(!text.Contains(secret, StringComparison.OrdinalIgnoreCase), "The log has statement text, a value or a path.");
        }
    }

    /// <summary>Requires the recovered file to accept and keep a new row.</summary>
    /// <param name="expected">Rows before the write.</param>
    /// <param name="token">Cancels the write.</param>
    /// <returns>Completion.</returns>
    private async Task VerifyWriteAsync(string expected, CancellationToken token)
    {
        await using (var file = await DatabaseFile.OpenAsync(DatabasePath, new(), token))
        {
            await file.ExecuteSqlAsync("INSERT INTO \"drill rows\" VALUES (502, 'recovered')", token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(DatabasePath, new(), token);
        Require(await ReadAsync(reopened.Current, token) == $"{expected}502=recovered\n", "The recovered file lost a new row.");
    }
}
