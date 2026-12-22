// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable Boolean scan lanes and selection reuse.</summary>
public sealed class BooleanScanTests
{
    /// <summary>Last bit in the first validity word.</summary>
    private const int LastFirstWord = 63;

    /// <summary>First bit in the next validity word.</summary>
    private const int FirstSecondWord = 64;

    /// <summary>Null lane in the second validity word.</summary>
    private const int NullLane = 65;

    /// <summary>Last row of the small selection and subsequent batch.</summary>
    private const int LastRow = 2;

    /// <summary>Checks zero/one lanes, ordered keys and selected validity across words and scan reuse.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BooleanLanesAndSelectionSurviveReuse()
    {
        using var scan = new SqlVectorizedScan([(0, SqlVectorizedKind.Boolean), (-1, SqlVectorizedKind.Boolean)]);
        var records = new SqlRecord[NullLane + 1];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = new(index, [null]);
        }

        records[0] = new(0, [false]);
        records[1] = new(1, [true]);
        records[LastFirstWord] = new(LastFirstWord, [true]);
        records[FirstSecondWord] = new(FirstSecondWord, [false]);
        scan.LoadPage(records, 0);
        await Assert.That(scan.Count).IsEqualTo(records.Length);
        await Assert.That(scan.OrderKey(0, 0)).IsEqualTo((true, 0L));
        await Assert.That(scan.OrderKey(0, 1)).IsEqualTo((true, 1L));
        await Assert.That(scan.OrderKey(0, LastFirstWord)).IsEqualTo((true, 1L));
        await Assert.That(scan.OrderKey(0, FirstSecondWord)).IsEqualTo((true, 0L));
        await Assert.That(scan.OrderKey(0, NullLane).Valid).IsFalse();

        int[] selected = [FirstSecondWord, NullLane, 1];
        var batch = new VectorBatch<long>(scan.Integers(0), selected.AsMemory());
        await Assert.That(batch.TryRead(0, out var first) && first == 0L).IsTrue();
        await Assert.That(batch.TryRead(1, out _)).IsFalse();
        await Assert.That(batch.TryRead(LastRow, out var last) && last == 1L).IsTrue();
        var matches = new int[selected.Length];
        var validCount = scan.FilterValidity(0, true, selected.AsMemory(), matches, CancellationToken.None);
        const int validRows = 2;
        await Assert.That(validCount).IsEqualTo(validRows);
        await Assert.That(matches[0]).IsEqualTo(FirstSecondWord);
        await Assert.That(matches[1]).IsEqualTo(1);
        var nullCount = scan.FilterValidity(0, false, selected.AsMemory(), matches, CancellationToken.None);
        await Assert.That(nullCount).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(NullLane);

        scan.Mask(0, 1, selected, CancellationToken.None);
        await Assert.That(scan.OrderKey(1, FirstSecondWord)).IsEqualTo((true, 0L));
        await Assert.That(scan.OrderKey(1, 1)).IsEqualTo((true, 1L));
        await Assert.That(scan.OrderKey(1, NullLane).Valid).IsFalse();
        await Assert.That(scan.OrderKey(1, LastFirstWord).Valid).IsFalse();

        SqlRecord[] next = [new(0, [true]), new(1, [null]), new(LastRow, [false])];
        await using var cursor = next.ToAsyncEnumerable().GetAsyncEnumerator();
        await Assert.That(await scan.FillAsync(cursor, CancellationToken.None)).IsFalse();
        await Assert.That(scan.Count).IsEqualTo(next.Length);
        await Assert.That(scan.OrderKey(0, 0)).IsEqualTo((true, 1L));
        await Assert.That(scan.OrderKey(0, 1).Valid).IsFalse();
        await Assert.That(scan.OrderKey(0, LastRow)).IsEqualTo((true, 0L));
        await Assert.That(scan.OrderKey(1, 1).Valid).IsFalse();
    }
}
