// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager validation of integer join arguments.</summary>
public sealed class IntegerJoinValidationTests
{
    /// <summary>Rejects a null left stream before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullLeftThrows()
    {
        IAsyncEnumerable<IntegerBatch> left = null!;
        var right = IntegerJoinFixture.Stream();

        await Assert.That(() => left.JoinIntegersAsync(right, IntegerJoinKind.Inner, 1, CancellationToken.None))
            .Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a null right stream before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullRightThrows()
    {
        var left = IntegerJoinFixture.Stream();

        await Assert.That(() => left.JoinIntegersAsync(null!, IntegerJoinKind.Inner, 1, CancellationToken.None))
            .Throws<ArgumentNullException>();
    }

    /// <summary>Rejects join kinds outside both ends of the supported range before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidKindThrows()
    {
        var left = IntegerJoinFixture.Stream();
        var right = IntegerJoinFixture.Stream();
        const IntegerJoinKind belowRange = (IntegerJoinKind)((int)IntegerJoinKind.Inner - 1);
        const IntegerJoinKind aboveRange = (IntegerJoinKind)((int)IntegerJoinKind.Anti + 1);

        await Assert.That(() => left.JoinIntegersAsync(right, belowRange, 1, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => left.JoinIntegersAsync(right, aboveRange, 1, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects nonpositive output batch sizes before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonpositiveBatchSizeThrows()
    {
        var left = IntegerJoinFixture.Stream();
        var right = IntegerJoinFixture.Stream();

        await Assert.That(() => left.JoinIntegersAsync(right, IntegerJoinKind.Inner, 0, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => left.JoinIntegersAsync(right, IntegerJoinKind.Inner, -1, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
    }
}
