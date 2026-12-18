// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>End-to-end SQL workloads that consume every result row and compare it with the reference evaluator.</summary>
internal sealed class EndToEndWorkloads
{
    /// <summary>Selected key column.</summary>
    private const string Id = "id";

    /// <summary>Selected amount column.</summary>
    private const string AmountColumn = "amount";

    /// <summary>Selected region column.</summary>
    private const string RegionColumn = "region";

    /// <summary>Grouped count column.</summary>
    private const string CountColumn = "n";

    /// <summary>Grouped sum column.</summary>
    private const string TotalColumn = "total";

    /// <summary>Join projection and probe side.</summary>
    private const string JoinProjection = "SELECT o.id AS id, c.region AS region FROM orders o";

    /// <summary>Selective key range.</summary>
    private readonly string _range;

    /// <summary>Statement verifying the appended batch.</summary>
    private readonly string _batchRead;

    /// <summary>Statement incrementing the appended batch.</summary>
    private readonly string _batchUpdate;

    /// <summary>Statement removing the appended batch.</summary>
    private readonly string _batchDelete;

    /// <summary>Appended batch.</summary>
    private readonly string _batchInsert;

    /// <summary>One point query per probe.</summary>
    private readonly string[] _points;

    /// <summary>Initializes a new instance of the <see cref="EndToEndWorkloads"/> class.</summary>
    /// <param name="orders">Order count.</param>
    public EndToEndWorkloads(int orders)
    {
        Dataset = new(orders);
        Load = Dataset.InsertStatements();
        JournalTail = Dataset.JournalUpdates();
        _points = new string[EndToEndDataset.ProbeCount];
        for (var index = 0; index < _points.Length; index++)
        {
            _points[index] = string.Create(CultureInfo.InvariantCulture, $"SELECT id, amount FROM orders WHERE id = {Dataset.Probes[index]}");
        }

        _range = string.Create(CultureInfo.InvariantCulture, $"SELECT id, amount FROM orders WHERE id BETWEEN {Dataset.RangeLow} AND {Dataset.RangeHigh}");
        _batchInsert = Dataset.WriteBatchInsert();
        _batchUpdate = string.Create(CultureInfo.InvariantCulture, $"UPDATE orders SET amount = amount + 1 WHERE id >= {orders}");
        _batchRead = string.Create(CultureInfo.InvariantCulture, $"SELECT id, amount FROM orders WHERE id >= {orders}");
        _batchDelete = string.Create(CultureInfo.InvariantCulture, $"DELETE FROM orders WHERE id >= {orders}");
        ExpectedPoints = Dataset.ExpectedPointReads();
        ExpectedRange = Dataset.ExpectedRange();
        ExpectedScan = Dataset.ExpectedScan(0);
        ExpectedRecoveredScan = Dataset.ExpectedScan(1);
        ExpectedInnerJoin = Dataset.ExpectedJoin(false);
        ExpectedLeftJoin = Dataset.ExpectedJoin(true);
        ExpectedStatus = Dataset.ExpectedStatusAggregate();
        ExpectedRegion = Dataset.ExpectedRegionAggregate();
        ExpectedBatch = Dataset.ExpectedWriteBatch();
    }

    /// <summary>Gets the generated dataset.</summary>
    internal EndToEndDataset Dataset { get; }

    /// <summary>Gets the loading statements.</summary>
    internal IReadOnlyList<string> Load { get; }

    /// <summary>Gets the post-checkpoint journal updates.</summary>
    internal IReadOnlyList<string> JournalTail { get; }

    /// <summary>Gets the expected point probes.</summary>
    internal ResultDigest ExpectedPoints { get; }

    /// <summary>Gets the expected selective range.</summary>
    internal ResultDigest ExpectedRange { get; }

    /// <summary>Gets the expected nonselective scan.</summary>
    internal ResultDigest ExpectedScan { get; }

    /// <summary>Gets the expected scan after journal replay.</summary>
    internal ResultDigest ExpectedRecoveredScan { get; }

    /// <summary>Gets the expected inner join.</summary>
    internal ResultDigest ExpectedInnerJoin { get; }

    /// <summary>Gets the expected left join.</summary>
    internal ResultDigest ExpectedLeftJoin { get; }

    /// <summary>Gets the expected per-status aggregate.</summary>
    internal ResultDigest ExpectedStatus { get; }

    /// <summary>Gets the expected per-region join aggregate.</summary>
    internal ResultDigest ExpectedRegion { get; }

    /// <summary>Gets the expected updated write batch.</summary>
    internal ResultDigest ExpectedBatch { get; }

    /// <summary>Runs every point probe sequentially.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <returns>Verified digest.</returns>
    internal async Task<ResultDigest> PointReadsAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var digest = default(ResultDigest);
        foreach (var sql in _points)
        {
            digest = await KeyValueAsync(snapshot, sql, AmountColumn, digest).ConfigureAwait(false);
        }

        EndToEndDataset.Verify("Point reads", ExpectedPoints, digest);
        return digest;
    }

    /// <summary>Runs the point probes on several concurrent readers sharing a snapshot.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <param name="readers">Concurrent readers.</param>
    /// <returns>Combined verified digest.</returns>
    internal async Task<ResultDigest> ConcurrentPointReadsAsync(DatabaseSnapshot snapshot, int readers)
    {
        var tasks = new Task<ResultDigest>[readers];
        for (var reader = 0; reader < readers; reader++)
        {
            tasks[reader] = Task.Run(() => PointReadsAsync(snapshot));
        }

        var digests = await Task.WhenAll(tasks).ConfigureAwait(false);
        var combined = default(ResultDigest);
        foreach (var digest in digests)
        {
            combined = new(combined.Rows + digest.Rows, unchecked(combined.Checksum + digest.Checksum));
        }

        return combined;
    }

    /// <summary>Reads the selective key range.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <returns>Verified digest.</returns>
    internal async Task<ResultDigest> RangeReadAsync(DatabaseSnapshot snapshot) =>
        Checked("Range read", ExpectedRange, await KeyValueAsync(snapshot, _range, AmountColumn, default).ConfigureAwait(false));

    /// <summary>Reads every order through a predicate that matches all rows.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <returns>Verified digest.</returns>
    internal async Task<ResultDigest> ScanAsync(DatabaseSnapshot snapshot) =>
        Checked("Nonselective scan", ExpectedScan, await KeyValueAsync(snapshot, "SELECT id, amount FROM orders WHERE amount > 0", AmountColumn, default).ConfigureAwait(false));

    /// <summary>Joins orders to customer regions.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <returns>Verified digest.</returns>
    internal async Task<ResultDigest> InnerJoinAsync(DatabaseSnapshot snapshot) =>
        Checked("Inner join", ExpectedInnerJoin, await KeyValueAsync(snapshot, $"{JoinProjection} JOIN customers c ON o.customer_id = c.id", RegionColumn, default).ConfigureAwait(false));

    /// <summary>Left joins orders to customer regions, retaining orphan orders.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <returns>Verified digest.</returns>
    internal async Task<ResultDigest> LeftJoinAsync(DatabaseSnapshot snapshot) =>
        Checked("Left join", ExpectedLeftJoin, await KeyValueAsync(snapshot, $"{JoinProjection} LEFT JOIN customers c ON o.customer_id = c.id", RegionColumn, default).ConfigureAwait(false));

    /// <summary>Groups orders by status.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <returns>Verified digest.</returns>
    internal async Task<ResultDigest> StatusAggregateAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var digest = default(ResultDigest);
        const string sql = "SELECT status, COUNT(*) AS n, COUNT(note) AS notes, SUM(amount) AS total, MIN(amount) AS low, MAX(amount) AS high FROM orders GROUP BY status ORDER BY status";
        await foreach (var row in snapshot.QuerySql(sql, CancellationToken.None).ConfigureAwait(false))
        {
            var contribution = EndToEndDataset.StatusRow(
                EndToEndDataset.ToInt64(row["status"]),
                EndToEndDataset.ToInt64(row[CountColumn]),
                EndToEndDataset.ToInt64(row["notes"]),
                EndToEndDataset.ToInt64(row[TotalColumn]),
                EndToEndDataset.ToInt64(row["low"]),
                EndToEndDataset.ToInt64(row["high"]));
            digest = digest.AddOrdered(digest.Rows, contribution);
        }

        return Checked("Status aggregate", ExpectedStatus, digest);
    }

    /// <summary>Joins and groups matched orders by customer region.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <returns>Verified digest.</returns>
    internal async Task<ResultDigest> RegionAggregateAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var digest = default(ResultDigest);
        const string sql = "SELECT c.region AS region, COUNT(*) AS n, SUM(o.amount) AS total FROM orders o JOIN customers c ON o.customer_id = c.id GROUP BY c.region ORDER BY region";
        await foreach (var row in snapshot.QuerySql(sql, CancellationToken.None).ConfigureAwait(false))
        {
            var contribution = EndToEndDataset.RegionRow(EndToEndDataset.ToInt64(row[RegionColumn]), EndToEndDataset.ToInt64(row[CountColumn]), EndToEndDataset.ToInt64(row[TotalColumn]));
            digest = digest.AddOrdered(digest.Rows, contribution);
        }

        return Checked("Region aggregate", ExpectedRegion, digest);
    }

    /// <summary>Durably appends, updates, verifies and deletes one batch, restoring the original rows.</summary>
    /// <param name="file">Durable database.</param>
    /// <returns>Verified digest of the updated batch.</returns>
    internal async Task<ResultDigest> WriteCycleAsync(DatabaseFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        RequireAffected("Insert", await file.ExecuteSqlAsync(_batchInsert, CancellationToken.None).ConfigureAwait(false));
        RequireAffected("Update", await file.ExecuteSqlAsync(_batchUpdate, CancellationToken.None).ConfigureAwait(false));
        var digest = await KeyValueAsync(file.Current, _batchRead, AmountColumn, default).ConfigureAwait(false);
        RequireAffected("Delete", await file.ExecuteSqlAsync(_batchDelete, CancellationToken.None).ConfigureAwait(false));
        return Checked("Write cycle", ExpectedBatch, digest);
    }

    /// <summary>Reopens a database from its checkpoint and journal, then scans every order.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Verified digest after replay.</returns>
    internal async Task<ResultDigest> RecoverAsync(string path)
    {
        var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None).ConfigureAwait(false);
        await using (file.ConfigureAwait(false))
        {
            var digest = await KeyValueAsync(file.Current, "SELECT id, amount FROM orders", AmountColumn, default).ConfigureAwait(false);
            return Checked("Recovery", ExpectedRecoveredScan, digest);
        }
    }

    /// <summary>Folds key and value pairs; a null value contributes -1.</summary>
    /// <param name="snapshot">Consistent catalog.</param>
    /// <param name="sql">Query.</param>
    /// <param name="value">Value column.</param>
    /// <param name="digest">Initial digest.</param>
    /// <returns>Updated digest.</returns>
    private static async Task<ResultDigest> KeyValueAsync(DatabaseSnapshot snapshot, string sql, string value, ResultDigest digest)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        await foreach (var row in snapshot.QuerySql(sql, CancellationToken.None).ConfigureAwait(false))
        {
            var cell = row[value];
            digest = digest.Add(EndToEndDataset.Mix(EndToEndDataset.ToInt64(row[Id]), cell is null ? -1 : EndToEndDataset.ToInt64(cell)));
        }

        return digest;
    }

    /// <summary>Verifies and returns a digest.</summary>
    /// <param name="workload">Workload name.</param>
    /// <param name="expected">Reference result.</param>
    /// <param name="actual">Measured result.</param>
    /// <returns>The measured result.</returns>
    private static ResultDigest Checked(string workload, ResultDigest expected, ResultDigest actual)
    {
        EndToEndDataset.Verify(workload, expected, actual);
        return actual;
    }

    /// <summary>Throws unless a mutation touched exactly the batch.</summary>
    /// <param name="operation">Mutation name.</param>
    /// <param name="affected">Reported affected rows.</param>
    /// <exception cref="InvalidDataException">The affected count differs from the batch size.</exception>
    private static void RequireAffected(string operation, long affected)
    {
        if (affected != EndToEndDataset.WriteBatch)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{operation} affected {affected} rows; expected {EndToEndDataset.WriteBatch}."));
        }
    }
}
