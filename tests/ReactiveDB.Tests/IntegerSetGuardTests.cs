// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks argument validation for integer batch set operations.</summary>
public sealed class IntegerSetGuardTests
{
    /// <summary>Rejects a mask missing the first physical value.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MissingWord() =>
        await Assert.That(static () => new IntegerBatch(new int[1], ReadOnlyMemory<ulong>.Empty, null)).Throws<ArgumentException>();

    /// <summary>Rejects a null left operand before enumeration begins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SetBatchesAsync_NullLeft_ThrowsImmediately()
    {
        IAsyncEnumerable<IntegerBatch> left = null!;
        var right = AsyncEnumerable.Empty<IntegerBatch>();

        await Assert.That(() => left.SetBatchesAsync(right, IntegerSetOperation.Union, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a null right operand before enumeration begins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SetBatchesAsync_NullRight_ThrowsImmediately()
    {
        var left = AsyncEnumerable.Empty<IntegerBatch>();
        IAsyncEnumerable<IntegerBatch> right = null!;

        await Assert.That(() => left.SetBatchesAsync(right, IntegerSetOperation.Union, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects undefined set operations before enumeration begins.</summary>
    /// <param name="operation">An undefined operation value.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(int.MaxValue)]
    public async Task SetBatchesAsync_InvalidOperation_ThrowsImmediately(int operation)
    {
        var left = AsyncEnumerable.Empty<IntegerBatch>();
        var right = AsyncEnumerable.Empty<IntegerBatch>();

        await Assert.That(() => left.SetBatchesAsync(right, (IntegerSetOperation)operation, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }
}
