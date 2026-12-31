// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ReactiveDB;

namespace CapacityQualification;

/// <summary>Qualifies resource retention for a mixed durable workload.</summary>
internal static class CapacitySoakRun
{
    /// <summary>Number of bytes in one MiB.</summary>
    private const int Mib = 1024 * 1024;

    /// <summary>Contending write pairs before each checkpoint.</summary>
    private const int PairsPerEpoch = 4;

    /// <summary>Minimum measured checkpoint cycles.</summary>
    private const int MinimumEpochs = 12;

    /// <summary>Cancelled watchers to release each cycle.</summary>
    private const int ChurnPerEpoch = 16;

    /// <summary>Base revision keeps encoded integers fixed-width.</summary>
    private const int RevisionBase = 100_000_000;

    /// <summary>Seed cardinality for the hosted profile.</summary>
    private const int ShortRows = 2_049;

    /// <summary>Seed cardinality for the sustained profile.</summary>
    private const int LongRows = 32_769;

    /// <summary>Managed heap cap in MiB for the sustained profile.</summary>
    private const int LongHeapMib = 128;

    /// <summary>Managed heap cap in MiB for the beta workload.</summary>
    private const int BetaHeapMib = 256;

    /// <summary>Total SQL statement budget for the beta workload.</summary>
    private const int SharedBudgetMib = 32;

    /// <summary>Maximum reservation by one SQL statement in the beta workload.</summary>
    private const int StatementBudgetMib = 16;

    /// <summary>Concurrent write partitions.</summary>
    private const int WriterCount = 2;

    /// <summary>Checkpoint cycle used as the warmed baseline.</summary>
    private const int WarmEpochs = 2;

    /// <summary>Maximum pre-checkpoint WAL payload in MiB.</summary>
    private const int WalBudgetMib = 16;

    /// <summary>Allowed growth of the collected managed heap in MiB.</summary>
    private const int ManagedGrowthMib = 8;

    /// <summary>Allowed growth of the post-collection resident set in MiB.</summary>
    private const int ResidentGrowthMib = 96;

    /// <summary>Allowed growth in handles or file descriptors.</summary>
    private const int HandleGrowth = 16;

    /// <summary>Bounds setup, load and recovery if a participant stalls.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(15);

    /// <summary>Minimum duration of the sustained measured workload.</summary>
    private static readonly TimeSpan LongDuration = TimeSpan.FromMinutes(2);

    /// <summary>Minimum duration of the beta workload.</summary>
    private static readonly TimeSpan BetaDuration = TimeSpan.FromHours(1);

    /// <summary>Seeds, exercises and reopens a temporary database.</summary>
    /// <param name="profile">Short, long or beta workload.</param>
    /// <returns>Completion of qualification.</returns>
    internal static async Task RunAsync(string profile)
    {
        var sustained = profile != "short";
        var beta = profile == "beta";
        var duration = profile switch
        {
            "beta" => BetaDuration,
            "long" => LongDuration,
            _ => TimeSpan.Zero,
        };
        var rows = sustained ? LongRows : ShortRows;
        var split = rows / WriterCount;
        var heapLimit = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        Check(!sustained || heapLimit == (beta ? BetaHeapMib : LongHeapMib) * Mib, "Set DOTNET_GCHeapHardLimit to 8000000 for long or 10000000 for beta.");
        using var deadline = new CancellationTokenSource(beta ? Deadline + BetaDuration : Deadline);
        using var process = Process.GetCurrentProcess();
        var token = deadline.Token;
        var root = Directory.CreateTempSubdirectory("reactivedb-capacity-soak-");
        var path = Path.Combine(root.FullName, "soak.dbrx");
        var schema = new DatabaseSchema();
        var budget = beta ? new MemoryBudget(SharedBudgetMib * Mib, StatementBudgetMib * Mib) : null;
        await Console.Out.WriteLineAsync($"profile={profile} os={RuntimeInformation.OSDescription} arch={RuntimeInformation.ProcessArchitecture}");
        await Console.Out.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"runtime={RuntimeInformation.FrameworkDescription} cpus={Environment.ProcessorCount} rows={rows} heapAllowance={heapLimit}"));
        await Console.Out.WriteLineAsync(
            "phase,seconds,revision,conflicts,managed,workingSet,handlesOrFds,checkpoint,walBeforeCheckpoint,walSegmentsBeforeCheckpoint,walAfterCheckpoint,totalAfterCheckpoint");
        try
        {
            long finalVersion;
            int revision;
            await using (var file = await DatabaseFile.OpenAsync(path, schema, token))
            {
                file.MemoryBudget = budget;
                revision = await ExerciseAsync(file, process, path, rows, duration, token);
                finalVersion = file.Current.Version;
                Check(Wal(path).Count == WriterCount, "Expected the final two commits to be recoverable from the WAL.");
            }

            var reopen = Stopwatch.GetTimestamp();
            await using var recovered = await DatabaseFile.OpenAsync(path, schema, token);
            var openMilliseconds = Stopwatch.GetElapsedTime(reopen).TotalMilliseconds;
            recovered.MemoryBudget = budget;
            Check(recovered.Current.Version == finalVersion, "Reopen did not recover the final version.");
            await VerifyAllAsync(recovered.Current, rows, revision, token);
            await using var recoveredWatch = recovered.WatchAsync(token).GetAsyncEnumerator();
            Check(await recoveredWatch.MoveNextAsync() && recoveredWatch.Current.Version == finalVersion, "Reopened watch did not deliver the durable version.");
            await VerifyPointAsync(recoveredWatch.Current, split, revision, token);
            _ = await CheckpointAndSampleAsync(recovered, process, path, token);
            await ReportBudgetAsync(budget);
            await Console.Out.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"PASS version={finalVersion} pairedWrites={revision} openMilliseconds={openMilliseconds:F1} peakWorkingSet={process.PeakWorkingSet64}"));
        }
        finally
        {
            await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
        }
    }

    /// <summary>Checks and reports the shared SQL statement reservations.</summary>
    /// <param name="budget">Optional shared budget.</param>
    /// <returns>Completion of the output write.</returns>
    private static Task ReportBudgetAsync(MemoryBudget? budget)
    {
        if (budget is null)
        {
            return Task.CompletedTask;
        }

        Check(budget.UsedBytes == 0 && budget.PeakBytes > 0 && budget.PeakBytes <= budget.TotalBytes, "The shared statement memory budget was not exercised or released.");
        return Console.Out.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"sharedBudgetBytes={budget.TotalBytes} statementLimitBytes={budget.StatementBytes} sharedPeakBytes={budget.PeakBytes} sharedRemainingBytes={budget.UsedBytes}"));
    }

    /// <summary>Exercises the contended load and releases each retained reader in turn.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="process">Process to measure.</param>
    /// <param name="path">Database path.</param>
    /// <param name="rows">Seed cardinality.</param>
    /// <param name="duration">Minimum measured duration.</param>
    /// <param name="token">Cancels the workload.</param>
    /// <returns>The final committed revision.</returns>
    private static async Task<int> ExerciseAsync(DatabaseFile file, Process process, string path, int rows, TimeSpan duration, CancellationToken token)
    {
        await SeedAsync(file, rows, token);
        await using var fastWatch = file.WatchAsync(token).GetAsyncEnumerator(token);
        Check(await fastWatch.MoveNextAsync(), "Fast watch did not deliver the initial snapshot.");
        var started = Stopwatch.GetTimestamp();
        var split = rows / WriterCount;
        var writers = new Writers(file, split, token);
        await using var pins = new Pins(file);
        var revision = 1;
        await writers.PairAsync(revision);
        await pins.StallAsync(file, token);
        ResourceSample baseline = default;
        WeakReference<DatabaseSnapshot>? previous = null;
        for (var epoch = 1; epoch <= MinimumEpochs || Stopwatch.GetElapsedTime(started) < duration; epoch++)
        {
            revision = await RunEpochAsync(file, writers, pins, fastWatch, split, revision, token);

            // Point reads can bypass general planning. Exercise the ordered scan before
            // establishing the baseline and on each measured cycle to detect retention.
            await VerifyAllAsync(file.Current, rows, revision, token);
            var cancelled = await ChurnAsync(file, token);
            var sample = await CheckpointAndSampleAsync(file, process, path, token);
            await ReportAsync(string.Create(CultureInfo.InvariantCulture, $"epoch-{epoch}"), started, revision, writers.Conflicts, sample);
            foreach (var watch in cancelled)
            {
                Check(!IsAlive(watch), "A cancelled watch wait survived collection.");
            }

            Check(previous is null || !IsAlive(previous), "A superseded unpinned snapshot survived collection.");
            previous = Track(file.Current);
            if (epoch == WarmEpochs)
            {
                baseline = sample;
                await ReportBudgetAsync(file.MemoryBudget);
            }
            else if (epoch > WarmEpochs)
            {
                CheckGrowth(baseline, sample);
            }
        }

        await VerifyAllAsync(file.Current, rows, revision, token);
        var beforeRelease = await CheckpointAndSampleAsync(file, process, path, token);
        await ReportAsync("pinned", started, revision, writers.Conflicts, beforeRelease);
        var pin = await pins.ReleaseReaderAsync(rows, token);
        var afterReader = await CheckpointAndSampleAsync(file, process, path, token);
        await ReportAsync("reader-released", started, revision, writers.Conflicts, afterReader);
        Check(!IsAlive(pin), "The released reader snapshot survived collection.");
        var stalled = await pins.ReleaseWatchAsync(file.Current.Version, rows, token);
        var afterWatch = await CheckpointAndSampleAsync(file, process, path, token);
        await ReportAsync("watch-released", started, revision, writers.Conflicts, afterWatch);
        Check(!IsAlive(stalled), "The released stalled watch snapshot survived collection.");
        CheckGrowth(baseline, afterWatch);

        revision++;
        await writers.PairAsync(revision);
        Check(await fastWatch.MoveNextAsync() && fastWatch.Current.Version == file.Current.Version, "Fast watch did not recover after releasing pressure.");
        await VerifyAllAsync(fastWatch.Current, rows, revision, token);
        Check(writers.Conflicts > 0, "The profile did not exercise a rejected writer.");
        return revision;
    }

    /// <summary>Starts and cancels short-lived subscriptions between checkpoints.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the workload.</param>
    /// <returns>Weak references to the cancelled waits.</returns>
    private static async Task<WeakReference<Task<bool>>[]> ChurnAsync(DatabaseFile file, CancellationToken token)
    {
        var cancelled = new WeakReference<Task<bool>>[ChurnPerEpoch];
        for (var subscriber = 0; subscriber < cancelled.Length; subscriber++)
        {
            cancelled[subscriber] = await CancelWatchAsync(file, token);
        }

        return cancelled;
    }

    /// <summary>Alternates contending writes and reads while draining the fast watch.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="writers">Contending writers.</param>
    /// <param name="pins">Long-lived reader and stalled watch.</param>
    /// <param name="fastWatch">Active snapshot observer.</param>
    /// <param name="split">First key in the second writer partition.</param>
    /// <param name="revision">Most recently committed revision.</param>
    /// <param name="token">Cancels the workload.</param>
    /// <returns>The new committed revision.</returns>
    private static async Task<int> RunEpochAsync(
        DatabaseFile file,
        Writers writers,
        Pins pins,
        IAsyncEnumerator<DatabaseSnapshot> fastWatch,
        int split,
        int revision,
        CancellationToken token)
    {
        for (var pair = 0; pair < PairsPerEpoch; pair++)
        {
            revision++;
            var next = fastWatch.MoveNextAsync().AsTask();
            await Task.WhenAll(writers.PairAsync(revision), pins.ReadAsync(split, token), next);
            Check(await next && fastWatch.Current.Version <= file.Current.Version, "Fast watch returned an invalid version.");
            while (fastWatch.Current.Version < file.Current.Version)
            {
                Check(await fastWatch.MoveNextAsync(), "Fast watch ended before the current commit.");
            }

            await VerifyPointAsync(fastWatch.Current, split, revision, token);
        }

        return revision;
    }

    /// <summary>Creates the fixed-size data set in bounded batches.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="rows">Number of rows to insert.</param>
    /// <param name="token">Cancels seeding.</param>
    /// <returns>Completion of the initial checkpoint.</returns>
    private static async Task SeedAsync(DatabaseFile file, int rows, CancellationToken token)
    {
        _ = await file.ExecuteSqlAsync("CREATE TABLE soak (id BIGINT PRIMARY KEY, rev BIGINT, payload VARCHAR)", token);
        const int batch = 512;
        for (var start = 0; start < rows; start += batch)
        {
            var sql = new StringBuilder("INSERT INTO soak VALUES ");
            for (var id = start; id < Math.Min(start + batch, rows); id++)
            {
                if (id > start)
                {
                    _ = sql.Append(',');
                }

                _ = sql.Append(CultureInfo.InvariantCulture, $"({id},{RevisionBase},'{Payload(id)}')");
            }

            _ = await file.ExecuteSqlAsync(sql.ToString(), token);
        }

        await file.CheckpointPagedAsync(token);
    }

    /// <summary>Produces a distinct, fixed-width payload for each key.</summary>
    /// <param name="id">Row key.</param>
    /// <returns>The expected payload.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Payload(long id) => string.Create(CultureInfo.InvariantCulture, $"{id:D8}-abcdefghijklmnopqrstuvwxyz-ABCDEFGHIJKLMNOPQRSTUVWXYZ-0123456789");

    /// <summary>Checks a point read against the independent row recipe.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="id">Expected key.</param>
    /// <param name="revision">Expected revision.</param>
    /// <param name="token">Cancels enumeration.</param>
    /// <returns>Completion of point verification.</returns>
    private static async Task VerifyPointAsync(DatabaseSnapshot snapshot, int id, int revision, CancellationToken token)
    {
        var count = 0;
        await foreach (var row in snapshot.QuerySql(string.Create(CultureInfo.InvariantCulture, $"SELECT id, rev, payload FROM soak WHERE id = {id}"), token))
        {
            Check((long)row["id"]! == id && (long)row["rev"]! == RevisionBase + revision && (string)row["payload"]! == Payload(id), "Point lookup returned an incorrect row.");
            count++;
        }

        Check(count == 1, "Point lookup did not return exactly one row.");
    }

    /// <summary>Checks every key, payload and revision in order.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="rows">Expected cardinality.</param>
    /// <param name="revision">Expected revision.</param>
    /// <param name="token">Cancels enumeration.</param>
    /// <returns>Completion of full verification.</returns>
    private static async Task VerifyAllAsync(DatabaseSnapshot snapshot, int rows, int revision, CancellationToken token)
    {
        var id = 0;
        await foreach (var row in snapshot.QuerySql("SELECT id, rev, payload FROM soak ORDER BY id", token))
        {
            Check(
                (long)row["id"]! == id && (long)row["rev"]! == RevisionBase + revision && (string)row["payload"]! == Payload(id),
                string.Create(CultureInfo.InvariantCulture, $"Incorrect row at key {id} for revision {revision}."));
            id++;
        }

        Check(id == rows, string.Create(CultureInfo.InvariantCulture, $"Expected {rows} rows, observed {id}."));
    }

    /// <summary>Cancels a watch that is actively waiting on the still-current snapshot.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="token">Cancels the workload.</param>
    /// <returns>A weak reference used to detect retention of the cancelled wait.</returns>
    /// <exception cref="InvalidOperationException">The watch ignored cancellation.</exception>
    private static async Task<WeakReference<Task<bool>>> CancelWatchAsync(DatabaseFile file, CancellationToken token)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        await using var watch = file.WatchAsync(stop.Token).GetAsyncEnumerator(stop.Token);
        Check(await watch.MoveNextAsync(), "Churn watch did not deliver the initial snapshot.");
        var pending = watch.MoveNextAsync().AsTask();
        Check(!pending.IsCompleted, "Churn watch did not wait for the next version.");
        await stop.CancelAsync();
        try
        {
            _ = await pending;
            throw new InvalidOperationException("Churn watch ignored cancellation.");
        }
        catch (OperationCanceledException exception) when (exception.CancellationToken == stop.Token)
        {
            return new(pending);
        }
    }

    /// <summary>Checkpoints with writers drained, validates disk reclamation and samples collected resources.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="process">Process to measure.</param>
    /// <param name="path">Database path.</param>
    /// <param name="token">Cancels the checkpoint.</param>
    /// <returns>The measured resource sample.</returns>
    private static async Task<ResourceSample> CheckpointAndSampleAsync(DatabaseFile file, Process process, string path, CancellationToken token)
    {
        var before = Wal(path);
        Check(before.Count <= WriterCount * (PairsPerEpoch + 1) && before.Bytes <= WalBudgetMib * Mib, "WAL exceeded the between-checkpoint budget.");
        await file.CheckpointPagedAsync(token);
        var after = Wal(path);
        Check(after.Count == 0 && after.Bytes == 0, "A completed checkpoint did not prune every WAL segment.");
        long total = 0;
        foreach (var storage in Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*", SearchOption.AllDirectories))
        {
            total += new FileInfo(storage).Length;
        }

        var length = new FileInfo(path).Length;
        Check(total == length + new FileInfo($"{path}.lock").Length, "Checkpoint left unexpected staging or journal files.");
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        var managed = GC.GetTotalMemory(forceFullCollection: true);
        process.Refresh();
        var handles = HandleCount(process);
        Check(handles > 0, "The operating system did not report handles or descriptors.");
        return new(managed, process.WorkingSet64, handles, length, before.Bytes, before.Count, after.Bytes, total);
    }

    /// <summary>Reads open Windows handles, or Linux and macOS file descriptors.</summary>
    /// <param name="process">Current process.</param>
    /// <returns>Number of handles or file descriptors.</returns>
    private static int HandleCount(Process process)
    {
        if (OperatingSystem.IsWindows())
        {
            return process.HandleCount;
        }

        var count = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(OperatingSystem.IsMacOS() ? "/dev/fd" : "/proc/self/fd"))
        {
            count++;
        }

        return count;
    }

    /// <summary>Measures journal storage without racing active writers.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Journal bytes and segment count.</returns>
    private static (long Bytes, int Count) Wal(string path)
    {
        var root = $"{path}.wal";
        long bytes = 0;
        var count = 0;
        if (Directory.Exists(root))
        {
            foreach (var segment in Directory.EnumerateFiles(root))
            {
                bytes += new FileInfo(segment).Length;
                count++;
            }
        }

        return (bytes, count);
    }

    /// <summary>Rejects sustained resource growth beyond the warmed budget.</summary>
    /// <param name="baseline">Warm baseline.</param>
    /// <param name="current">Current sample.</param>
    private static void CheckGrowth(in ResourceSample baseline, in ResourceSample current)
    {
        Check(current.Managed <= baseline.Managed + (ManagedGrowthMib * Mib), "Collected managed heap grew by more than 8 MiB after warm-up.");
        Check(current.WorkingSet <= baseline.WorkingSet + (ResidentGrowthMib * Mib), "Post-checkpoint working set grew by more than 96 MiB after warm-up.");
        Check(current.Handles <= baseline.Handles + HandleGrowth, "Process handles/descriptors grew by more than 16 after warm-up.");
        Check(current.Checkpoint == baseline.Checkpoint && current.Total == baseline.Total, "Fixed-size rows produced checkpoint or total file growth.");
    }

    /// <summary>Writes one culture-independent CSV row.</summary>
    /// <param name="phase">Sample phase.</param>
    /// <param name="started">Start timestamp.</param>
    /// <param name="revision">Committed pair count.</param>
    /// <param name="conflicts">Rejected attempts.</param>
    /// <param name="sample">Resource sample.</param>
    /// <returns>Completion of the output write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task ReportAsync(string phase, long started, int revision, long conflicts, in ResourceSample sample)
    {
        var elapsed = Stopwatch.GetElapsedTime(started).TotalSeconds;
        var head = string.Create(CultureInfo.InvariantCulture, $"{phase},{elapsed:F2},{revision},{conflicts},{sample.Managed},{sample.WorkingSet},{sample.Handles}");
        var tail = string.Create(CultureInfo.InvariantCulture, $"{sample.Checkpoint},{sample.WalBefore},{sample.SegmentsBefore},{sample.WalAfter},{sample.Total}");
        return Console.Out.WriteLineAsync($"{head},{tail}");
    }

    /// <summary>Fails qualification when an invariant does not hold.</summary>
    /// <param name="condition">Expected condition.</param>
    /// <param name="message">Failure detail.</param>
    /// <exception cref="InvalidOperationException">The invariant did not hold.</exception>
    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    /// <summary>Checks a weak reference without extending the target lifetime into the caller.</summary>
    /// <typeparam name="T">Target type.</typeparam>
    /// <param name="reference">Weak reference to check.</param>
    /// <returns>Whether the target is still alive.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsAlive<T>(WeakReference<T> reference)
        where T : class => reference.TryGetTarget(out _);

    /// <summary>Tracks a snapshot without retaining it.</summary>
    /// <param name="snapshot">Snapshot to track.</param>
    /// <returns>The weak reference.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<DatabaseSnapshot> Track(DatabaseSnapshot snapshot) => new(snapshot);

    /// <summary>Managed, native and on-disk measurements around one completed checkpoint.</summary>
    /// <param name="Managed">Collected managed bytes.</param>
    /// <param name="WorkingSet">Resident bytes.</param>
    /// <param name="Handles">Open handles or descriptors.</param>
    /// <param name="Checkpoint">Published checkpoint bytes.</param>
    /// <param name="WalBefore">Journal bytes before the checkpoint.</param>
    /// <param name="SegmentsBefore">Published journal segments before the checkpoint.</param>
    /// <param name="WalAfter">Remaining journal bytes.</param>
    /// <param name="Total">Total file bytes after the checkpoint.</param>
    private readonly record struct ResourceSample(long Managed, long WorkingSet, int Handles, long Checkpoint, long WalBefore, int SegmentsBefore, long WalAfter, long Total);

    /// <summary>Holds only the two intentionally pinned generations across epochs.</summary>
    /// <param name="file">Open database.</param>
    private sealed class Pins(DatabaseFile file) : IAsyncDisposable
    {
        /// <summary>Initial reader snapshot.</summary>
        private DatabaseSnapshot? _reader = file.Current;

        /// <summary>Suspended watch over a later generation.</summary>
        private IAsyncEnumerator<DatabaseSnapshot>? _stalled;

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            _reader = null;
            if (_stalled is null)
            {
                return;
            }

            await _stalled.DisposeAsync();
            _stalled = null;
        }

        /// <summary>Starts the stalled observer.</summary>
        /// <param name="database">Open database.</param>
        /// <param name="token">Cancels the observer.</param>
        /// <returns>Completion of initial delivery.</returns>
        internal async Task StallAsync(DatabaseFile database, CancellationToken token)
        {
            _stalled = database.WatchAsync(token).GetAsyncEnumerator(token);
            Check(await _stalled.MoveNextAsync(), "Stalled watch did not deliver the initial snapshot.");
        }

        /// <summary>Reads the pinned generation independently of the writers.</summary>
        /// <param name="id">Key to read.</param>
        /// <param name="token">Cancels the read.</param>
        /// <returns>Completion of the point lookup.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Task ReadAsync(int id, CancellationToken token) => Task.Run(() => VerifyPointAsync(_reader!, id, 0, token), token);

        /// <summary>Checks and releases the pinned reader.</summary>
        /// <param name="rows">Expected row count.</param>
        /// <param name="token">Cancels verification.</param>
        /// <returns>The released generation tracked weakly.</returns>
        internal async Task<WeakReference<DatabaseSnapshot>> ReleaseReaderAsync(int rows, CancellationToken token)
        {
            await VerifyAllAsync(_reader!, rows, 0, token);
            var weak = Track(_reader!);
            _reader = null;
            return weak;
        }

        /// <summary>Checks the stalled watch, catches it up and disposes it.</summary>
        /// <param name="version">Latest committed version.</param>
        /// <param name="rows">Expected row count.</param>
        /// <param name="token">Cancels verification.</param>
        /// <returns>The previously delivered generation tracked weakly.</returns>
        internal async Task<WeakReference<DatabaseSnapshot>> ReleaseWatchAsync(long version, int rows, CancellationToken token)
        {
            var watch = _stalled!;
            _stalled = null;
            var weak = Track(watch.Current);
            await using (watch)
            {
                await VerifyAllAsync(watch.Current, rows, 1, token);
                Check(await watch.MoveNextAsync() && watch.Current.Version == version, "Stalled watch did not coalesce to the latest version.");
            }

            return weak;
        }
    }

    /// <summary>Stages overlapping transactions over two disjoint key partitions.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="split">First key in the right partition.</param>
    /// <param name="token">Cancels writes and admission handshakes.</param>
    private sealed class Writers(DatabaseFile file, int split, CancellationToken token)
    {
        /// <summary>Expected rejection from the optimistic transaction gate.</summary>
        private const string Conflict = "Transaction conflict. The database has advanced since this transaction started.";

        /// <summary>Atomic count of rejected transactions.</summary>
        private long _conflicts;

        /// <summary>Gets the number of rejected attempts.</summary>
        internal long Conflicts => Interlocked.Read(ref _conflicts);

        /// <summary>Commits two mutually contending updates, including retry.</summary>
        /// <param name="revision">Revision to write.</param>
        /// <returns>Completion of both writes.</returns>
        internal Task PairAsync(int revision)
        {
            var leftReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var rightReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return Task.WhenAll(
                Task.Run(() => WriteAsync("<", revision, leftReady, rightReady.Task), token),
                Task.Run(() => WriteAsync(">=", revision, rightReady, leftReady.Task), token));
        }

        /// <summary>Attempts its write and retries an optimistic conflict.</summary>
        /// <param name="comparison">Predicate for the assigned key partition.</param>
        /// <param name="revision">Revision to write.</param>
        /// <param name="ready">Signals that this transaction captured its base version.</param>
        /// <param name="otherReady">Signals that the other writer captured its base version.</param>
        /// <returns>Completion of the partition update.</returns>
        private async Task WriteAsync(string comparison, int revision, TaskCompletionSource ready, Task otherReady)
        {
            var sql = string.Create(CultureInfo.InvariantCulture, $"UPDATE soak SET rev = {RevisionBase + revision} WHERE id {comparison} {split}");
            try
            {
                _ = await file.WriteAsync(
                    async (transaction, cancellation) =>
                    {
                        _ = ready.TrySetResult();
                        await otherReady.WaitAsync(cancellation);
                        _ = await transaction.ExecuteSqlAsync(sql, cancellation);
                    },
                    token);
            }
            catch (InvalidOperationException exception) when (exception.Message == Conflict)
            {
                _ = Interlocked.Increment(ref _conflicts);
                _ = await file.ExecuteSqlAsync(sql, token);
            }
        }
    }
}
