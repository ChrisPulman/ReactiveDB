// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks exact temporal functions through parameters, persistence and reactive replay.</summary>
public sealed class TemporalCarrierAcceptanceTests
{
    /// <summary>Nanosecond value immediately before the epoch.</summary>
    private const string Stamp = "1969-12-31 23:59:59.999999999";

    /// <summary>Interval whose components must remain independent.</summary>
    private const string Span = "-2 months 3 days -4 microseconds";

    /// <summary>Functions shared by parameter, table and reactive executions.</summary>
    private const string Projection = "SELECT epoch_ns(stamp) AS ns, strftime(stamp, '%Y-%m-%d %H:%M:%S.%n') AS formatted, span FROM moments";

    /// <summary>Reopened values and committed replay agree with the same functions applied to parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParametersAndRecoveredReplay()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "carriers.dbrx");
        var token = CancellationToken.None;
        try
        {
            var template = SqlParameters.Prepare(Projection.Replace("FROM moments", "FROM (SELECT CAST(? AS TIMESTAMP_NS) AS stamp, CAST(? AS INTERVAL) AS span) moments", StringComparison.Ordinal));
            var expected = await template.Bind(Stamp, Span).Query(new Database().Current, token).SingleAsync();
            await CheckAsync(expected);
            await using (var original = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await original.ExecuteSqlAsync("CREATE TABLE moments (id INTEGER PRIMARY KEY, stamp TIMESTAMP_NS, span INTERVAL)", token);
                _ = await original.ExecuteSqlAsync($"INSERT INTO moments VALUES (1, '{Stamp}', '{Span}')", token);
            }

            await using (var journal = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(await journal.Current.QuerySql(Projection, token).SingleAsync());
                await journal.CheckpointAsync(token);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            using var cancellation = new CancellationTokenSource(TestHangGuard.Duration);
            var sink = new TypeCarrierAcceptanceTests.Sink();
            using var subscription = recovered.ObserveQuery(Projection, cancellation.Token).Subscribe(sink);
            var initial = await sink.Values.Reader.ReadAsync(cancellation.Token);
            _ = await recovered.ExecuteSqlAsync("UPDATE moments SET id = 2", cancellation.Token);
            QueryObservation replay;
            do
            {
                replay = await sink.Values.Reader.ReadAsync(cancellation.Token);
            }
            while (replay.Version != recovered.Current.Version);

            foreach (var observation in new[] { initial, replay })
            {
                await Assert.That(observation.Rows.Length).IsEqualTo(1);
                await CheckAsync(observation.Rows[0]);
            }
        }
        finally
        {
            Directory.Delete(directory.FullName, true);
        }
    }

    /// <summary>Executes a recovered projection and its replay with a forced scan implementation.</summary>
    /// <param name="lowered">Enable batch plans.</param>
    /// <param name="scalar">Use reference kernels for batches.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(true, false)]
    public async Task RecoveredScan(bool lowered, bool scalar)
    {
        const string sql = "SELECT stamp, span FROM moments WHERE observed >= TIMESTAMP '1970-01-01 00:00:00'";
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "scan.dbrx");
        var enabled = SqlVectorization.Enabled;
        var mode = SqlVectorization.Mode;
        const int timeoutSeconds = 10;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var token = cancellation.Token;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE TABLE moments (id INTEGER, observed TIMESTAMP, stamp TIMESTAMP_NS, span INTERVAL)", token);
                _ = await db.ExecuteSqlAsync("INSERT INTO moments SELECT 0, TIMESTAMP '1969-12-31 23:59:59', NULL, NULL FROM range(32) r(i)", token);
                _ = await db.ExecuteSqlAsync($"INSERT INTO moments VALUES (1, TIMESTAMP '1970-01-01 00:00:00', '{Stamp}', '{Span}')", token);
                await db.CheckpointAsync(token);
            }

            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = scalar ? VectorExecution.Scalar : VectorExecution.Vector;
            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            var plan = await recovered.Current.QuerySql($"EXPLAIN ANALYZE {sql}", token).ToArrayAsync();
            var metrics = new Dictionary<string, object?>();
            foreach (var metric in plan)
            {
                metrics[(string)metric["explain_key"]!] = metric["explain_value"];
            }

            await Assert.That(metrics["vectorized"]).IsEqualTo(lowered ? "scan, filter, projection" : "none");
            await Assert.That(metrics.GetValueOrDefault("vectorized_batches")).IsEqualTo(lowered ? "1" : null);
            var direct = await recovered.Current.QuerySql(sql, token).SingleAsync();
            var sink = new TypeCarrierAcceptanceTests.Sink();
            using var subscription = recovered.ObserveQuery(sql, token).Subscribe(sink);
            var initial = await sink.Values.Reader.ReadAsync(token);
            _ = await recovered.ExecuteSqlAsync("UPDATE moments SET id = 2 WHERE id = 1", token);
            QueryObservation replay;
            do
            {
                replay = await sink.Values.Reader.ReadAsync(token);
            }
            while (replay.Version != recovered.Current.Version);

            foreach (var row in new[] { direct, initial.Rows.Single(), replay.Rows.Single() })
            {
                await Assert.That(row["stamp"]).IsEqualTo(new SqlExtendedTemporal(-1, SqlTemporalUnit.Nanosecond));
                await CheckIntervalAsync((Interval)row["span"]!);
            }
        }
        finally
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = mode;
            directory.Delete(true);
        }
    }

    /// <summary>Checks exact precision and the interval component tuple independently.</summary>
    /// <param name="row">Temporal result.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(Row row)
    {
        await Assert.That(row["ns"]).IsEqualTo(-1L);
        await Assert.That(row["formatted"]).IsEqualTo(Stamp);
        await CheckIntervalAsync((Interval)row["span"]!);
    }

    /// <summary>Checks components separately because equal interval magnitudes can have different parts.</summary>
    /// <param name="interval">Recovered interval.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckIntervalAsync(Interval interval)
    {
        const int months = -2;
        const int days = 3;
        const long micros = -4;
        await Assert.That(interval.Months).IsEqualTo(months);
        await Assert.That(interval.Days).IsEqualTo(days);
        await Assert.That(interval.Microseconds).IsEqualTo(micros);
    }
}
