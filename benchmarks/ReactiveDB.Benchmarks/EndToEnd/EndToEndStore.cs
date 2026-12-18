// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Owns an isolated temporary directory containing one loaded durable database file.</summary>
internal sealed class EndToEndStore : IAsyncDisposable
{
    /// <summary>Temporary directory deleted on disposal.</summary>
    private readonly DirectoryInfo _directory;

    /// <summary>Initializes a new instance of the <see cref="EndToEndStore"/> class.</summary>
    /// <param name="directory">Isolated directory.</param>
    private EndToEndStore(DirectoryInfo directory)
    {
        _directory = directory;
        Path = System.IO.Path.Combine(directory.FullName, "workload.dbrx");
    }

    /// <summary>Gets the database checkpoint path.</summary>
    internal string Path { get; }

    /// <summary>Gets the open database, or <see langword="null"/> after <see cref="CloseAsync"/>.</summary>
    internal DatabaseFile? File { get; private set; }

    /// <summary>Closes and deletes the store.</summary>
    /// <returns>Completion of cleanup.</returns>
    public async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
        _directory.Delete(recursive: true);
    }

    /// <summary>Creates the schema, loads every row in one durable transaction, checkpoints and optionally appends a journal tail.</summary>
    /// <param name="workloads">Dataset and statements.</param>
    /// <param name="journalTail">Append <see cref="EndToEndDataset.JournalCommits"/> update commits after the checkpoint.</param>
    /// <returns>An open store.</returns>
    internal static async Task<EndToEndStore> CreateAsync(EndToEndWorkloads workloads, bool journalTail)
    {
        ArgumentNullException.ThrowIfNull(workloads);
        var store = new EndToEndStore(Directory.CreateTempSubdirectory("reactivedb-e2e-"));
        try
        {
            var file = await DatabaseFile.OpenAsync(store.Path, new(), CancellationToken.None).ConfigureAwait(false);
            store.File = file;
            foreach (var statement in EndToEndDataset.Schema)
            {
                _ = await file.ExecuteSqlAsync(statement, CancellationToken.None).ConfigureAwait(false);
            }

            _ = await file.WriteAsync(
                async (transaction, token) =>
                {
                    foreach (var statement in workloads.Load)
                    {
                        _ = await transaction.ExecuteSqlAsync(statement, token).ConfigureAwait(false);
                    }
                },
                CancellationToken.None).ConfigureAwait(false);
            await file.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
            if (journalTail)
            {
                foreach (var update in workloads.JournalTail)
                {
                    _ = await file.ExecuteSqlAsync(update, CancellationToken.None).ConfigureAwait(false);
                }
            }

            return store;
        }
        catch
        {
            await store.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Gets the open database.</summary>
    /// <returns>Open database.</returns>
    /// <exception cref="InvalidOperationException">The store is closed.</exception>
    internal DatabaseFile Require() => File ?? throw new InvalidOperationException("The store is closed.");

    /// <summary>Recovers the database from its retained files.</summary>
    /// <returns>Completion of recovery.</returns>
    internal async Task ReopenAsync()
    {
        await CloseAsync().ConfigureAwait(false);
        File = await DatabaseFile.OpenAsync(Path, new(), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Releases the database while retaining its files.</summary>
    /// <returns>Completion of release.</returns>
    internal async Task CloseAsync()
    {
        if (File is not { } file)
        {
            return;
        }

        File = null;
        await file.DisposeAsync().ConfigureAwait(false);
    }
}
