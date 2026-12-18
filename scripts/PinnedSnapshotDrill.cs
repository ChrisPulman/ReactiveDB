// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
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

if (args.Length != ArgumentCount
    || !int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var rows) || rows < MinimumRows || rows > MaximumRows
    || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var rounds) || rounds < 1 || rounds > MaximumRounds)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run scripts/PinnedSnapshotDrill.cs -- <rows (2..200000)> <rounds (1..500)>");
    return UsageError;
}

var root = Path.Combine(Path.GetTempPath(), $"reactivedb-pinned-{Guid.NewGuid():N}");

_ = Directory.CreateDirectory(root);

var databasePath = Path.Combine(root, "pinned.dbrx");

var token = CancellationToken.None;

var failures = new List<string>();

var summary = new Dictionary<string, double>(StringComparer.Ordinal) { ["rows"] = rows, ["rounds"] = rounds };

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

        var (pinCollected, watchCollected) = await holder.ReleaseAsync();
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
    Directory.Delete(root, true);
}

namespace PinnedDrill
{
    /// <summary>Pins a snapshot and stalls a watch across rewrites and checkpoints, then measures what each retains.</summary>
    internal static partial class PinnedSnapshotDrill
    {
        /// <summary>Divisor for the triangular key sum.</summary>
        private const long TriangularDivisor = 2;

        /// <summary>Filler appended to every payload.</summary>
        private const string Filler = "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx";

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

        /// <summary>Counts rows, rows with a prefix and the key sum in one snapshot.</summary>
        /// <param name="snapshot">Snapshot to read.</param>
        /// <param name="prefix">Expected payload prefix.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Observed counts.</returns>
        /// <exception cref="InvalidOperationException">The aggregate returned no row.</exception>
        internal static async Task<Counts> CountAsync(DatabaseSnapshot snapshot, string prefix, CancellationToken cancellationToken)
        {
            var sql = $"SELECT COUNT(*) AS n, SUM(CASE WHEN payload LIKE '{prefix}%' THEN 1 ELSE 0 END) AS original, SUM(id) AS total FROM pinned";
            var rows = snapshot.QuerySql(sql, cancellationToken).GetAsyncEnumerator(cancellationToken);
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

        /// <summary>Owns every strong reference to the pinned resources so release is observable.</summary>
        internal sealed class Holder
        {
            /// <summary>Snapshot retained from before the rewrite sequence.</summary>
            private DatabaseSnapshot? _pinned;

            /// <summary>Watch enumerator left suspended after its first item.</summary>
            private IAsyncEnumerator<DatabaseSnapshot>? _watch;

            /// <summary>Weak handle to the pinned snapshot.</summary>
            private WeakReference<DatabaseSnapshot>? _pinnedHandle;

            /// <summary>Weak handle to the stalled watch's first item.</summary>
            private WeakReference<DatabaseSnapshot>? _watchHandle;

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
                if (!await _watch.MoveNextAsync())
                {
                    throw new InvalidOperationException("The watch ended before yielding.");
                }

                _watchHandle = new(_watch.Current);
                return _watch.Current.Version;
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
            internal Task<Counts> ReadWatchedAsync(CancellationToken cancellationToken) =>
                CountAsync(_watch!.Current, Prefix(0), cancellationToken);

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
            /// <returns>Whether the pinned and first watched snapshots were collected.</returns>
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal async Task<(bool Pinned, bool Watched)> ReleaseAsync()
            {
                await _watch!.DisposeAsync();
                _watch = null;
                _pinned = null;
                _ = CollectedManagedBytes();
                return (!_pinnedHandle!.TryGetTarget(out _), !_watchHandle!.TryGetTarget(out _));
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
