// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises concurrent row access against a shared SQLite snapshot.</summary>
public sealed class SqliteAccessConcurrentTests
{
    /// <summary>Name of the rowid table in the reference fixture.</summary>
    private const string TableName = "sample";

    /// <summary>Number of independent readers sharing the snapshot.</summary>
    private const int ReaderCount = 8;

    /// <summary>Number of repeated reads by each reader.</summary>
    private const int Iterations = 4;

    /// <summary>First row identifier of the first reader's range.</summary>
    private const long FirstRowId = 10;

    /// <summary>Difference between the inclusive range endpoints.</summary>
    private const long RangeWidth = 30;

    /// <summary>Physical index of the fixture's integer value.</summary>
    private const int NumberIndex = 2;

    /// <summary>Concurrent point and overlapping range reads preserve every reader's results.</summary>
    /// <returns>The asynchronous test task.</returns>
    [Test]
    public async Task ConcurrentPointAndRangeReadsReturnIndependentRows()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readers = new Task[ReaderCount];
        for (var reader = 0; reader < readers.Length; reader++)
        {
            var first = FirstRowId + reader;
            readers[reader] = Task.Run(async () =>
            {
                await start.Task;
                var last = first + RangeWidth;
                for (var iteration = 0; iteration < Iterations; iteration++)
                {
                    var expectedId = first;
                    await foreach (var row in snapshot.ReadRowRangeAsync(TableName, first, last, CancellationToken.None))
                    {
                        await Assert.That(row.RowId).IsEqualTo(expectedId);
                        await Assert.That(row.Values[1]).IsEqualTo((object)"data");
                        await Assert.That(row.Values[NumberIndex]).IsEqualTo((object)expectedId);

                        // Keep the range cursor alive while seeking on the same snapshot.
                        var point = await snapshot.ReadRowAsync(TableName, last - (expectedId - first), CancellationToken.None);
                        await Assert.That(point).IsNotNull();
                        await Assert.That(point!.RowId).IsEqualTo(last - (expectedId - first));
                        await Assert.That(point.Values[1]).IsEqualTo((object)"data");
                        await Assert.That(point.Values[NumberIndex]).IsEqualTo((object)point.RowId);
                        expectedId++;
                        await Task.Yield();
                    }

                    await Assert.That(expectedId).IsEqualTo(last + 1);
                }
            });
        }

        start.SetResult();
        await Task.WhenAll(readers);
    }
}
