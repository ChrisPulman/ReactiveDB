// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks combined enumeration and method tokens on batch and row paths.</summary>
public sealed class IntegerSetTokenTests
{
    /// <summary>Completes each stream while both independent tokens remain live.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LinkedTokensComplete()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var batches = new[] { IntegerSetData.Batch(1) }.ToAsyncEnumerable();
        var count = 0;
        await foreach (var batch in batches.SetBatchesAsync(batches, IntegerSetOperation.IntersectAll, first.Token).WithCancellation(second.Token))
        {
            count += batch.Count;
        }

        await Assert.That(count).IsEqualTo(1);
        var values = AsyncEnumerable.Range(1, 1);
        await foreach (var value in values.IntersectAll(values, null, first.Token).WithCancellation(second.Token))
        {
            await Assert.That(value).IsEqualTo(1);
        }
    }
}
