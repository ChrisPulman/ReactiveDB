// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks integer boundaries when an adaptive join index promotes to object keys.</summary>
public sealed class AdaptiveJoinBoundaryTests
{
    /// <summary>Build row 2.</summary>
    private const int Row2 = 2;

    /// <summary>Build row 3.</summary>
    private const int Row3 = 3;

    /// <summary>Build row 4.</summary>
    private const int Row4 = 4;

    /// <summary>Build row 5.</summary>
    private const int Row5 = 5;

    /// <summary>Build row 6.</summary>
    private const int Row6 = 6;

    /// <summary>Build row 7.</summary>
    private const int Row7 = 7;

    /// <summary>Build row 8.</summary>
    private const int Row8 = 8;

    /// <summary>First integer above the exact consecutive range of a double.</summary>
    private const long FirstLargeKey = 9_007_199_254_740_993;

    /// <summary>A distinct neighboring integer above the exact consecutive range of a double.</summary>
    private const long SecondLargeKey = 9_007_199_254_740_994;

    /// <summary>Adding a decimal promotes existing keys without changing their chains or identities.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AddPromotesBoundaryKeys()
    {
        var index = new AdaptiveJoinIndex(new DecimalComparer());
        index.Add(long.MinValue, CancellationToken.None);
        index.Add(FirstLargeKey, CancellationToken.None);
        index.Add(SecondLargeKey, CancellationToken.None);
        index.Add(long.MaxValue, CancellationToken.None);
        index.Add(FirstLargeKey, CancellationToken.None);
        index.Add((decimal)FirstLargeKey, CancellationToken.None);
        index.Add((decimal)long.MinValue, CancellationToken.None);
        index.Add((decimal)SecondLargeKey, CancellationToken.None);
        index.Add((decimal)long.MaxValue, CancellationToken.None);

        await Assert.That(index.First((decimal)long.MinValue, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(index.Next(0)).IsEqualTo(Row6);
        await Assert.That(index.Next(Row6)).IsEqualTo(-1);
        await Assert.That(index.First((decimal)FirstLargeKey, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(index.Next(1)).IsEqualTo(Row4);
        await Assert.That(index.Next(Row4)).IsEqualTo(Row5);
        await Assert.That(index.Next(Row5)).IsEqualTo(-1);
        await Assert.That(index.First((decimal)SecondLargeKey, CancellationToken.None)).IsEqualTo(Row2);
        await Assert.That(index.Next(Row2)).IsEqualTo(Row7);
        await Assert.That(index.Next(Row7)).IsEqualTo(-1);
        await Assert.That(index.First((decimal)long.MaxValue, CancellationToken.None)).IsEqualTo(Row3);
        await Assert.That(index.Next(Row3)).IsEqualTo(Row8);
        await Assert.That(index.Next(Row8)).IsEqualTo(-1);
        await Assert.That(index.Heads(CancellationToken.None).SequenceEqual([0, 1, Row2, Row3])).IsTrue();
    }

    /// <summary>A decimal lookup also promotes the index without conflating large integer keys.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LookupPromotesBoundaryKeys()
    {
        var index = new AdaptiveJoinIndex(new DecimalComparer());
        index.Add(long.MinValue, CancellationToken.None);
        index.Add(FirstLargeKey, CancellationToken.None);
        index.Add(SecondLargeKey, CancellationToken.None);
        index.Add(long.MaxValue, CancellationToken.None);

        await Assert.That(index.First((decimal)SecondLargeKey, CancellationToken.None)).IsEqualTo(Row2);
        await Assert.That(index.First((decimal)long.MinValue, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(index.First((decimal)FirstLargeKey, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(index.First((decimal)long.MaxValue, CancellationToken.None)).IsEqualTo(Row3);
        await Assert.That(index.First((decimal)SecondLargeKey + 1, CancellationToken.None)).IsEqualTo(-1);

        index.Add((decimal)SecondLargeKey, CancellationToken.None);
        await Assert.That(index.Next(Row2)).IsEqualTo(Row4);
        await Assert.That(index.Next(Row4)).IsEqualTo(-1);
        await Assert.That(index.Heads(CancellationToken.None).SequenceEqual([0, 1, Row2, Row3])).IsTrue();
    }

    /// <summary>Compares the test's integral and decimal keys without binary floating-point rounding.</summary>
    private sealed class DecimalComparer : IEqualityComparer<object>
    {
        /// <inheritdoc/>
        bool IEqualityComparer<object>.Equals(object? x, object? y) =>
            x is not null && y is not null && Convert.ToDecimal(x, CultureInfo.InvariantCulture) == Convert.ToDecimal(y, CultureInfo.InvariantCulture);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        int IEqualityComparer<object>.GetHashCode(object obj) => Convert.ToDecimal(obj, CultureInfo.InvariantCulture).GetHashCode();
    }
}
