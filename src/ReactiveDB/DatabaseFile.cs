// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;

namespace ReactiveDB;

/// <summary>Owns a file-backed catalog with checksummed checkpoints and incremental transaction segments.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Current.Version}, Path = {_path}")]
public sealed class DatabaseFile : IAsyncDisposable, ISqlReturningExecutor
{
    /// <summary>Size of the managed output buffer.</summary>
    private const int BufferSize = 4096;

    /// <summary>Recognizes complete checkpoint statements without consuming other SQL.</summary>
    private static readonly Regex CheckpointStatement = new(
        @"\A\s*(?:FORCE\s+)?CHECKPOINT\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Serializes file replacement and handle release only.</summary>
    private readonly Lock _gate = new();

    /// <summary>Excludes replacement and disposal while an in-place checkpoint owns the file.</summary>
    private readonly Channel<byte> _checkpointPublication = Channel.CreateUnbounded<byte>();

    /// <summary>Destination on the same volume as its staged checkpoints.</summary>
    private readonly string _path;

    /// <summary>Exclusive ownership of the adjacent lock file.</summary>
    private readonly SafeFileHandle _lease;

    /// <summary>Source-generated serialization bindings.</summary>
    private readonly DatabaseSchema _schema;

    /// <summary>Writes one unpublished file before atomic publication.</summary>
    private readonly Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> _writeFile;

    /// <summary>Writes one unpublished paged checkpoint before atomic publication.</summary>
    private readonly Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> _writePages;

    /// <summary>Owns static services for this open file handle.</summary>
    private readonly DatabaseExtensions _extensions = DatabaseExtensionFactory.Create();

    /// <summary>Generation 3 superblock database identity selected at open, or assigned for this instance.</summary>
    private readonly Guid _identity;

    /// <summary>Last fully committed state.</summary>
    private DatabaseSnapshot _current;

    /// <summary>Last compaction published by this handle, preventing older in-flight replacements.</summary>
    private long _compactedVersion;

    /// <summary>Whether this file has been released.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="DatabaseFile"/> class.</summary>
    /// <param name="path">Absolute file name.</param>
    /// <param name="lease">Exclusive lock handle.</param>
    /// <param name="schema">Serialization mappings.</param>
    /// <param name="snapshot">Recovered data.</param>
    /// <param name="writeFile">Writer for unpublished payloads.</param>
    /// <param name="writePages">Writer for unpublished paged checkpoints.</param>
    /// <param name="identity">Database identity for generation 3 checkpoints.</param>
    private DatabaseFile(
        string path,
        SafeFileHandle lease,
        DatabaseSchema schema,
        DatabaseSnapshot snapshot,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writeFile,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writePages,
        Guid identity)
    {
        _path = path;
        _lease = lease;
        _schema = schema;
        _current = new(snapshot.Version, snapshot.Tables, snapshot.CommitId) { Relations = snapshot.Relations, Sequences = snapshot.Sequences, Extensions = _extensions };
        _writeFile = writeFile;
        _writePages = writePages;
        _identity = identity;
        _ = _checkpointPublication.Writer.TryWrite(0);
    }

    /// <summary>Gets the default extension for database checkpoint files.</summary>
    public static string FileExtension => ".dbrx";

    /// <summary>Gets a consistent catalog at the last successful commit.</summary>
    public DatabaseSnapshot Current => Volatile.Read(ref _current);

    /// <summary>Opens an existing file or starts an empty catalog that will be created on first commit.</summary>
    /// <param name="path">Checkpoint path. New extensionless paths receive the default extension.</param>
    /// <param name="schema">All table registrations needed to recover or write this database.</param>
    /// <param name="cancellationToken">Cancels opening and recovery.</param>
    /// <returns>A database owning an exclusive sidecar lock until disposal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<DatabaseFile> OpenAsync(string path, DatabaseSchema schema, CancellationToken cancellationToken) =>
        OpenCoreAsync(path, schema, WriteFileAsync, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var output = new List<IReadOnlyDictionary<string, object?>>();
        var command = new SqlCommand(sql, output);
        _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
        return output;
    }

    /// <summary>Executes one SQL mutation or static extension command.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The number of affected rows.</returns>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), this);
        if (CheckpointStatement.IsMatch(sql))
        {
            await CheckpointAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (await _extensions.Dispatcher.TryExecuteAsync(sql, cancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        var command = new SqlCommand(sql);
        _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
        return command.Affected;
    }

    /// <summary>Runs and measures one file-backed transaction.</summary>
    /// <param name="write">Transaction callback.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Committed version.</returns>
    /// <remarks>A successful commit confirms publication, not survival after machine or power loss.</remarks>
    public async ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        var started = PersistenceMetrics.Start();
        var outcome = "failure";
        var reason = "other";
        try
        {
            var version = await WriteStorageAsync(write, cancellationToken).ConfigureAwait(false);
            outcome = "success";
            return version;
        }
        catch (OperationCanceledException)
        {
            outcome = "canceled";
            reason = outcome;
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            reason = "permission_denied";
            throw;
        }
        catch (IOException)
        {
            reason = "io";
            throw;
        }
        finally
        {
            PersistenceMetrics.Complete(started, "commit", outcome, reason);
        }
    }

    /// <summary>Consolidates the latest committed version and removes superseded journal segments.</summary>
    /// <param name="cancellationToken">Cancels before replacing the checkpoint.</param>
    /// <returns>Completion of checkpoint publication and cleanup.</returns>
    /// <remarks>Concurrent commits remain in the journal for replay over the new checkpoint.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask CheckpointAsync(CancellationToken cancellationToken) => CheckpointCoreAsync(CheckpointLayout.Legacy, cancellationToken);

    /// <summary>Publishes a versioned 4KiB paged checkpoint and prunes covered journal segments.</summary>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Completion of publication and cleanup.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask CheckpointPagedAsync(CancellationToken cancellationToken) => CheckpointCoreAsync(CheckpointLayout.Paged, cancellationToken);

    /// <summary>Publishes a format generation 3 (<c>RDBRX003</c>) checkpoint with 16KiB pages and prunes covered journal segments.</summary>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Completion of publication and cleanup.</returns>
    /// <remarks>
    /// Subsequent checkpoints reuse immutable data pages and retain the prior generation and its recovery journal.
    /// It is opt-in: other checkpoints and commits keep their representation, and older packages cannot open it.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask CheckpointFormat3Async(CancellationToken cancellationToken) => CheckpointCoreAsync(CheckpointLayout.Format3, cancellationToken);

    /// <summary>Yields consistent snapshots until cancellation or disposal. Slow readers may skip versions.</summary>
    /// <param name="cancellationToken">Cancels pending waits.</param>
    /// <returns>Successive database snapshots.</returns>
    public async IAsyncEnumerable<DatabaseSnapshot> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = Current;
            if (Volatile.Read(ref _closed))
            {
                yield break;
            }

            yield return snapshot;
            await snapshot.Changed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Releases file ownership and completes pending observers.</summary>
    /// <returns>Completion of handle release.</returns>
    public async ValueTask DisposeAsync()
    {
        _ = await _checkpointPublication.Reader.ReadAsync().ConfigureAwait(false);
        try
        {
            lock (_gate)
            {
                Volatile.Write(ref _closed, true);
                _lease.Dispose();
                _ = _current.Changed.TrySetResult();
            }
        }
        finally
        {
            _ = _checkpointPublication.Writer.TryWrite(0);
        }

        await _extensions.Dispatcher.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Acquires a lease and binds the staging writer for this database only.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="schema">Registered mappings.</param>
    /// <param name="writeFile">Writer for temporary files.</param>
    /// <param name="cancellationToken">Cancels recovery.</param>
    /// <param name="onRelationBatch">Optional observer at a relation recovery batch boundary.</param>
    /// <returns>Open file database.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<DatabaseFile> OpenCoreAsync(
        string path,
        DatabaseSchema schema,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writeFile,
        CancellationToken cancellationToken,
        Action? onRelationBatch = null) =>
        OpenCoreAsync(path, schema, writeFile, CheckpointPages.WriteAsync, cancellationToken, onRelationBatch);

    /// <summary>Acquires a lease and binds both staging writers for this database only.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="schema">Registered mappings.</param>
    /// <param name="writeFile">Writer for temporary files.</param>
    /// <param name="writePages">Writer for temporary paged checkpoints.</param>
    /// <param name="cancellationToken">Cancels recovery.</param>
    /// <param name="onRelationBatch">Optional observer at a relation recovery batch boundary.</param>
    /// <returns>Open file database.</returns>
    internal static async ValueTask<DatabaseFile> OpenCoreAsync(
        string path,
        DatabaseSchema schema,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writeFile,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writePages,
        CancellationToken cancellationToken,
        Action? onRelationBatch = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(writeFile);
        ArgumentNullException.ThrowIfNull(writePages);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        if (!Path.HasExtension(fullPath) && !File.Exists(fullPath) && !Directory.Exists($"{fullPath}.wal"))
        {
            fullPath += FileExtension;
        }

        var lease = File.OpenHandle($"{fullPath}.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var identity = new StrongBox<Guid>(Guid.NewGuid());
            var snapshot = File.Exists(fullPath)
                ? await RecoverAsync(fullPath, schema, identity, cancellationToken).ConfigureAwait(false)
                : new DatabaseSnapshot(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase));
            var recovered = await JournalFiles.RecoverAsync(fullPath, schema, snapshot, cancellationToken).ConfigureAwait(false);
            var restored = await SqlRelations.RestoreAsync(recovered, cancellationToken, onRelationBatch).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new(fullPath, lease, schema, restored, writeFile, writePages, identity.Value);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>Writes a checksum and payload to the unpublished destination.</summary>
    /// <param name="temporary">Unique staging path.</param>
    /// <param name="payload">Serialized database or journal segment.</param>
    /// <param name="cancellationToken">Cancels hashing batches and output.</param>
    /// <returns>Completion of the write-through flush.</returns>
    internal static async ValueTask WriteFileAsync(string temporary, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var digest = await JournalRecoveryWork.HashAsync(payload, cancellationToken).ConfigureAwait(false);
        const FileOptions options = FileOptions.Asynchronous | FileOptions.WriteThrough;
        await using var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, options);
        await stream.WriteAsync(digest, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Prunes captured paths while retaining exclusive ownership for each bounded batch.</summary>
    /// <param name="segments">Ordered paths discovered before publication.</param>
    /// <param name="version">Published checkpoint version.</param>
    /// <returns>Completion of cleanup, or a successful stop after disposal.</returns>
    internal async ValueTask PruneCheckpointAsync(SortedDictionary<long, string> segments, long version)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        using IEnumerator<KeyValuePair<long, string>> iterator = segments.GetEnumerator();
        while (true)
        {
            lock (_gate)
            {
                if (_closed || !JournalFiles.Prune(iterator, version))
                {
                    return;
                }
            }

            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }
    }

    /// <summary>Verifies the entire payload before invoking user-supplied codecs.</summary>
    /// <param name="path">Checkpoint source.</param>
    /// <param name="schema">Recovery registrations.</param>
    /// <param name="identity">Receives a verified generation 3 database identity.</param>
    /// <param name="cancellationToken">Cancels reading and index creation.</param>
    /// <returns>Fully recovered snapshot.</returns>
    /// <exception cref="InvalidDataException">Checksum mismatch or incomplete header.</exception>
    private static async ValueTask<DatabaseSnapshot> RecoverAsync(string path, DatabaseSchema schema, StrongBox<Guid> identity, CancellationToken cancellationToken)
    {
        using var document = await JournalFiles.ReadAsync(path, identity, cancellationToken).ConfigureAwait(false);
        return schema.Read(document.RootElement, cancellationToken);
    }

    /// <summary>Runs the transaction once and publishes only after its complete commit file is staged.</summary>
    /// <param name="write">All operations in the transaction.</param>
    /// <param name="cancellationToken">Cancels before the atomic replacement.</param>
    /// <returns>The committed database version.</returns>
    /// <exception cref="InvalidOperationException">The transaction was based on a stale snapshot.</exception>
    private async ValueTask<long> WriteStorageAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), this);
        cancellationToken.ThrowIfCancellationRequested();
        var before = Current;
        var transaction = new DatabaseTransaction(before, true);
        await write(transaction, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var after = transaction.Freeze();
        var initial = before.Version == 0;
        var destination = initial ? _path : JournalFiles.Destination(_path, after.Version);
        var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
        try
        {
            await StageAsync(temporary, after, initial ? null : transaction, CheckpointLayout.Legacy, cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_closed, this);
                cancellationToken.ThrowIfCancellationRequested();
                if (!ReferenceEquals(before, _current))
                {
                    throw new InvalidOperationException("Transaction conflict. The database has advanced since this transaction started.");
                }

                File.Move(temporary, destination);
                Volatile.Write(ref _current, after);
                before.Changed.SetResult();
            }
        }
        finally
        {
            File.Delete(temporary);
        }

        return after.Version;
    }

    /// <summary>Measures checkpoint publication.</summary>
    /// <param name="layout">Checkpoint representation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completion of publication.</returns>
    private async ValueTask CheckpointCoreAsync(CheckpointLayout layout, CancellationToken cancellationToken)
    {
        var started = PersistenceMetrics.Start();
        var outcome = "failure";
        var reason = "other";
        try
        {
            await CheckpointStorageAsync(layout, cancellationToken).ConfigureAwait(false);
            outcome = "success";
        }
        catch (OperationCanceledException)
        {
            outcome = "canceled";
            reason = outcome;
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            reason = "permission_denied";
            throw;
        }
        catch (IOException)
        {
            reason = "io";
            throw;
        }
        finally
        {
            PersistenceMetrics.Complete(started, "checkpoint", outcome, reason);
        }
    }

    /// <summary>Publishes the selected checkpoint representation.</summary>
    /// <param name="layout">Checkpoint representation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completion of publication.</returns>
    private async ValueTask CheckpointStorageAsync(CheckpointLayout layout, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), this);
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = Current;
        if (snapshot.Version == 0)
        {
            return;
        }

        var temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var segments = await JournalRecoveryWork.DiscoverAsync(_path, cancellationToken).ConfigureAwait(false);
            ReadOnlyMemory<byte> payload = default;
            if (layout == CheckpointLayout.Format3)
            {
                payload = await SerializeAsync(snapshot, null, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await StageAsync(temporary, snapshot, null, layout, cancellationToken).ConfigureAwait(false);
            }

            long pruneThrough;
            _ = await _checkpointPublication.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), this);
                if (_compactedVersion > snapshot.Version)
                {
                    return;
                }

                pruneThrough = await PublishCheckpointAsync(temporary, snapshot, layout, payload, cancellationToken).ConfigureAwait(false);
                _compactedVersion = snapshot.Version;
            }
            finally
            {
                _ = _checkpointPublication.Writer.TryWrite(0);
            }

            await PruneCheckpointAsync(segments, pruneThrough).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Publishes an in-place checkpoint or replaces the prior format with a staged file.</summary>
    /// <param name="temporary">Staging path.</param>
    /// <param name="snapshot">Checkpoint commit.</param>
    /// <param name="layout">Requested representation.</param>
    /// <param name="payload">Encoded image for an allocated checkpoint.</param>
    /// <param name="token">Cancels before publishing.</param>
    /// <returns>Safe WAL prune boundary.</returns>
    private async ValueTask<long> PublishCheckpointAsync(string temporary, DatabaseSnapshot snapshot, CheckpointLayout layout, ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        if (layout == CheckpointLayout.Format3)
        {
            var boundary = await CheckpointPageFile.UpdateAllocatedAsync(_path, payload, snapshot.Version, snapshot.CommitId, _identity, token).ConfigureAwait(false);
            if (boundary is { } retained)
            {
                return retained;
            }

            await CheckpointPageFile.CreateAllocatedAsync(temporary, payload, snapshot.Version, snapshot.CommitId, _identity, token).ConfigureAwait(false);
        }

        token.ThrowIfCancellationRequested();
        File.Move(temporary, _path, overwrite: true);
        return snapshot.Version;
    }

    /// <summary>Writes a checksum and complete payload to a unique sibling file.</summary>
    /// <param name="temporary">Unpublished file name.</param>
    /// <param name="snapshot">Proposed state.</param>
    /// <param name="transaction">Change tracker, or null for full checkpoints.</param>
    /// <param name="layout">Checkpoint representation.</param>
    /// <param name="cancellationToken">Cancels staging.</param>
    /// <returns>Completion of the write-through output.</returns>
    private async ValueTask StageAsync(string temporary, DatabaseSnapshot snapshot, DatabaseTransaction? transaction, CheckpointLayout layout, CancellationToken cancellationToken)
    {
        var payload = await SerializeAsync(snapshot, transaction, cancellationToken).ConfigureAwait(false);
        if (layout == CheckpointLayout.Paged)
        {
            await _writePages(temporary, payload, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _writeFile(temporary, payload, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Serializes a snapshot or journal without holding the publication gate.</summary>
    /// <param name="snapshot">Proposed state.</param>
    /// <param name="transaction">Optional journal change tracker.</param>
    /// <param name="cancellationToken">Cancels serialization.</param>
    /// <returns>Encoded payload.</returns>
    private async ValueTask<ReadOnlyMemory<byte>> SerializeAsync(DatabaseSnapshot snapshot, DatabaseTransaction? transaction, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (StagingWork.RequiresYield(snapshot, transaction, cancellationToken))
        {
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), this);
        }

        var payload = new ArrayBufferWriter<byte>();
        await using (var writer = new Utf8JsonWriter(payload))
        {
            if (transaction is null)
            {
                _schema.Write(writer, snapshot, cancellationToken);
            }
            else
            {
                _schema.WriteChanges(writer, transaction, snapshot, cancellationToken);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return payload.WrittenMemory;
    }
}
