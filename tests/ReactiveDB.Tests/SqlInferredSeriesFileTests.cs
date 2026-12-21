// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inferred temporal series against recovered table columns.</summary>
public sealed class SqlInferredSeriesFileTests
{
    /// <summary>Year of the sample dates.</summary>
    private const int Year = 2024;

    /// <summary>Number of generated rows.</summary>
    private const int RowCount = 4;

    /// <summary>Second parent identifier, month and step magnitude.</summary>
    private const int Two = 2;

    /// <summary>Third day of a month.</summary>
    private const int ThirdDay = 3;

    /// <summary>Fifth day of a month.</summary>
    private const int FifthDay = 5;

    /// <summary>Checks lateral range projections after checkpoint and reopening.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DateRangeFromRecoveredColumns()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "series.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE bounds (n INTEGER, a DATE, b DATE, s INTERVAL)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync(
                    "INSERT INTO bounds VALUES (1, DATE '2024-01-01', DATE '2024-01-03', INTERVAL '1 day'), (2, DATE '2024-02-05', DATE '2024-02-01', INTERVAL '-2 days')",
                    CancellationToken.None);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var rows = await restored.Current.QuerySql(
                "SELECT t.n,t.a,t.b,t.s,g.i,g.p FROM bounds t CROSS JOIN LATERAL range(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ORDER BY t.n,g.p",
                CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RowCount);
            var expected = new[]
            {
                (Id: 1, Start: new DateOnly(Year, 1, 1), End: new DateOnly(Year, 1, ThirdDay), Step: new Interval(0, 1, 0),
                    Value: new DateTime(Year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
                    Ordinal: 1L),
                (Id: 1, Start: new DateOnly(Year, 1, 1), End: new DateOnly(Year, 1, ThirdDay), Step: new Interval(0, 1, 0),
                    Value: new DateTime(Year, 1, Two, 0, 0, 0, DateTimeKind.Unspecified),
                    Ordinal: (long)Two),
                (Id: Two, Start: new DateOnly(Year, Two, FifthDay), End: new DateOnly(Year, Two, 1), Step: new Interval(0, -Two, 0),
                    Value: new DateTime(Year, Two, FifthDay, 0, 0, 0, DateTimeKind.Unspecified),
                    Ordinal: 1L),
                (Id: Two, Start: new DateOnly(Year, Two, FifthDay), End: new DateOnly(Year, Two, 1), Step: new Interval(0, -Two, 0),
                    Value: new DateTime(Year, Two, ThirdDay, 0, 0, 0, DateTimeKind.Unspecified),
                    Ordinal: (long)Two),
            };
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(rows[index]["n"]).IsEqualTo(expected[index].Id);
                await Assert.That(rows[index]["a"]).IsEqualTo(expected[index].Start);
                await Assert.That(rows[index]["b"]).IsEqualTo(expected[index].End);
                await Assert.That(rows[index]["s"]).IsEqualTo(expected[index].Step);
                await Assert.That(rows[index]["i"]).IsEqualTo(expected[index].Value);
                await Assert.That(rows[index]["p"]).IsEqualTo(expected[index].Ordinal);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
