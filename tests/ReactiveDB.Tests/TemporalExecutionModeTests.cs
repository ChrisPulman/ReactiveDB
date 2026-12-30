// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Compares recovered temporal values between the execution modes (TIME-16).</summary>
public sealed class TemporalExecutionModeTests
{
    /// <summary>Query that carries nanoseconds and interval parts through a sort.</summary>
    private const string Values = "SELECT id, stamp, span, micros, day FROM moments ORDER BY id";

    /// <summary>Rows of <see cref="Values"/> as epoch nanoseconds, interval parts, epoch microseconds and epoch days.</summary>
    private const string Expected =
        "1:-1:-2,3,-4:-1:-1|2:1709210096123456789:1,-2,3:1709210096123456:19782|3:null:null:null:null|4:-2:-2,3,-4:-2:-2|5:0:0,0,0:0:0";

    /// <summary>Every mode returns the same exact values, and only the batch modes select the batch plan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoveredValuesAgree()
    {
        const string before = "SELECT COUNT(*) AS n FROM moments WHERE micros < TIMESTAMP '1970-01-01'";
        const string groups = "SELECT micros, COUNT(*) AS n FROM moments GROUP BY micros ORDER BY micros";
        const string functions = "SELECT epoch_ns(stamp) AS ns, datepart('month', span) AS months, datepart('day', span) AS days, datepart('microsecond', span) AS micros FROM moments ORDER BY id";
        using var root = new TransferRoot();
        await using var file = await RecoverAsync(root);
        foreach (var (lowered, mode) in Modes())
        {
            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = mode;
            await Assert.That(Render(await RowsAsync(file, Values, lowered ? "scan, sort, projection" : SqlVectorizedFixture.None))).IsEqualTo(Expected);
            var count = await RowsAsync(file, before, lowered ? SqlVectorizedFixture.FilteredAggregate : SqlVectorizedFixture.None);
            await Assert.That(Render(count)).IsEqualTo("2");
            var grouped = await RowsAsync(file, groups, lowered ? SqlVectorizedFixture.Grouped : SqlVectorizedFixture.None);
            await Assert.That(Render(grouped)).IsEqualTo("-2:1|-1:1|0:1|1709210096123456:1|null:1");

            // Functions of nanoseconds and intervals have no batch kernel, so every mode uses the row plan.
            var parts = await RowsAsync(file, functions, SqlVectorizedFixture.None);
            await Assert.That(Render(parts)).IsEqualTo("-1:-2:3:-4|1709210096123456789:1:-2:3|null:null:null:null|-2:-2:3:-4|0:0:0:0");
        }
    }

    /// <summary>Reactive queries over recovered data deliver the same initial values and the same replay in every mode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReactiveReplayAgrees()
    {
        foreach (var (lowered, mode) in Modes())
        {
            using var root = new TransferRoot();
            await using var file = await RecoverAsync(root);
            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = mode;
            using var cancellation = new CancellationTokenSource(TestHangGuard.Duration);
            var sink = new TypeCarrierAcceptanceTests.Sink();
            using var subscription = file.ObserveQuery(Values, cancellation.Token).Subscribe(sink);
            var initial = await sink.Values.Reader.ReadAsync(cancellation.Token);
            await Assert.That(Render(Order(initial))).IsEqualTo(Expected);
            _ = await file.ExecuteSqlAsync("UPDATE moments SET stamp = '1970-01-01 00:00:00.000000001', span = '3 months -4 days 5 microseconds' WHERE id = 5", cancellation.Token);
            QueryObservation replay;
            do
            {
                replay = await sink.Values.Reader.ReadAsync(cancellation.Token);
            }
            while (replay.Version != file.Current.Version);

            await Assert.That(Render(Order(replay))).IsEqualTo(Expected.Replace("5:0:0,0,0", "5:1:3,-4,5", StringComparison.Ordinal));
        }
    }

    /// <summary>Lists row execution, the scalar batch reference and the vector kernels.</summary>
    /// <returns>Whether queries may use batches, and the batch kernels.</returns>
    private static (bool Lowered, VectorExecution Mode)[] Modes() =>
        [(false, VectorExecution.Vector), (true, VectorExecution.Scalar), (true, VectorExecution.Vector)];

    /// <summary>Writes temporal values, then reopens the file after journal replay and after a checkpoint.</summary>
    /// <param name="root">Directory of the file.</param>
    /// <returns>Recovered file.</returns>
    private static async Task<DatabaseFile> RecoverAsync(TransferRoot root)
    {
        var path = root.Combine("moments.dbrx");
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE moments (id INTEGER PRIMARY KEY, stamp TIMESTAMP_NS, span INTERVAL, micros TIMESTAMP, day DATE)", token);
            _ = await file.ExecuteSqlAsync(
                "INSERT INTO moments VALUES "
                + "(1, '1969-12-31 23:59:59.999999999', '-2 months 3 days -4 microseconds', '1969-12-31 23:59:59.999999', '1969-12-31'), "
                + "(2, '2024-02-29 12:34:56.123456789', '1 month -2 days 3 microseconds', '2024-02-29 12:34:56.123456', '2024-02-29'), "
                + "(3, NULL, NULL, NULL, NULL), "
                + "(4, '1969-12-31 23:59:59.999999998', '-2 months 3 days -4 microseconds', '1969-12-31 23:59:59.999998', '1969-12-30'), "
                + "(5, '1970-01-01', '0 days', '1970-01-01', '1970-01-01')",
                token);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await replayed.CheckpointAsync(token);
        }

        return await DatabaseFile.OpenAsync(path, new(), token);
    }

    /// <summary>Checks the selected plan and runs the query in the current mode.</summary>
    /// <param name="file">Recovered file.</param>
    /// <param name="sql">Query.</param>
    /// <param name="plan">Expected plan.</param>
    /// <returns>Result rows.</returns>
    private static async Task<Row[]> RowsAsync(DatabaseFile file, string sql, string plan)
    {
        await Assert.That(await IndexMethodTestHelpers.PlanAsync(file.Current, sql, SqlVectorizedFixture.Vectorized)).IsEqualTo(plan);
        return await file.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Puts observed cells in projection order, because an observed row has no column order.</summary>
    /// <param name="observation">Delivered result.</param>
    /// <returns>Rows with the columns of <see cref="Values"/>.</returns>
    private static Row[] Order(QueryObservation observation)
    {
        var rows = new Row[observation.Rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = observation.Rows[index];
            rows[index] = new Dictionary<string, object?> { ["id"] = row["id"], ["stamp"] = row["stamp"], ["span"] = row["span"], ["micros"] = row["micros"], ["day"] = row["day"] };
        }

        return rows;
    }

    /// <summary>Joins the cells of each row in projection order.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>Exact text.</returns>
    private static string Render(Row[] rows)
    {
        var text = new System.Text.StringBuilder();
        foreach (var row in rows)
        {
            var cell = text.Length == 0 ? string.Empty : "|";
            foreach (var value in row.Values)
            {
                _ = text.Append(cell).Append(Describe(value));
                cell = ":";
            }
        }

        return text.ToString();
    }

    /// <summary>Writes one temporal value without rounding.</summary>
    /// <param name="value">Projected value.</param>
    /// <returns>Exact text.</returns>
    private static string Describe(object? value) => value switch
    {
        null => "null",
        Interval span => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{span.Months},{span.Days},{span.Microseconds}"),
        SqlExtendedTemporal { Unit: SqlTemporalUnit.Nanosecond } stamp => stamp.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        DateTime or DateOnly => SqlTemporalLane.Encode(value).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!,
    };
}
