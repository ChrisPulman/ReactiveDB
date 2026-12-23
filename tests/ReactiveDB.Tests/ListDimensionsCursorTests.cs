// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks synthetic dimension cursor positions and reuse after interrupted nested traversal.</summary>
public sealed class ListDimensionsCursorTests
{
    /// <summary>Nested child value.</summary>
    private const int ChildValue = 2;

    /// <summary>Unused suspended parent value.</summary>
    private const int ParentTail = 99;

    /// <summary>Requested position count.</summary>
    private const int PositionCount = 3;

    /// <summary>Depth expanding nested child lists.</summary>
    private const int NestedDepth = 3;

    /// <summary>Fresh list with a leading null.</summary>
    private static readonly object?[] Fresh = [null, 1];

    /// <summary>Synthetic positions advance even with depth zero and always emit null payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CounterMoveZeroConsumesExactCount()
    {
        SqlListCursor cursor = default;
        cursor.ResetPositions(PositionCount);
        for (var position = 0; position < PositionCount; position++)
        {
            await Assert.That(cursor.Move(0, CancellationToken.None, out var value)).IsTrue();
            await Assert.That(value).IsNull();
        }

        await Assert.That(cursor.Move(0, CancellationToken.None, out var exhausted)).IsFalse();
        await Assert.That(exhausted).IsNull();
        cursor.ResetPositions(0);
        await Assert.That(cursor.Move(0, CancellationToken.None, out _)).IsFalse();
    }

    /// <summary>Negative counts are rejected without replacing an already initialized traversal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativePositionCountIsRejected()
    {
        SqlListCursor cursor = default;
        cursor.ResetPositions(1);
        await Assert.That(() => cursor.ResetPositions(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(cursor.Move(0, CancellationToken.None, out _)).IsTrue();
        await Assert.That(cursor.Move(0, CancellationToken.None, out _)).IsFalse();
    }

    /// <summary>A canceled position move does not consume a position and the cursor can be reset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CounterCancellationDoesNotAdvance()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        SqlListCursor cursor = default;
        cursor.ResetPositions(1);
        await Assert.That(() => cursor.Move(0, cancellation.Token, out _)).Throws<OperationCanceledException>();
        await Assert.That(cursor.Move(0, CancellationToken.None, out _)).IsTrue();
        await Assert.That(cursor.Move(0, CancellationToken.None, out _)).IsFalse();
    }

    /// <summary>Resetting to positions clears suspended parents and resetting to values clears counter mode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReuseAfterInterruptedNestedTraversalClearsParents()
    {
        SqlListCursor cursor = default;
        cursor.Reset(new object?[] { new object?[] { 1, new object?[] { ChildValue } }, ParentTail });
        await Assert.That(cursor.Move(NestedDepth, CancellationToken.None, out var first)).IsTrue();
        await Assert.That(first).IsEqualTo(1);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => cursor.Move(NestedDepth, cancellation.Token, out _)).Throws<OperationCanceledException>();
        cursor.ResetPositions(1);
        await Assert.That(cursor.Move(0, CancellationToken.None, out var synthetic)).IsTrue();
        await Assert.That(synthetic).IsNull();
        await Assert.That(cursor.Move(NestedDepth, CancellationToken.None, out _)).IsFalse();
        cursor.Reset(Fresh);
        await Assert.That(cursor.Move(0, CancellationToken.None, out var explicitNull)).IsTrue();
        await Assert.That(explicitNull).IsNull();
        await Assert.That(cursor.Move(0, CancellationToken.None, out var last)).IsTrue();
        await Assert.That(last).IsEqualTo(1);
        await Assert.That(cursor.Move(0, CancellationToken.None, out _)).IsFalse();
        cursor.Reset(null);
        await Assert.That(cursor.Move(NestedDepth, CancellationToken.None, out _)).IsFalse();
    }
}
