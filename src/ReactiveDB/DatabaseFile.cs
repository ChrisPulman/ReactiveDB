// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;

namespace ReactiveDB;

/// <summary>Owns a file-backed catalog with checksummed checkpoints and incremental transaction segments.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Current.Version}, Path = {_path}")]
public sealed partial class DatabaseFile : IAsyncDisposable, ISqlReturningExecutor
{
    /// <summary>Size of the managed output buffer.</summary>
    private const int BufferSize = 4096;

    /// <summary>Component of checkpoint and shutdown events in the diagnostic log.</summary>
    private const string StorageComponent = "storage";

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
    private readonly DatabaseExtensions _extensions;

    /// <summary>Generation 3 superblock database identity selected at open, or assigned for this instance.</summary>
    private readonly Guid _identity;

    /// <summary>Forces staged data and namespace changes to stable storage before acknowledgement.</summary>
    private readonly StorageBarrier _barrier;

    /// <summary>Optional write seam for encrypted files.</summary>
    private readonly Func<Stream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? _writeBlock;

    /// <summary>Keys of an encrypted database, or null.</summary>
    private readonly DatabaseProtection? _protection;

    /// <summary>Journal segments that no checkpoint contains.</summary>
    private readonly PendingSegments _pending;

    /// <summary>Whether the journal directory and its entry in the database directory have reached stable storage.</summary>
    private bool _journalDurable;

    /// <summary>Describes a publication whose stable-storage barrier failed; further writes are refused until reopen.</summary>
    private string? _indeterminate;

    /// <summary>Last fully committed state.</summary>
    private DatabaseSnapshot _current;

    /// <summary>Last compaction published by this handle, preventing older in-flight replacements.</summary>
    private long _compactedVersion;

    /// <summary>Whether this file has been released.</summary>
    private bool _closed;

    /// <summary>Host-granted directory for SQL file transfer.</summary>
    private SqlFileAccess? _files;

    /// <summary>Initializes a new instance of the <see cref="DatabaseFile"/> class.</summary>
    /// <param name="path">Absolute file name.</param>
    /// <param name="lease">Exclusive lock handle.</param>
    /// <param name="schema">Serialization mappings.</param>
    /// <param name="snapshot">Recovered data.</param>
    /// <param name="storage">Staging writers and stable-storage barrier.</param>
    /// <param name="identity">Database identity for generation 3 checkpoints.</param>
    private DatabaseFile(
        string path,
        SafeFileHandle lease,
        DatabaseSchema schema,
        DatabaseSnapshot snapshot,
        in DatabaseFileStorage storage,
        Guid identity)
    {
        _path = path;
        _extensions = storage.Extensions is { } manifest ? DatabaseExtensionFactory.Create(manifest, () => Current) : DatabaseExtensionFactory.Create();
        _extensions.Store(path);
        _lease = lease;
        _schema = schema;
        _current = new(snapshot.Version, snapshot.Tables, snapshot.CommitId, snapshot.RandomState)
        {
            Relations = snapshot.Relations,
            Sequences = snapshot.Sequences,
            Extensions = _extensions,
            Definitions = snapshot.Definitions,
        };
        _writeFile = storage.WriteFile;
        _writePages = storage.WritePages;
        _identity = identity;
        _barrier = storage.Barrier;
        _writeBlock = storage.WriteBlock;
        _protection = storage.Protection;
        _pending = storage.Pending!;
        if (_protection is not null)
        {
            _current.RandomState.MarkEncrypted();
        }

        _ = _checkpointPublication.Writer.TryWrite(0);
    }

    /// <summary>Gets the default extension for database checkpoint files.</summary>
    public static string FileExtension => ".dbrx";

    /// <summary>Gets a consistent catalog at the last successful commit.</summary>
    public DatabaseSnapshot Current => Volatile.Read(ref _current);

    /// <summary>Gets the commits that no checkpoint contains yet. The next open replays them.</summary>
    /// <remarks>
    /// The value is kept in memory, so reading it does not access the disk. It has the same meaning for every checkpoint layout.
    /// It excludes the older segments that a format 3 checkpoint keeps for recovery. ReactiveDB never starts a checkpoint by itself.
    /// </remarks>
    public DatabaseJournalStatus PendingJournal => _pending.Status;

    /// <summary>Gets or sets the only directory that SQL COPY, EXPORT DATABASE and IMPORT DATABASE may read or write.</summary>
    /// <exception cref="ArgumentException">The directory is a file-system root.</exception>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    /// <remarks>
    /// Null, the default, disables local SQL file access. Paths resolve relative to this directory and must stay inside it.
    /// COPY FROM accepts ordered input lists and file-name wildcards (* and ?) in one directory per pattern.
    /// The local grant rejects links and remote paths. Use <see cref="RemoteFiles"/> to register a remote object adapter.
    /// </remarks>
    public string? FileTransferRoot
    {
        get => Volatile.Read(ref _files)?.Root;
        set => Volatile.Write(ref _files, SqlFileAccess.Grant(value));
    }

    /// <summary>Gets or sets the host registration for SQL remote object reads and publication.</summary>
    public ISqlRemoteFileAccess? RemoteFiles { get; set; }

    /// <summary>Gets or sets the memory budget that this database shares with others, or null, the default, for separate statement limits.</summary>
    /// <remarks>A change applies to statements that start later. See <see cref="ReactiveDB.MemoryBudget"/> for the order in which statements receive memory.</remarks>
    public MemoryBudget? MemoryBudget
    {
        get => Current.RandomState.MemoryBudget;
        set => Current.RandomState.MemoryBudget = value;
    }

    /// <summary>Gets the current file grant for connection statements.</summary>
    internal SqlFileAccess? Files => Volatile.Read(ref _files);

    /// <summary>Opens an existing file or starts an empty catalog that will be created on first commit.</summary>
    /// <param name="path">Checkpoint path. New extensionless paths receive the default extension.</param>
    /// <param name="schema">All table registrations needed to recover or write this database.</param>
    /// <param name="cancellationToken">Cancels opening and recovery.</param>
    /// <returns>A database owning an exclusive sidecar lock until disposal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<DatabaseFile> OpenAsync(string path, DatabaseSchema schema, CancellationToken cancellationToken) =>
        OpenCoreAsync(path, schema, WriteFileAsync, cancellationToken);

    /// <summary>Opens a SQL-only session after the host authenticates a principal.</summary>
    /// <param name="principal">Authenticated identity corresponding to a catalog role or the local owner.</param>
    /// <returns>Session restricted to the principal's effective privileges.</returns>
    public DatabaseSqlSession OpenSqlSession(string principal) => new(principal, new PooledCatalog(new PooledSession(this, principal)));

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            var output = new List<IReadOnlyDictionary<string, object?>>();
            var command = new SqlCommand(sql, output);
            _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
            return output;
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original, sql);
            throw;
        }
    }

    /// <summary>Executes one SQL mutation or static extension command.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The number of affected rows.</returns>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            ArgumentNullException.ThrowIfNull(sql);
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), this);
            if (SqlCheckpoint.TryParse(sql, out var catalog))
            {
                SqlCheckpoint.ValidateCatalog(catalog);
                await CheckpointAsync(cancellationToken).ConfigureAwait(false);
                return 0;
            }

            if (await _extensions.Dispatcher.TryExecuteAsync(sql, cancellationToken).ConfigureAwait(false))
            {
                return 0;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (SqlSession.IsQueryVariable(sql))
            {
                return await new DatabaseTransaction(Current, false) { Files = Volatile.Read(ref _files), RemoteFiles = RemoteFiles }.ExecuteSqlAsync(sql, cancellationToken).ConfigureAwait(false);
            }

            if (Current.TryApplySession(sql) || SqlStatistics.TryAnalyze(sql, Current, cancellationToken))
            {
                return 0;
            }

            if (SqlTransfer.IsReadOnly(sql))
            {
                return await new DatabaseTransaction(Current, false) { Files = Volatile.Read(ref _files), RemoteFiles = RemoteFiles }.ExecuteSqlAsync(sql, cancellationToken).ConfigureAwait(false);
            }

            var command = new SqlCommand(sql);
            _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
            return await command.Affected.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original, sql);
            throw;
        }
    }

    /// <summary>Runs and measures one file-backed transaction.</summary>
    /// <param name="write">Transaction callback.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Committed version.</returns>
    /// <remarks>
    /// A successful return is a durable acknowledgement: the staged commit file was flushed to stable storage, published by rename,
    /// and the containing directory was flushed before the snapshot advanced. If the post-rename directory barrier fails, the outcome
    /// is indeterminate: an <see cref="IOException"/> is thrown, the barrier is not retried, and this handle refuses further writes
    /// until the database is reopened and recovered. See docs/durability.md for platform guarantees and limitations.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken) =>
        WriteCoreAsync(write, null, cancellationToken);

    /// <summary>Retries a file-backed transaction only when its snapshot conflicts at publication.</summary>
    /// <param name="write">Callback that may run again against a newer snapshot.</param>
    /// <param name="options">Retry policy.</param>
    /// <param name="cancellationToken">Cancellation for callbacks and retry delays.</param>
    /// <returns>The durably committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> WriteWithRetryAsync(
        Func<DatabaseTransaction, DatabaseWriteAttempt, CancellationToken, ValueTask> write,
        DatabaseWriteRetryOptions options,
        CancellationToken cancellationToken) =>
        DatabaseWriteRetry.ExecuteAsync(this, ExecuteAttemptAsync, write, options, cancellationToken);

    /// <summary>Consolidates the latest committed version and removes superseded journal segments.</summary>
    /// <param name="cancellationToken">Cancels before replacing the checkpoint.</param>
    /// <returns>Completion of checkpoint publication and cleanup.</returns>
    /// <remarks>
    /// Concurrent commits remain in the journal for replay over the new checkpoint. A successful return means the replacement
    /// checkpoint was flushed, renamed, and its directory flushed before any covered journal segment was deleted, and the journal
    /// directory was flushed after pruning. A failed barrier after the rename is indeterminate and blocks further writes until reopen.
    /// </remarks>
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
        var closing = false;
        try
        {
            lock (_gate)
            {
                closing = !_closed;
                Volatile.Write(ref _closed, true);
                _lease.Dispose();
                _protection?.Dispose();
                _ = _current.Changed.TrySetResult();
            }
        }
        finally
        {
            _ = _checkpointPublication.Writer.TryWrite(0);
        }

        if (closing)
        {
            _current.RandomState.ActiveLog?.Completed(new(), StorageComponent, "shutdown");
        }

        await _extensions.Dispatcher.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Finds the file behind a path. The names of the lock and the journal come from this file, so a symbolic link must not give them other names.</summary>
    /// <param name="path">Host path. A new or missing extensionless name receives the default extension.</param>
    /// <returns>Absolute path of the final target.</returns>
    internal static string Locate(string path)
    {
        var full = Follow(Path.GetFullPath(path));
        return Path.HasExtension(full) || File.Exists(full) || Directory.Exists($"{full}.wal") ? full : Follow(full + FileExtension);

        static string Follow(string name) => new FileInfo(name).LinkTarget is null ? name : File.ResolveLinkTarget(name, returnFinalTarget: true)!.FullName;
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
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<DatabaseFile> OpenCoreAsync(
        string path,
        DatabaseSchema schema,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writeFile,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writePages,
        CancellationToken cancellationToken,
        Action? onRelationBatch = null) =>
        OpenCoreAsync(path, schema, writeFile, writePages, StorageBarrier.Platform, cancellationToken, onRelationBatch);

    /// <summary>Acquires a lease and binds the staging writers and stable-storage barrier for this database only.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="schema">Registered mappings.</param>
    /// <param name="writeFile">Writer for temporary files.</param>
    /// <param name="writePages">Writer for temporary paged checkpoints.</param>
    /// <param name="barrier">Stable-storage barrier for staged files and directories.</param>
    /// <param name="cancellationToken">Cancels recovery.</param>
    /// <param name="onRelationBatch">Optional observer at a relation recovery batch boundary.</param>
    /// <returns>Open file database.</returns>
    internal static ValueTask<DatabaseFile> OpenCoreAsync(
        string path,
        DatabaseSchema schema,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writeFile,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> writePages,
        StorageBarrier barrier,
        CancellationToken cancellationToken,
        Action? onRelationBatch = null)
    {
        ArgumentNullException.ThrowIfNull(writeFile);
        ArgumentNullException.ThrowIfNull(writePages);
        ArgumentNullException.ThrowIfNull(barrier);
        return OpenCoreAsync(path, schema, new DatabaseFileStorage(writeFile, writePages, barrier), null, cancellationToken, onRelationBatch);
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
    /// <remarks>Runs only after the replacement checkpoint's directory barrier; the journal directory is flushed once pruning completes.</remarks>
    internal async ValueTask PruneCheckpointAsync(SortedDictionary<long, string> segments, long version)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        using IEnumerator<KeyValuePair<long, string>> iterator = segments.GetEnumerator();
        while (true)
        {
            lock (_gate)
            {
                if (_closed)
                {
                    return;
                }

                if (!JournalFiles.Prune(iterator, version))
                {
                    if (segments.Count != 0)
                    {
                        Confirm($"{_path}.wal", $"journal pruning through version {version}");
                    }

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

    /// <summary>Executes one attempt with the ordinary durability and measurement path.</summary>
    /// <param name="retry">Attempt coordinator.</param>
    /// <param name="cancellationToken">Attempt cancellation.</param>
    /// <returns>The committed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<long> ExecuteAttemptAsync(DatabaseWriteRetry retry, CancellationToken cancellationToken) =>
        WriteCoreAsync(retry.WriteAsync, retry, cancellationToken);

    /// <summary>Measures a write attempt and preserves its publication outcome.</summary>
    /// <param name="write">Transaction callback.</param>
    /// <param name="retry">Optional conflict coordinator.</param>
    /// <param name="cancellationToken">Attempt cancellation.</param>
    /// <returns>The committed version.</returns>
    private async ValueTask<long> WriteCoreAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, DatabaseWriteRetry? retry, CancellationToken cancellationToken)
    {
        var started = PersistenceMetrics.Start();
        var outcome = "failure";
        var reason = "other";
        try
        {
            var version = await WriteStorageAsync(write, retry, cancellationToken).ConfigureAwait(false);
            if (retry?.Conflicted == true)
            {
                reason = "conflict";
                return version;
            }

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

    /// <summary>Runs the transaction once and publishes only after its complete commit file is staged.</summary>
    /// <param name="write">All operations in the transaction.</param>
    /// <param name="retry">Optional conflict coordinator.</param>
    /// <param name="cancellationToken">Cancels before the atomic replacement.</param>
    /// <returns>The committed database version.</returns>
    /// <exception cref="InvalidOperationException">The transaction was based on a stale snapshot.</exception>
    private async ValueTask<long> WriteStorageAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, DatabaseWriteRetry? retry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), this);
        cancellationToken.ThrowIfCancellationRequested();
        var transaction = new DatabaseTransaction(Current, true) { Files = Volatile.Read(ref _files), RemoteFiles = RemoteFiles };
        var committed = false;
        try
        {
            retry?.Begin(transaction.Basis.Version);
            await write(transaction, cancellationToken).ConfigureAwait(false);
            var version = await PublishAsync(transaction, retry, cancellationToken).ConfigureAwait(false);
            committed = retry?.Conflicted != true;
            return version;
        }
        finally
        {
            transaction.Finish(committed);
        }
    }

    /// <summary>Stages the complete commit file of a transaction, then publishes it atomically.</summary>
    /// <param name="transaction">Finished transaction.</param>
    /// <param name="retry">Optional conflict coordinator.</param>
    /// <param name="cancellationToken">Cancels before the atomic replacement.</param>
    /// <returns>The committed database version.</returns>
    private async ValueTask<long> PublishAsync(DatabaseTransaction transaction, DatabaseWriteRetry? retry, CancellationToken cancellationToken)
    {
        var before = transaction.Basis;
        cancellationToken.ThrowIfCancellationRequested();
        var after = transaction.Freeze();
        var destination = before.Version == 0 ? _path : JournalFiles.Destination(_path, after.Version);
        while (true)
        {
            var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
            var consumed = false;
            Exception? failure = null;
            try
            {
                var keys = await StageAsync(temporary, after, before.Version == 0 ? null : transaction, CheckpointLayout.Legacy, cancellationToken).ConfigureAwait(false);
                SyncCommit(temporary, destination, before.Version);
                var bytes = new FileInfo(temporary).Length;

                lock (_gate)
                {
                    ObjectDisposedException.ThrowIf(_closed, this);
                    ThrowIfIndeterminate();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!ReferenceEquals(before, _current))
                    {
                        return Conflict(retry);
                    }

                    // A rotation replaced the keys while this commit was staged. Stage it again under the current keys.
                    if (!ReferenceEquals(keys, _protection?.Keys))
                    {
                        continue;
                    }

                    FileReplacement.Move(temporary, destination, overwrite: false, cancellationToken);
                    consumed = true;
                    Confirm(Path.GetDirectoryName(destination)!, $"commit version {after.Version}");
                    if (before.Version == 0)
                    {
                        _protection?.Advance(CheckpointLayout.Legacy);
                    }
                    else
                    {
                        _pending.Add(after.Version, bytes);
                    }

                    Volatile.Write(ref _current, after);
                    before.Changed.SetResult();
                    return after.Version;
                }
            }
            catch (Exception error)
            {
                failure = error;
                throw;
            }
            finally
            {
                if (!consumed)
                {
                    FileReplacement.DeleteStaged(temporary, failure);
                }
            }
        }
    }

    /// <summary>Makes the staged file and any journal directory durable before publication.</summary>
    /// <param name="temporary">Staged file.</param>
    /// <param name="destination">Final file name.</param>
    /// <param name="version">Version preceding this commit.</param>
    private void SyncCommit(string temporary, string destination, long version)
    {
        _barrier.SyncFile(temporary);
        if (version != 0)
        {
            EnsureJournalDurable(destination);
        }
    }

    /// <summary>Reports a stale transaction while holding the publication lock.</summary>
    /// <param name="retry">Optional conflict coordinator.</param>
    /// <returns>The version reported by the coordinator.</returns>
    /// <exception cref="InvalidOperationException">The transaction does not support retry.</exception>
    private long Conflict(DatabaseWriteRetry? retry) =>
        retry?.Conflict(_current.Version) ?? throw new InvalidOperationException("Transaction conflict. The database has advanced since this transaction started.");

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

        RequireConfirmed();
        var snapshot = Current;
        if (snapshot.Version == 0)
        {
            return;
        }

        if (_protection is { } protection)
        {
            await CheckpointProtectedAsync(protection, layout, cancellationToken).ConfigureAwait(false);
            return;
        }

        var temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        Exception? failure = null;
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
                _ = await StageAsync(temporary, snapshot, null, layout, cancellationToken).ConfigureAwait(false);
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
                _pending.Cover(snapshot.Version);
            }
            finally
            {
                _ = _checkpointPublication.Writer.TryWrite(0);
            }

            await PruneCheckpointAsync(segments, pruneThrough).ConfigureAwait(false);
            snapshot.RandomState.ActiveLog?.Completed(new(), StorageComponent, "checkpoint");
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            FileReplacement.DeleteStaged(temporary, failure);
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
            var boundary = await UpdateCheckpointAsync(snapshot, payload, token).ConfigureAwait(false);
            if (boundary is { } retained)
            {
                return retained;
            }

            await CheckpointPageFile.CreateAllocatedAsync(temporary, payload, snapshot.Version, snapshot.CommitId, _identity, token).ConfigureAwait(false);
        }

        _barrier.SyncFile(temporary);
        lock (_gate)
        {
            ThrowIfIndeterminate();
            token.ThrowIfCancellationRequested();
            FileReplacement.Move(temporary, _path, overwrite: true, token);
            Confirm(Path.GetDirectoryName(_path)!, $"checkpoint version {snapshot.Version}");
        }

        return snapshot.Version;
    }

    /// <summary>Publishes a new allocated generation in place and confirms it reached stable storage.</summary>
    /// <param name="snapshot">Checkpoint commit.</param>
    /// <param name="payload">Encoded checkpoint image.</param>
    /// <param name="token">Cancels before the superblock write starts.</param>
    /// <returns>Safe WAL prune boundary, or null if the current layout needs replacement.</returns>
    /// <remarks>
    /// Data pages are flushed before the superblock is written. Once the superblock write starts, any failure, including the
    /// confirming file barrier, is indeterminate and leaves this handle refusing writes until reopen. No directory barrier is
    /// needed because the file keeps its name.
    /// </remarks>
    private async ValueTask<long?> UpdateCheckpointAsync(DatabaseSnapshot snapshot, ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        var started = false;
        var confirmed = false;
        try
        {
            var boundary = await CheckpointPageFile.UpdateAllocatedAsync(
                _path,
                payload,
                snapshot.Version,
                snapshot.CommitId,
                _identity,
                () =>
                {
                    lock (_gate)
                    {
                        ThrowIfIndeterminate();
                    }

                    started = true;
                },
                token).ConfigureAwait(false);
            if (started)
            {
                lock (_gate)
                {
                    Confirm(_path, $"checkpoint version {snapshot.Version}", _barrier.SyncFile);
                }
            }

            confirmed = true;
            return boundary;
        }
        finally
        {
            if (started && !confirmed)
            {
                lock (_gate)
                {
                    _indeterminate = Indeterminate($"checkpoint version {snapshot.Version}");
                }
            }
        }
    }

    /// <summary>Writes a checksum and complete payload to a unique sibling file.</summary>
    /// <param name="temporary">Unpublished file name.</param>
    /// <param name="snapshot">Proposed state.</param>
    /// <param name="transaction">Change tracker, or null for full checkpoints.</param>
    /// <param name="layout">Checkpoint representation.</param>
    /// <param name="cancellationToken">Cancels staging.</param>
    /// <returns>Keys of an encrypted file, or null.</returns>
    private async ValueTask<ProtectedKeys?> StageAsync(string temporary, DatabaseSnapshot snapshot, DatabaseTransaction? transaction, CheckpointLayout layout, CancellationToken cancellationToken)
    {
        var payload = await SerializeAsync(snapshot, transaction, cancellationToken).ConfigureAwait(false);
        if (_protection is { } protection)
        {
            var image = await CheckpointImage.CreateAsync(payload, CheckpointLayout.Legacy, snapshot, protection.Identity, cancellationToken).ConfigureAwait(false);
            var file = transaction is null ? new ProtectedFile(ProtectedRole.Checkpoint, image) : new ProtectedFile(ProtectedRole.Journal, image, snapshot.Version);
            return await protection.StageAsync(temporary, file, _writeBlock, cancellationToken).ConfigureAwait(false);
        }

        if (layout == CheckpointLayout.Paged)
        {
            await _writePages(temporary, payload, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _writeFile(temporary, payload, cancellationToken).ConfigureAwait(false);
        }

        return null;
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

    /// <summary>Flushes the journal directory and its entry in the database directory once per handle.</summary>
    /// <param name="segment">Journal segment destination inside the journal directory.</param>
    /// <remarks>Runs before the first segment is published, so a segment name is never acknowledged in an unreachable directory.</remarks>
    private void EnsureJournalDurable(string segment)
    {
        if (Volatile.Read(ref _journalDurable))
        {
            return;
        }

        var journal = Path.GetDirectoryName(segment)!;
        _barrier.SyncDirectory(journal);
        _barrier.SyncDirectory(Path.GetDirectoryName(journal)!);
        Volatile.Write(ref _journalDurable, true);
    }

    /// <summary>Flushes a directory after a visible namespace change, recording an indeterminate outcome on failure.</summary>
    /// <param name="directory">Directory whose entries changed.</param>
    /// <param name="operation">Published operation, for diagnostics.</param>
    /// <exception cref="IOException">The barrier failed; the change may or may not survive power loss.</exception>
    /// <remarks>Callers hold the gate. Any failure, including a non-I/O exception, leaves this handle refusing writes.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Confirm(string directory, string operation) => Confirm(directory, operation, _barrier.SyncDirectory);

    /// <summary>Runs a barrier after a visible change, recording an indeterminate outcome on failure.</summary>
    /// <param name="path">File or directory whose published state is flushed.</param>
    /// <param name="operation">Published operation, for diagnostics.</param>
    /// <param name="sync">Barrier to run once.</param>
    /// <exception cref="IOException">The barrier failed; the change may or may not survive power loss.</exception>
    /// <remarks>Callers hold the gate. Any failure, including a non-I/O exception, leaves this handle refusing writes.</remarks>
    private void Confirm(string path, string operation, Action<string> sync)
    {
        var message = Indeterminate(operation);
        var previous = _indeterminate;
        _indeterminate = message;
        try
        {
            sync(path);
        }
        catch (IOException error)
        {
            throw new IOException(message, error);
        }

        _indeterminate = previous;
    }

    /// <summary>Describes a publication whose stable-storage barrier failed.</summary>
    /// <param name="operation">Published operation, for diagnostics.</param>
    /// <returns>The message reported by this and every later write.</returns>
    private string Indeterminate(string operation) =>
        $"ReactiveDB published {operation} for '{_path}' but could not confirm it reached stable storage. "
        + "The outcome is indeterminate and was not retried; dispose this handle and reopen the database to recover the durable state.";

    /// <summary>Refuses a checkpoint after an indeterminate publication. A commit marks its outcome as unconfirmed while it holds the gate and waits for its barrier.</summary>
    private void RequireConfirmed()
    {
        lock (_gate)
        {
            ThrowIfIndeterminate();
        }
    }

    /// <summary>Refuses writes after an indeterminate publication.</summary>
    /// <exception cref="IOException">A previous barrier failed on this handle.</exception>
    private void ThrowIfIndeterminate()
    {
        if (_indeterminate is { } message)
        {
            throw new IOException(message);
        }
    }
}
