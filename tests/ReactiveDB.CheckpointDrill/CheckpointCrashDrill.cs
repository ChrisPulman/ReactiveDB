// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using static ReactiveDB.AllocatedCheckpointPage;
using static ReactiveDB.CheckpointPageFile;

namespace ReactiveDB.CheckpointDrill;

/// <summary>Kills an owned child at the actual allocated-checkpoint I/O boundaries.</summary>
internal static class CheckpointCrashDrill
{
    /// <summary>Only these owned directories may be used for writer mode.</summary>
    internal const string Prefix = "reactivedb-checkpoint-crash-";

    /// <summary>Database path relative to the owned directory.</summary>
    private const string DatabaseName = "drill.dbrx";

    /// <summary>After data fragments, before the catalog write.</summary>
    private const string FragmentPhase = "fragments-written";

    /// <summary>After the free map write, before the data barrier.</summary>
    private const string MapPhase = "allocation-map-written";

    /// <summary>After the data barrier, before the root write.</summary>
    private const string PreRootPhase = "before-root";

    /// <summary>After the root barrier, before returning to WAL maintenance.</summary>
    private const string PostRootPhase = "after-root";

    /// <summary>After the first write to a reusable page.</summary>
    private const string ReusePhase = "reused-page-written";

    /// <summary>Seed commits build both roots and create reusable space.</summary>
    private const int SeedCommits = 3;

    /// <summary>Commit acknowledged by the child before checkpointing.</summary>
    private const int AcknowledgedCommit = SeedCommits + 1;

    /// <summary>Additional generations after recovery.</summary>
    private const int ReuseCommits = 4;

    /// <summary>Bounds setup, pipe handshakes, process termination and recovery.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    /// <summary>Typed table persisted in each scenario.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Codec registrations for the database and physical image encoder.</summary>
    private static readonly DatabaseSchema Schema = new DatabaseSchema().Register(Items, CheckpointDrillJson.Default.Int32Array);

    /// <summary>Runs each bounded failure scenario in a disposable directory.</summary>
    /// <returns>Completion of all crash and reclamation checks.</returns>
    internal static async Task RunAsync()
    {
        foreach (var phase in (string[])[FragmentPhase, MapPhase, PreRootPhase, PostRootPhase, ReusePhase])
        {
            var root = Directory.CreateTempSubdirectory(Prefix);
            var stopped = true;
            try
            {
                var path = Path.Combine(root.FullName, DatabaseName);
                using var token = new CancellationTokenSource(Deadline);
                await SeedAsync(path, token.Token).ConfigureAwait(false);
                await KillAtPhaseAsync(phase, root.FullName, value => stopped = value).ConfigureAwait(false);
                await VerifyAsync(path, phase, token.Token).ConfigureAwait(false);
                await Console.Out.WriteLineAsync($"PASS: {phase}; exact WAL recovery, allocation integrity, and page reuse.").ConfigureAwait(false);
            }
            finally
            {
                if (stopped)
                {
                    root.Delete(recursive: true);
                }
                else
                {
                    await Console.Error.WriteLineAsync($"Child exit not confirmed; leaving {root.FullName}.").ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>Commits row four, then publishes through the same physical writer as the public checkpoint API.</summary>
    /// <param name="phase">Boundary to signal and hold.</param>
    /// <returns>Completion only if the requested boundary was not reached.</returns>
    /// <exception cref="InvalidOperationException">The requested phase was not reached.</exception>
    internal static async Task WriteAsync(string phase)
    {
        var token = CancellationToken.None;
        await using var database = await DatabaseFile.OpenAsync(DatabaseName, Schema, token).ConfigureAwait(false);
        _ = await InsertAsync(database, AcknowledgedCommit, token).ConfigureAwait(false);
        var snapshot = database.Current;
        var payload = new ArrayBufferWriter<byte>();
        await using (var json = new Utf8JsonWriter(payload))
        {
            Schema.Write(json, snapshot, token);
        }

        var path = Path.GetFullPath(DatabaseName);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous | FileOptions.WriteThrough);
        var (active, prior, slot) = await ReadRootsAsync(stream, token).ConfigureAwait(false);
        var priorEnd = (long)Read(active, PageCountOffset) * PageSize;
        var previous = await AllocatedCheckpoint.ReadAsync(stream, active, prior, token, forPublication: true).ConfigureAwait(false);
        var identity = new Guid(active.AsSpan(IdentityOffset, GuidSize));
        var publication = new AllocatedCheckpoint.Publication(snapshot.Version, snapshot.CommitId, identity, AcknowledgedCommit, 1 - slot);
        var observer = new WriterBoundary(phase, priorEnd);
        await AllocatedCheckpoint.PublishAsync(stream, payload.WrittenMemory, publication, previous, token, observer.WriteAsync).ConfigureAwait(false);
        await observer.HoldIfAsync(PostRootPhase).ConfigureAwait(false);
        throw new InvalidOperationException($"Checkpoint writer did not reach phase '{phase}'.");
    }

    /// <summary>Creates three published generations with a reusable page in the active map.</summary>
    /// <param name="path">Scenario database.</param>
    /// <param name="token">Cancels setup.</param>
    /// <returns>Completion of setup.</returns>
    private static async Task SeedAsync(string path, CancellationToken token)
    {
        await using var database = await DatabaseFile.OpenAsync(path, Schema, token).ConfigureAwait(false);
        _ = await database.WriteAsync(static async (transaction, ct) => _ = await transaction.Create(Items).InsertAsync([1], ct).ConfigureAwait(false), token).ConfigureAwait(false);
        await database.CheckpointFormat3Async(token).ConfigureAwait(false);
        for (var row = 2; row <= SeedCommits; row++)
        {
            _ = await InsertAsync(database, row, token).ConfigureAwait(false);
            await database.CheckpointFormat3Async(token).ConfigureAwait(false);
        }
    }

    /// <summary>Starts an owned writer, waits for its explicit pipe handshake, then terminates it.</summary>
    /// <param name="phase">Expected signal.</param>
    /// <param name="directory">Disposable working directory.</param>
    /// <param name="onStopped">Receives whether process exit is confirmed.</param>
    /// <returns>Completion of the termination handshake.</returns>
    /// <exception cref="InvalidOperationException">The executable or expected handshake was not available.</exception>
    private static async Task KillAtPhaseAsync(string phase, string directory, Action<bool> onStopped)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate the drill executable.");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = directory };
        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, $"{AppDomain.CurrentDomain.FriendlyName}.dll"));
        }

        start.ArgumentList.Add("--writer");
        start.ArgumentList.Add(phase);
        using var writer = Process.Start(start) ?? throw new InvalidOperationException("Could not start the disposable writer.");
        onStopped(false);
        var killRequested = false;
        try
        {
            var signal = await writer.StandardOutput.ReadLineAsync().WaitAsync(Deadline).ConfigureAwait(false);
            if (signal is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(signal), Encoding.UTF8.GetBytes(phase)))
            {
                throw new InvalidOperationException($"Writer sent '{signal}' instead of '{phase}'.");
            }

            if (writer.HasExited)
            {
                throw new InvalidOperationException($"Writer exited without termination at '{phase}'.");
            }

            writer.Kill();
            killRequested = true;
        }
        finally
        {
            if (!killRequested && !writer.HasExited)
            {
                writer.Kill();
            }

            using var timeout = new CancellationTokenSource(Deadline);
            await writer.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await WaitForReleaseAsync(Path.Combine(directory, $"{DatabaseName}.lock"), timeout.Token).ConfigureAwait(false);
            await WaitForReleaseAsync(Path.Combine(directory, DatabaseName), timeout.Token).ConfigureAwait(false);
            onStopped(true);
        }
    }

    /// <summary>Waits until no process holds a file of the killed writer. Windows can release the sidecar before the image.</summary>
    /// <param name="path">The sidecar or the image.</param>
    /// <param name="token">Bounds the wait.</param>
    /// <returns>Completion once the file can be opened exclusively.</returns>
    private static async Task WaitForReleaseAsync(string path, CancellationToken token)
    {
        const int windowsSharingViolation = unchecked((int)0x80070020);
        const int pollMilliseconds = 20;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(pollMilliseconds));
        while (true)
        {
            try
            {
                using var released = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return;
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == windowsSharingViolation)
            {
                _ = await timer.WaitForNextTickAsync(token).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Verifies the selected root, exact acknowledged rows, and subsequent reuse.</summary>
    /// <param name="path">Scenario database.</param>
    /// <param name="phase">Phase at which the writer was killed.</param>
    /// <param name="token">Bounds verification.</param>
    /// <returns>Completion of integrity and reuse checks.</returns>
    /// <exception cref="InvalidDataException">Root selection or file reclamation is incorrect.</exception>
    private static async Task VerifyAsync(string path, string phase, CancellationToken token)
    {
        using (var image = await JournalFiles.ReadAsync(path, token).ConfigureAwait(false))
        {
            var expectedRoot = phase == PostRootPhase ? AcknowledgedCommit : SeedCommits;
            if (image.RootElement[1].GetInt64() != expectedRoot)
            {
                throw new InvalidDataException($"Root did not match publication phase '{phase}'.");
            }
        }

        RequireRows(await DatabaseIntegrity.CheckAsync(path, Schema, token).ConfigureAwait(false), AcknowledgedCommit);
        const int finalCommit = AcknowledgedCommit + ReuseCommits;
        await using (var database = await DatabaseFile.OpenAsync(path, Schema, token).ConfigureAwait(false))
        {
            RequireRows(database.Current, AcknowledgedCommit);
            await database.CheckpointFormat3Async(token).ConfigureAwait(false);
            var highWater = new FileInfo(path).Length;
            for (var row = AcknowledgedCommit + 1; row <= finalCommit; row++)
            {
                _ = await InsertAsync(database, row, token).ConfigureAwait(false);
                await database.CheckpointFormat3Async(token).ConfigureAwait(false);
            }

            if (new FileInfo(path).Length != highWater)
            {
                throw new InvalidDataException("Repeated checkpoints grew despite having reusable pages.");
            }
        }

        RequireRows(await DatabaseIntegrity.CheckAsync(path, Schema, token).ConfigureAwait(false), finalCommit);
    }

    /// <summary>Checks exact commit sequence and expected typed rows.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <param name="expected">Expected commit and row count.</param>
    /// <exception cref="InvalidDataException">Unexpected version or row values.</exception>
    private static void RequireRows(DatabaseSnapshot snapshot, int expected)
    {
        var rows = snapshot.Open(Items).Current.Rows;
        if (snapshot.Version != expected || rows.Count != expected)
        {
            throw new InvalidDataException($"Expected commit {expected} containing rows 1 through {expected}; recovered commit {snapshot.Version} with {rows.Count} rows.");
        }

        for (var row = 1; row <= expected; row++)
        {
            if (!rows.TryGetValue(row, out var value) || row != value)
            {
                throw new InvalidDataException($"Expected row {row} in recovered commit {expected}.");
            }
        }
    }

    /// <summary>Adds one acknowledged row to the drill table.</summary>
    /// <param name="database">Opened database.</param>
    /// <param name="row">Row to append.</param>
    /// <param name="token">Cancels the commit.</param>
    /// <returns>The committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<long> InsertAsync(DatabaseFile database, int row, CancellationToken token) =>
        database.WriteAsync(async (transaction, ct) => _ = await transaction.Open(Items).InsertAsync([row], ct).ConfigureAwait(false), token);

    /// <summary>Places the handshake around the real physical write, without altering its contents.</summary>
    /// <param name="phase">Selected phase.</param>
    /// <param name="priorEnd">Physical end of the last published root.</param>
    private sealed class WriterBoundary(string phase, long priorEnd)
    {
        /// <summary>Observes the page position and type around the physical write.</summary>
        /// <param name="stream">Open database file.</param>
        /// <param name="page">Encoded physical page.</param>
        /// <param name="token">Physical I/O cancellation token.</param>
        /// <returns>Completion of the write.</returns>
        internal async ValueTask WriteAsync(FileStream stream, ReadOnlyMemory<byte> page, CancellationToken token)
        {
            var position = stream.Position;
            var isRoot = position < (long)FirstDataPage * PageSize;
            var kind = BinaryPrimitives.ReadUInt16LittleEndian(page.Span[CheckpointPageChain.KindOffset..]);
            if (isRoot)
            {
                await HoldIfAsync(PreRootPhase).ConfigureAwait(false);
            }
            else if (kind == CatalogKind)
            {
                await HoldIfAsync(FragmentPhase).ConfigureAwait(false);
            }

            await stream.WriteAsync(page, token).ConfigureAwait(false);
            if (!isRoot && kind == MapKind)
            {
                await HoldIfAsync(MapPhase).ConfigureAwait(false);
            }

            if (!isRoot && position < priorEnd)
            {
                await HoldIfAsync(ReusePhase).ConfigureAwait(false);
            }
        }

        /// <summary>Notifies the parent and blocks without advancing the checkpoint.</summary>
        /// <param name="boundary">Observed phase.</param>
        /// <returns>Completion only for an unselected boundary.</returns>
        internal async Task HoldIfAsync(string boundary)
        {
            if (boundary != phase)
            {
                return;
            }

            await Console.Out.WriteLineAsync(boundary).ConfigureAwait(false);
            await Console.Out.FlushAsync().ConfigureAwait(false);
            _ = await Console.In.ReadLineAsync().ConfigureAwait(false);
        }
    }
}
