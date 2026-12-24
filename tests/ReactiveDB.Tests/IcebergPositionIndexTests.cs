// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks the bounded position delete index.</summary>
public class IcebergPositionIndexTests
{
    /// <summary>Checks that paths use ordinal comparison and misses remain absent.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task FindsOnlyExactPaths()
    {
        var index = new IcebergPositionIndex();
        index.Add("file", 0, 1);
        index.Add("FILE", 0, 0);
        await Assert.That(index.Find("file")![0]).IsEqualTo(1L);
        await Assert.That(index.Find("FILE")![0]).IsEqualTo(0L);
        await Assert.That(index.Find("missing")).IsNull();
    }

    /// <summary>Checks duplicate updates at capacity and preserves the highest sequence.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RetainsHighestSequenceAtCapacity()
    {
        var index = new IcebergPositionIndex(1);
        index.Add("file", 0, 1);
        index.Add("file", 0, long.MaxValue);
        index.Add("file", 0, 0);
        index.Add("file", 0, long.MaxValue);
        await Assert.That(index.Find("file")![0]).IsEqualTo(long.MaxValue);
        await Assert.That(index.Find("file")!.Count).IsEqualTo(1);
    }

    /// <summary>Checks that capacity applies across files without mutating rejected entries.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsDistinctPositionsBeforeExceedingCapacity()
    {
        var index = new IcebergPositionIndex(1);
        index.Add("file", 0, 1);
        await Assert.That(() => index.Add("file", 1, 1)).Throws<InvalidDataException>();
        await Assert.That(() => index.Add("other", 0, 1)).Throws<InvalidDataException>();
        await Assert.That(index.Find("file")!.Count).IsEqualTo(1);
        await Assert.That(index.Find("other")).IsNull();
    }
}
