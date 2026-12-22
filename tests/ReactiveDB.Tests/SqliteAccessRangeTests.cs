// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inclusive row-id ranges against the reference table scan.</summary>
public sealed partial class SqliteSnapshotTests
{
    /// <summary>A row near the middle of the reference table.</summary>
    private const long RangeMiddle = 35L;

    /// <summary>A row in the second half of the reference table.</summary>
    private const long RangeUpper = 60L;

    /// <summary>First row identifier beyond the fixture.</summary>
    private const long BeyondLastRow = 71L;

    /// <summary>Reads inclusive ranges across signed identifiers and table pages.</summary>
    /// <param name="minimum">Inclusive lower bound.</param>
    /// <param name="maximum">Inclusive upper bound.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(long.MinValue, long.MinValue)]
    [Arguments(long.MinValue, 1L)]
    [Arguments(long.MinValue + 1L, -1L)]
    [Arguments(-1L, 1L)]
    [Arguments(1L, 1L)]
    [Arguments(1L, RangeMiddle)]
    [Arguments(RangeMiddle, RangeUpper)]
    [Arguments(RangeMiddle, LastRowId)]
    [Arguments(LastRowId, LastRowId)]
    [Arguments(BeyondLastRow, long.MaxValue)]
    [Arguments(long.MaxValue, long.MaxValue)]
    [Arguments(long.MinValue, long.MaxValue)]
    public async Task RowRangeMatchesFullScan(long minimum, long maximum)
    {
        await using var stream = new MemoryStream(Fixture(1));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var allRows = await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None));
        await Assert.That(allRows.Count).IsEqualTo(ExpectedRowCount);
        var expected = new List<SqliteRow>();
        foreach (var row in allRows)
        {
            if (row.RowId >= minimum && row.RowId <= maximum)
            {
                expected.Add(row);
            }
        }

        var actual = await Collect(snapshot.ReadRowRangeAsync(SampleName, minimum, maximum, CancellationToken.None));
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        for (var rowIndex = 0; rowIndex < expected.Count; rowIndex++)
        {
            await Assert.That(actual[rowIndex].RowId).IsEqualTo(expected[rowIndex].RowId);
            await Assert.That(actual[rowIndex].Values.Count).IsEqualTo(expected[rowIndex].Values.Count);
            for (var valueIndex = 0; valueIndex < expected[rowIndex].Values.Count; valueIndex++)
            {
                var expectedValue = expected[rowIndex].Values[valueIndex];
                var actualValue = actual[rowIndex].Values[valueIndex];
                if (expectedValue is byte[] bytes)
                {
                    await Assert.That(actualValue is byte[]).IsTrue();
                    await Assert.That(Convert.ToHexString((byte[])actualValue!)).IsEqualTo(Convert.ToHexString(bytes));
                }
                else
                {
                    await Assert.That(actualValue).IsEqualTo(expectedValue);
                }
            }
        }
    }
}
