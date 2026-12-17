// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks interpolation and edge extrapolation.</summary>
public sealed class FillTests
{
    /// <summary>Fills missing samples independently of window frame bounds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Interpolates()
    {
        const int ten = 10;
        const int twenty = 20;
        const int thirty = 30;
        const int forty = 40;
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v) OVER (ORDER BY x ROWS CURRENT ROW) FROM (VALUES (0,NULL),(1,10),(2,NULL),(3,30),(4,NULL)) t(x,v) ORDER BY x",
            [[0], [ten], [twenty], [thirty], [forty]]);
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v ORDER BY x DESC) OVER () FROM (VALUES (1,10),(2,NULL),(3,30)) t(x,v) ORDER BY x",
            [[ten], [twenty], [thirty]]);
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v) OVER (ORDER BY x) FROM (VALUES (1,NULL),(2,20),(3,NULL)) t(x,v) ORDER BY x",
            [[null], [twenty], [null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v) OVER (ORDER BY x) FROM (VALUES (NULL,NULL),(1,NULL),(2,NULL)) t(x,v)",
            [[null], [null], [null]]);
    }

    /// <summary>Preserves large coordinate differences and temporal spacing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Coordinates()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v) OVER (ORDER BY x) FROM (VALUES (9007199254740992,0),(9007199254740993,NULL),(9007199254740994,2)) t(x,v) ORDER BY x",
            [[0], [1], [two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v) OVER (ORDER BY x) FROM (VALUES (DATE '2020-01-01',0),(DATE '2020-01-02',NULL),(DATE '2020-01-03',2)) t(x,v) ORDER BY x",
            [[0], [1], [two]]);
    }

    /// <summary>Uses temporal coordinates without losing sub-day differences.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporalCoordinates()
    {
        const int two = 2;
        var date = DateTime.UnixEpoch;
        object[][] coordinates =
        [
            [date, date.AddTicks(1), date.AddTicks(two)],
            [DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddTicks(1), DateTimeOffset.UnixEpoch.AddTicks(two)],
            [DateOnly.MinValue, DateOnly.MinValue.AddDays(1), DateOnly.MinValue.AddDays(two)],
        ];
        foreach (var axis in coordinates)
        {
            List<(object X, object? Y)> rows = [(axis[0], 0L), (axis[1], null), (axis[two], (long)two)];
            var frame = new SqlWindowCall<(object X, object? Y)>.Frame(rows, [0, 1, two], 0, rows.Count, 1, two, 1, 1, 0, rows.Count, default);
            var result = new SqlFillIndex<(object X, object? Y)>(static row => row.Y, static row => row.X, CancellationToken.None).Evaluate(frame);
            await Assert.That(result).IsEqualTo(1L);
        }
    }

    /// <summary>Caches expression evaluation once per partition and resets for the next partition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CachesPartitionInputs()
    {
        const int two = 2;
        const int three = 3;
        const int four = 4;
        const int five = 5;
        const int six = 6;
        List<(int X, object? Y)> rows = [(0, 0), (1, null), (two, two), (0, 0), (1, null), (two, two)];
        var reads = 0;
        var keys = 0;
        var index = new SqlFillIndex<(int X, object? Y)>(
            row =>
            {
                reads++;
                return row.Y;
            },
            row =>
            {
                keys++;
                return row.X;
            },
            CancellationToken.None);
        var first = new SqlWindowCall<(int X, object? Y)>.Frame(rows, [0, 1, two, three, four, five], 0, three, 1, two, 1, 1, 0, three, default);
        await Assert.That(index.Evaluate(first)).IsEqualTo(1);
        await Assert.That(index.Evaluate(first)).IsEqualTo(1);
        await Assert.That(reads).IsEqualTo(three);
        await Assert.That(keys).IsEqualTo(three);
        var second = first with { Start = three, End = six, Position = four };
        await Assert.That(index.Evaluate(second)).IsEqualTo(1);
        await Assert.That(reads).IsEqualTo(six);
        await Assert.That(keys).IsEqualTo(six);
    }

    /// <summary>Rejects ambiguous ordering and invalid arity.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT fill(i) OVER () FROM range(2) t(i)")]
    [Arguments("SELECT fill(i) OVER (ORDER BY i, i) FROM range(2) t(i)")]
    [Arguments("SELECT fill(i,i) OVER (ORDER BY i) FROM range(2) t(i)")]
    public async Task RejectsInvalid(string sql) =>
        await Assert.ThrowsAsync<FormatException>(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());
}
