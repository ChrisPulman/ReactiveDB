#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include DirectoryCleanup.cs

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ReactiveDB;
using Drill = PinnedDrill.PinnedSnapshotDrill;

const int UsageError = 2;

const int ArgumentCount = 2;

const int MinimumRows = 2;

const int MaximumRows = 200_000;

const int MaximumRounds = 500;

const int InsertBatch = 1_000;

if (args.Length is not (ArgumentCount or ArgumentCount + 1)
    || !int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var rows) || rows < MinimumRows || rows > MaximumRows
    || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var rounds) || rounds < 1 || rounds > MaximumRounds
    || (args.Length > ArgumentCount && args[ArgumentCount] != "contend"))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run scripts/PinnedSnapshotDrill.cs -- <rows (2..200000)> <rounds (1..500)> [contend]");
    return UsageError;
}

var contend = args.Length > ArgumentCount;

var root = Path.Combine(Path.GetTempPath(), $"reactivedb-pinned-{Guid.NewGuid():N}");

_ = Directory.CreateDirectory(root);

var databasePath = Path.Combine(root, "pinned.dbrx");

var token = CancellationToken.None;

var failures = new List<string>();

var summary = new Dictionary<string, double>(StringComparer.Ordinal) { ["rows"] = rows, ["rounds"] = rounds, ["contend"] = contend ? 1 : 0 };

var managedSeries = new double[rounds];

var databaseFileSeries = new double[rounds];

var journalSegmentSeries = new double[rounds];

var journalSeries = new double[rounds];

var storageSeries = new double[rounds];

void Check(bool condition, string message)
{
    if (!condition)
    {
        failures.Add(message);
    }
}

try
{
    var holder = new Drill.Holder();
    var intermediates = new List<WeakReference<DatabaseSnapshot>>(rounds);
    long finalVersion;
    await using (var file = await DatabaseFile.OpenAsync(databasePath, new(), token))
    {
        _ = await file.ExecuteSqlAsync("CREATE TABLE pinned (id BIGINT PRIMARY KEY, payload VARCHAR)", token);
        for (var start = 1; start <= rows; start += InsertBatch)
        {
            _ = await file.ExecuteSqlAsync(Drill.InsertSql(start, Math.Min(rows, start + InsertBatch - 1)), token);
        }

        await file.CheckpointAsync(token);
        summary["managedBytesBaseline"] = Drill.CollectedManagedBytes();
        summary["storageBytesBaseline"] = Drill.Storage(root, databasePath).Total;

        var pinnedVersion = holder.Pin(file);
        _ = await file.ExecuteSqlAsync("UPDATE pinned SET payload = CONCAT('w-', CAST(id AS VARCHAR)) WHERE id = 1", token);
        var watchedVersion = await holder.StallWatchAsync(file);
        summary["pinnedVersion"] = pinnedVersion;
        summary["stalledWatchVersion"] = watchedVersion;
        Check(watchedVersion == pinnedVersion + 1, "The stalled watch did not observe the version after the pin.");

        for (var round = 1; round <= rounds; round++)
        {
            _ = await file.ExecuteSqlAsync(Drill.RewriteSql(round), token);
            intermediates.Add(Drill.Track(file));
            await file.CheckpointAsync(token);
            var storage = Drill.Storage(root, databasePath);
            managedSeries[round - 1] = Drill.CollectedManagedBytes();
            databaseFileSeries[round - 1] = storage.DatabaseFile;
            journalSegmentSeries[round - 1] = storage.JournalSegments;
            journalSeries[round - 1] = storage.Journal;
            storageSeries[round - 1] = storage.Total;
            Check(storage.JournalSegments == 0, $"Round {round} left {storage.JournalSegments} journal segment(s) after checkpoint.");
        }

        if (contend)
        {
            var contention = await Drill.ContendAsync(file, root, databasePath, Drill.Prefix(rounds), token);
            summary["contentionBaseVersion"] = contention.BaseVersion;
            summary["contentionWinnerVersion"] = contention.WinnerVersion;
            summary["contentionLoserRejected"] = contention.LoserRejected ? 1 : 0;
            summary["contentionRetryVersion"] = contention.RetryVersion;
            summary["journalSegmentsAfterRejection"] = contention.JournalSegmentsAfterRejection;
            summary["stagedFilesAfterRejection"] = contention.StagedFilesAfterRejection;
            summary["journalSegmentsAfterRetryCheckpoint"] = contention.JournalSegmentsAfterRetryCheckpoint;
            Check(contention.BothCapturedBase, "The contending writers did not both start from the same version.");
            Check(contention.WinnerVersion == contention.BaseVersion + 1, "The winning writer did not publish the next version.");
            Check(contention.LoserRejected, "The losing writer was not rejected with a transaction conflict.");
            Check(contention.VersionAfterRejection == contention.WinnerVersion, "The rejected writer changed the published version.");
            Check(contention.WinnerVisibleAfterRejection, "The latest snapshot after rejection does not show exactly the winner's write.");
            Check(contention.StagedFilesAfterRejection == 0, "The rejected writer left staged files.");
            Check(contention.JournalSegmentsAfterRejection == 1, "The rejection left other than the winner's single journal segment.");
            Check(contention.RetryVersion == contention.WinnerVersion + 1, "The retried writer did not publish the next version.");
            Check(contention.RetryVisible, "The latest snapshot after retry does not show the retried write.");
            Check(contention.JournalSegmentsAfterRetryCheckpoint == 0, "Journal segments remained after the retry checkpoint.");
            intermediates.Add(contention.Winner);
            intermediates.Add(Drill.Track(file));
        }

        finalVersion = file.Current.Version;
        summary["finalVersion"] = finalVersion;

        var collectedIntermediates = Drill.CountCollected(intermediates);
        summary["intermediateVersions"] = intermediates.Count - 1;
        summary["intermediateVersionsCollectedWhilePinned"] = collectedIntermediates;
        Check(collectedIntermediates == intermediates.Count - 1, "Intermediate versions were retained while a snapshot was pinned and a watch stalled.");

        var pinned = await holder.ReadPinnedAsync(token);
        Check(pinned.Rows == rows && pinned.Original == rows && pinned.IdSum == Drill.IdSum(rows), "The pinned snapshot changed after later writes and checkpoints.");
        var watched = await holder.ReadWatchedAsync(token);
        Check(watched.Rows == rows && watched.Original == rows - 1 && watched.IdSum == Drill.IdSum(rows), "The stalled watch snapshot changed after later writes and checkpoints.");

        var latest = await Drill.CountAsync(file.Current, Drill.Prefix(rounds), token);
        Check(latest.Rows == rows && latest.Original == rows, "The latest snapshot does not contain the final rewrite.");
        var whilePinned = Drill.CollectedManagedBytes();
        summary["managedBytesWhilePinned"] = whilePinned;
        summary["storageBytesWhilePinned"] = Drill.Storage(root, databasePath).Total;

        var resumed = await holder.ResumeWatchAsync();
        summary["resumedWatchVersion"] = resumed;
        summary["versionsSkippedByStalledWatch"] = resumed - watchedVersion - 1;
        Check(resumed == finalVersion, "The resumed watch did not yield the latest committed version.");

        var (pinCollected, watchCollected) = await holder.ReleaseAsync(failures);
        Check(pinCollected, "The pinned snapshot remained reachable after release.");
        Check(watchCollected, "The stalled watch snapshot remained reachable after enumerator disposal.");
        var released = Drill.CollectedManagedBytes();
        summary["managedBytesAfterRelease"] = released;
        summary["managedBytesRetainedByPins"] = whilePinned - released;
        await file.CheckpointAsync(token);
        var releasedStorage = Drill.Storage(root, databasePath);
        summary["storageBytesAfterRelease"] = releasedStorage.Total;
        Check(releasedStorage.JournalSegments == 0, "Journal segments remained after the post-release checkpoint.");
    }

    await using (var reopened = await DatabaseFile.OpenAsync(databasePath, new(), token))
    {
        var recovered = await Drill.CountAsync(reopened.Current, Drill.Prefix(rounds), token);
        summary["recoveredRows"] = recovered.Rows;
        summary["recoveredVersion"] = reopened.Current.Version;
        Check(recovered.Rows == rows && recovered.Original == rows && recovered.IdSum == Drill.IdSum(rows), "Reopen did not recover the final rewrite.");
        if (contend)
        {
            Check(await Drill.PayloadAsync(reopened.Current, token) == Drill.ContenderPayload(Drill.Prefix(rounds), Drill.RetryMark), "Reopen did not recover the retried write.");
        }

        Check(reopened.Current.Version == finalVersion, "Reopen did not recover the final version.");
    }

    summary["verified"] = failures.Count == 0 ? 1 : 0;
    var series = new Dictionary<string, double[]>(StringComparer.Ordinal);
    series["managedBytesWhilePinned"] = managedSeries;
    series["databaseFileBytes"] = databaseFileSeries;
    series["journalSegments"] = journalSegmentSeries;
    series["journalBytes"] = journalSeries;
    series["storageBytes"] = storageSeries;
    var report = new Drill.Report { Summary = summary, Rounds = series, Failures = failures };
    await Console.Out.WriteLineAsync(JsonSerializer.Serialize(report, Drill.ReportJsonContext.Default.Report));
    foreach (var failure in failures)
    {
        await Console.Error.WriteLineAsync(failure);
    }

    return failures.Count == 0 ? 0 : 1;
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(new(root));
}

namespace PinnedDrill
{
    /// <summary>Pins a snapshot and stalls a watch across rewrites and checkpoints, then measures what each retains.</summary>
    internal static partial class PinnedSnapshotDrill
    {
        /// <summary>Marks the retried loser's payload.</summary>
        internal const string RetryMark = "retry";

        /// <summary>Divisor for the triangular key sum.</summary>
        private const long TriangularDivisor = 2;

        /// <summary>Marks the winning writer's payload.</summary>
        private const string WinnerMark = "winner";

        /// <summary>Marks the rejected writer's payload.</summary>
        private const string LoserMark = "loser";

        /// <summary>Filler appended to every payload.</summary>
        private const string Filler = "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx";

        /// <summary>Upper bound on any handshake wait; it fails a hung drill and never orders the writers.</summary>
        private static readonly TimeSpan HandshakeBound = TimeSpan.FromMinutes(1);

        /// <summary>Gets the payload prefix written by a round.</summary>
        /// <param name="round">Zero for the initial load.</param>
        /// <returns>Prefix text.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static string Prefix(int round) => string.Create(CultureInfo.InvariantCulture, $"r{round}-");

        /// <summary>Builds one multi-row insert of distinct payloads.</summary>
        /// <param name="first">First key.</param>
        /// <param name="last">Last key inclusive.</param>
        /// <returns>SQL text.</returns>
        internal static string InsertSql(int first, int last)
        {
            var sql = new StringBuilder("INSERT INTO pinned VALUES ");
            for (var id = first; id <= last; id++)
            {
                _ = sql.Append(CultureInfo.InvariantCulture, $"{(id == first ? string.Empty : ", ")}({id}, '{Prefix(0)}{id}-{Filler}')");
            }

            return sql.ToString();
        }

        /// <summary>Rewrites every row with distinct round-specific payloads.</summary>
        /// <param name="round">Round number.</param>
        /// <returns>SQL text.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static string RewriteSql(int round) =>
            $"UPDATE pinned SET payload = CONCAT('{Prefix(round)}', CAST(id AS VARCHAR), '-{Filler}')";

        /// <summary>Gets the sum of keys 1 through <paramref name="rows"/>.</summary>
        /// <param name="rows">Row count.</param>
        /// <returns>Expected key sum.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static long IdSum(int rows) => (long)rows * (rows + 1) / TriangularDivisor;

        /// <summary>Forces full blocking collections and reports the live managed heap.</summary>
        /// <returns>Managed bytes.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static long CollectedManagedBytes()
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
            return GC.GetTotalMemory(true);
        }

        /// <summary>Tracks the current version weakly.</summary>
        /// <param name="file">Open database.</param>
        /// <returns>Weak handle.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static WeakReference<DatabaseSnapshot> Track(DatabaseFile file) => new(file.Current);

        /// <summary>Counts collected intermediate versions, excluding the latest.</summary>
        /// <param name="handles">Weak handles in commit order; the last is the current version.</param>
        /// <returns>Collected intermediate versions.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int CountCollected(List<WeakReference<DatabaseSnapshot>> handles)
        {
            _ = CollectedManagedBytes();
            var collected = 0;
            for (var i = 0; i < handles.Count - 1; i++)
            {
                collected += handles[i].TryGetTarget(out _) ? 0 : 1;
            }

            return collected;
        }

        /// <summary>Gets the payload a contending writer gives row 1.</summary>
        /// <param name="prefix">Final round prefix, kept so prefix counts stay complete.</param>
        /// <param name="mark">Writer mark.</param>
        /// <returns>Payload text.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static string ContenderPayload(string prefix, string mark) => $"{prefix}1-{mark}";

        /// <summary>Reads row 1's payload.</summary>
        /// <param name="snapshot">Snapshot to read.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Payload, or null when absent.</returns>
        internal static async Task<string?> PayloadAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
        {
            var rows = snapshot.QuerySql("SELECT payload FROM pinned WHERE id = 1", cancellationToken).GetAsyncEnumerator(cancellationToken);
            await using (rows.ConfigureAwait(false))
            {
                return await rows.MoveNextAsync().ConfigureAwait(false) ? rows.Current["payload"] as string : null;
            }
        }

        /// <summary>
        /// Starts two writers from the same version, lets one publish, then lets the other reach publication and verifies its rejection.
        /// Ordering uses only completion handshakes; the bound only fails a hung drill.
        /// </summary>
        /// <param name="file">Open database.</param>
        /// <param name="root">Drill directory.</param>
        /// <param name="databasePath">Checkpoint path.</param>
        /// <param name="prefix">Final round prefix.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Observed contention outcome.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static async Task<Contention> ContendAsync(DatabaseFile file, string root, string databasePath, string prefix, CancellationToken cancellationToken)
        {
            var baseVersion = file.Current.Version;
            var winnerApplied = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            var loserApplied = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseWinner = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseLoser = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var winner = Contender(file, ContenderPayload(prefix, WinnerMark), winnerApplied, releaseWinner, cancellationToken);
            var loser = Contender(file, ContenderPayload(prefix, LoserMark), loserApplied, releaseLoser, cancellationToken);
            var winnerBase = await winnerApplied.Task.WaitAsync(HandshakeBound, cancellationToken).ConfigureAwait(false);
            var loserBase = await loserApplied.Task.WaitAsync(HandshakeBound, cancellationToken).ConfigureAwait(false);

            releaseWinner.SetResult();
            var winnerVersion = await winner.WaitAsync(HandshakeBound, cancellationToken).ConfigureAwait(false);
            var winnerHandle = new WeakReference<DatabaseSnapshot>(file.Current);

            releaseLoser.SetResult();
            var rejected = false;
            try
            {
                _ = await loser.WaitAsync(HandshakeBound, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException exception) when (exception.Message.StartsWith("Transaction conflict.", StringComparison.Ordinal))
            {
                rejected = true;
            }

            var versionAfterRejection = file.Current.Version;
            var winnerVisible = await PayloadAsync(file.Current, cancellationToken).ConfigureAwait(false) == ContenderPayload(prefix, WinnerMark);
            var rejection = Storage(root, databasePath);
            var staged = 0;
            foreach (var _ in Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories))
            {
                staged++;
            }

            var retryVersion = await file.WriteAsync((transaction, token) => Update(transaction, ContenderPayload(prefix, RetryMark), token), cancellationToken).ConfigureAwait(false);
            var retryVisible = await PayloadAsync(file.Current, cancellationToken).ConfigureAwait(false) == ContenderPayload(prefix, RetryMark);
            await file.CheckpointAsync(cancellationToken).ConfigureAwait(false);
            var afterCheckpoint = Storage(root, databasePath);

            return new(
                baseVersion,
                winnerBase == baseVersion && loserBase == baseVersion,
                winnerVersion,
                rejected,
                versionAfterRejection,
                winnerVisible,
                rejection.JournalSegments,
                staged,
                retryVersion,
                retryVisible,
                afterCheckpoint.JournalSegments,
                winnerHandle);
        }

        /// <summary>Counts rows, rows with a prefix and the key sum in one snapshot.</summary>
        /// <param name="snapshot">Snapshot to read.</param>
        /// <param name="prefix">Expected payload prefix.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="holder">Receives a weak diagnostic handle when reading the stalled watch.</param>
        /// <returns>Observed counts.</returns>
        /// <exception cref="InvalidOperationException">The aggregate returned no row.</exception>
        internal static async Task<Counts> CountAsync(DatabaseSnapshot snapshot, string prefix, CancellationToken cancellationToken, Holder? holder = null)
        {
            var sql = $"SELECT COUNT(*) AS n, SUM(CASE WHEN payload LIKE '{prefix}%' THEN 1 ELSE 0 END) AS original, SUM(id) AS total FROM pinned";
            var rows = snapshot.QuerySql(sql, cancellationToken).GetAsyncEnumerator(cancellationToken);
            holder?.TrackWatchedQuery(rows);
            await using (rows.ConfigureAwait(false))
            {
                if (!await rows.MoveNextAsync().ConfigureAwait(false))
                {
                    throw new InvalidOperationException("The count query returned no row.");
                }

                var row = rows.Current;
                return new(
                    Convert.ToInt64(row["n"], CultureInfo.InvariantCulture),
                    Convert.ToInt64(row["original"], CultureInfo.InvariantCulture),
                    Convert.ToInt64(row["total"], CultureInfo.InvariantCulture));
            }
        }

        /// <summary>Measures checkpoint, journal and total file lengths.</summary>
        /// <param name="root">Drill directory.</param>
        /// <param name="databasePath">Checkpoint path.</param>
        /// <returns>File lengths.</returns>
        internal static StorageSizes Storage(string root, string databasePath)
        {
            var journalPath = $"{databasePath}.wal";
            long database = 0;
            long journal = 0;
            long segments = 0;
            long total = 0;
            foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var length = new FileInfo(path).Length;
                total += length;
                if (path == databasePath)
                {
                    database = length;
                }
                else if (Path.GetDirectoryName(path) == journalPath)
                {
                    journal += length;
                    segments++;
                }
            }

            return new(database, journal, segments, total);
        }

        /// <summary>Starts a write that applies its update, reports its base version, then waits to be released for publication.</summary>
        /// <param name="file">Open database.</param>
        /// <param name="payload">Row 1 payload.</param>
        /// <param name="applied">Receives the version current while the update is applied.</param>
        /// <param name="release">Completed to let the write proceed to staging and publication.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Published version.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Task<long> Contender(DatabaseFile file, string payload, TaskCompletionSource<long> applied, TaskCompletionSource release, CancellationToken cancellationToken) =>
            file.WriteAsync(
                async (transaction, token) =>
                {
                    await Update(transaction, payload, token).ConfigureAwait(false);
                    applied.SetResult(file.Current.Version);
                    await release.Task.WaitAsync(HandshakeBound, token).ConfigureAwait(false);
                },
                cancellationToken).AsTask();

        /// <summary>Sets row 1's payload inside a transaction.</summary>
        /// <param name="transaction">Open transaction.</param>
        /// <param name="payload">Payload text without quotes.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Completion of the update.</returns>
        private static async ValueTask Update(DatabaseTransaction transaction, string payload, CancellationToken cancellationToken) =>
            _ = await transaction.ExecuteSqlAsync($"UPDATE pinned SET payload = '{payload}' WHERE id = 1", cancellationToken).ConfigureAwait(false);

        /// <summary>Row counts used to verify a snapshot.</summary>
        /// <param name="Rows">All rows.</param>
        /// <param name="Original">Rows whose payload has the expected prefix.</param>
        /// <param name="IdSum">Sum of keys.</param>
        internal readonly record struct Counts(long Rows, long Original, long IdSum);

        /// <summary>Storage file lengths.</summary>
        /// <param name="DatabaseFile">Checkpoint length.</param>
        /// <param name="Journal">Combined journal segment length.</param>
        /// <param name="JournalSegments">Journal segment count.</param>
        /// <param name="Total">Every file in the drill directory.</param>
        internal readonly record struct StorageSizes(long DatabaseFile, long Journal, long JournalSegments, long Total);

        /// <summary>Observed contention outcome.</summary>
        /// <param name="BaseVersion">Version both writers started from.</param>
        /// <param name="BothCapturedBase">Whether both writers observed the base version while staged.</param>
        /// <param name="WinnerVersion">Version the winner published.</param>
        /// <param name="LoserRejected">Whether the loser failed with a transaction conflict.</param>
        /// <param name="VersionAfterRejection">Published version after the rejection.</param>
        /// <param name="WinnerVisibleAfterRejection">Whether row 1 held the winner's payload after the rejection.</param>
        /// <param name="JournalSegmentsAfterRejection">Journal segments after the rejection.</param>
        /// <param name="StagedFilesAfterRejection">Temporary files after the rejection.</param>
        /// <param name="RetryVersion">Version the retried loser published.</param>
        /// <param name="RetryVisible">Whether row 1 held the retried payload.</param>
        /// <param name="JournalSegmentsAfterRetryCheckpoint">Journal segments after the retry checkpoint.</param>
        /// <param name="Winner">Weak handle to the winner's version.</param>
        internal readonly record struct Contention(
            long BaseVersion,
            bool BothCapturedBase,
            long WinnerVersion,
            bool LoserRejected,
            long VersionAfterRejection,
            bool WinnerVisibleAfterRejection,
            long JournalSegmentsAfterRejection,
            long StagedFilesAfterRejection,
            long RetryVersion,
            bool RetryVisible,
            long JournalSegmentsAfterRetryCheckpoint,
            WeakReference<DatabaseSnapshot> Winner);

        /// <summary>Owns the drill's explicit pins and observes their reachability after release.</summary>
        internal sealed class Holder
        {
            /// <summary>Upper bound on the return of frames that held a released snapshot.</summary>
            private static readonly TimeSpan ReleaseBound = TimeSpan.FromSeconds(5);

            /// <summary>Upper bound on optional heap dump collection.</summary>
            private static readonly TimeSpan DumpBound = TimeSpan.FromSeconds(30);

            /// <summary>Upper bound on waiting for a stopped collector to exit.</summary>
            private static readonly TimeSpan DumpShutdownBound = TimeSpan.FromSeconds(5);

            /// <summary>Snapshot retained from before the rewrite sequence.</summary>
            private DatabaseSnapshot? _pinned;

            /// <summary>Watch enumerator left suspended after its first item.</summary>
            private IAsyncEnumerator<DatabaseSnapshot>? _watch;

            /// <summary>Weak handle to the pinned snapshot.</summary>
            private WeakReference<DatabaseSnapshot>? _pinnedHandle;

            /// <summary>Weak handle to the stalled watch's first item.</summary>
            private WeakReference<DatabaseSnapshot>? _watchHandle;

            /// <summary>Weak diagnostic handle to the disposed watch iterator.</summary>
            private WeakReference<IAsyncEnumerator<DatabaseSnapshot>>? _watchIterator;

            /// <summary>Weak diagnostic handle to the stalled snapshot's disposed query iterator.</summary>
            private WeakReference<IAsyncEnumerator<IReadOnlyDictionary<string, object?>>>? _watchedQueryIterator;

            /// <summary>Weak diagnostic handle to the task returned by the stalled snapshot's read.</summary>
            private WeakReference<Task<Counts>>? _watchedQueryTask;

            /// <summary>Version first yielded by the watch, for finding the snapshot in a dump.</summary>
            private long _watchedVersion;

            /// <summary>Retains the current snapshot.</summary>
            /// <param name="file">Open database.</param>
            /// <returns>Pinned version.</returns>
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal long Pin(DatabaseFile file)
            {
                _pinned = file.Current;
                _pinnedHandle = new(_pinned);
                return _pinned.Version;
            }

            /// <summary>Starts a watch, consumes one item, then stops pulling.</summary>
            /// <param name="file">Open database.</param>
            /// <returns>Version yielded before the stall.</returns>
            /// <exception cref="InvalidOperationException">The watch ended without yielding.</exception>
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal async Task<long> StallWatchAsync(DatabaseFile file)
            {
                _watch = file.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
                _watchIterator = new(_watch);
                if (!await _watch.MoveNextAsync())
                {
                    throw new InvalidOperationException("The watch ended before yielding.");
                }

                _watchHandle = new(_watch.Current);
                _watchedVersion = _watch.Current.Version;
                return _watchedVersion;
            }

            /// <summary>Reads the pinned snapshot.</summary>
            /// <param name="cancellationToken">Cancellation token.</param>
            /// <returns>Observed counts.</returns>
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal Task<Counts> ReadPinnedAsync(CancellationToken cancellationToken) =>
                CountAsync(_pinned!, Prefix(0), cancellationToken);

            /// <summary>Reads the stalled watch item.</summary>
            /// <param name="cancellationToken">Cancellation token.</param>
            /// <returns>Observed counts.</returns>
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal Task<Counts> ReadWatchedAsync(CancellationToken cancellationToken)
            {
                var task = CountAsync(_watch!.Current, Prefix(0), cancellationToken, this);
                _watchedQueryTask = new(task);
                return task;
            }

            /// <summary>Tracks the watched query iterator without prolonging its lifetime.</summary>
            /// <param name="iterator">Query iterator owned by the count operation.</param>
            internal void TrackWatchedQuery(IAsyncEnumerator<IReadOnlyDictionary<string, object?>> iterator) =>
                _watchedQueryIterator = new(iterator);

            /// <summary>Resumes the stalled watch once.</summary>
            /// <returns>Version yielded after resumption.</returns>
            /// <exception cref="InvalidOperationException">The watch ended without resuming.</exception>
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal async Task<long> ResumeWatchAsync()
            {
                if (!await _watch!.MoveNextAsync())
                {
                    throw new InvalidOperationException("The watch ended before resuming.");
                }

                return _watch.Current.Version;
            }

            /// <summary>Drops the pin and disposes the watch, then checks reachability.</summary>
            /// <param name="failures">Receives diagnostics if the stalled snapshot survives.</param>
            /// <returns>Whether the pinned and first watched snapshots were collected.</returns>
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal async Task<(bool Pinned, bool Watched)> ReleaseAsync(List<string> failures)
            {
                // A read that completed asynchronously resumes its caller on the reader's own stack. Leave it before measuring.
                await Task.Yield();
                await _watch!.DisposeAsync();
                _watch = null;
                _pinned = null;
                var started = Stopwatch.GetTimestamp();
                bool pinned;
                bool watched;
                do
                {
                    // The previous thread can still be returning from the reader's frames. A real leak survives the whole wait.
                    _ = CollectedManagedBytes();
                    pinned = !IsAlive(_pinnedHandle!);
                    watched = !IsAlive(_watchHandle!);
                }
                while (!(pinned && watched) && Stopwatch.GetElapsedTime(started) < ReleaseBound);

                if (!watched)
                {
                    ReportWatchRetention(failures);
                    CaptureRetentionDump(failures);
                }

                return (pinned, watched);
            }

            /// <summary>Checks a weak handle without leaving its target in the caller's frame during a dump.</summary>
            /// <typeparam name="T">Type of the weak target.</typeparam>
            /// <param name="handle">Weak diagnostic handle.</param>
            /// <returns>Whether the target survived the release collection.</returns>
            [MethodImpl(MethodImplOptions.NoInlining)]
            private static bool IsAlive<T>(WeakReference<T> handle)
                where T : class => handle.TryGetTarget(out _);

            /// <summary>Optionally captures a heap dump on the failing frame for SOS dumpobj and gcroot.</summary>
            /// <param name="failures">Receives the dump collection outcome.</param>
            /// <remarks>Set REACTIVEDB_PINNED_SNAPSHOT_DUMP to an output file path and put dotnet-dump on PATH to capture it.</remarks>
            private static void CaptureRetentionDump(List<string> failures)
            {
                var path = Environment.GetEnvironmentVariable("REACTIVEDB_PINNED_SNAPSHOT_DUMP");
                if (string.IsNullOrWhiteSpace(path))
                {
                    return;
                }

                if (File.Exists(path))
                {
                    failures.Add($"The snapshot GC root dump path already exists: '{path}'.");
                    return;
                }

                var start = new ProcessStartInfo("dotnet-dump")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    ArgumentList = { "collect", "--process-id", Environment.ProcessId.ToString(CultureInfo.InvariantCulture), "--type", "Heap", "--output", path },
                };
                try
                {
                    using var collector = Process.Start(start);
                    if (collector is null)
                    {
                        failures.Add("The snapshot GC root dump collector did not start.");
                        return;
                    }

                    collector.BeginOutputReadLine();
                    if (!collector.WaitForExit(DumpBound))
                    {
                        collector.Kill(entireProcessTree: true);
                        _ = collector.WaitForExit(DumpShutdownBound);
                        failures.Add("The snapshot GC root dump collector timed out.");
                    }
                    else
                    {
                        failures.Add(File.Exists(path)
                            ? $"Snapshot GC root dump file '{path}'. Match the version with dumpheap -type ReactiveDB.DatabaseSnapshot and dumpobj, then run gcroot on its address."
                            : "The snapshot GC root dump collector did not produce a file.");
                    }
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
                {
                    failures.Add($"The snapshot GC root dump collector failed: {exception.Message}");
                }
            }

            /// <summary>Reports which candidate owners survived the same collection as the stalled snapshot.</summary>
            /// <param name="failures">Receives the snapshot identity and liveness of candidate owners.</param>
            private void ReportWatchRetention(List<string> failures)
            {
                var runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
                var architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture;
                var identity = string.Create(CultureInfo.InvariantCulture, $"Snapshot version {_watchedVersion} survived release in process {Environment.ProcessId}");
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{identity} on {runtime} ({architecture}, {Environment.ProcessorCount} processors)."));
                var watchIteratorAlive = IsAlive(_watchIterator!);
                var queryIteratorAlive = IsAlive(_watchedQueryIterator!);
                var queryTaskAlive = IsAlive(_watchedQueryTask!);
                var query = $"watched query iterator={queryIteratorAlive}, watched query task={queryTaskAlive}";
                failures.Add($"Candidate liveness after disposal: DatabaseFile.WatchAsync iterator={watchIteratorAlive}, {query}.");
            }
        }

        /// <summary>Drill output.</summary>
        internal sealed class Report
        {
            /// <summary>Gets the scalar measurements.</summary>
            public required Dictionary<string, double> Summary { get; init; }

            /// <summary>Gets the per-round measurements taken after each checkpoint while pins are held.</summary>
            public required Dictionary<string, double[]> Rounds { get; init; }

            /// <summary>Gets failed verification messages.</summary>
            public required List<string> Failures { get; init; }
        }

        /// <summary>Provides trimming-safe report serialization.</summary>
        [System.Text.Json.Serialization.JsonSerializable(typeof(Report))]
        internal sealed partial class ReportJsonContext : System.Text.Json.Serialization.JsonSerializerContext
        {
        }
    }
}
