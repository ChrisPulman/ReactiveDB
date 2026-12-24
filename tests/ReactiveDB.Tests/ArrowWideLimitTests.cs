// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks bounded and cancellable reads of wide binary batches.</summary>
public sealed class ArrowWideLimitTests
{
    /// <summary>Number of rows and logical cells, including the null cell.</summary>
    private const int Rows = 3;

    /// <summary>Arrow fixed-size binary type identifier.</summary>
    private const byte FixedBinary = 15;

    /// <summary>Width of each binary slot in bytes.</summary>
    private const int Width = 2;

    /// <summary>Index of the final row.</summary>
    private const int LastRow = 2;

    /// <summary>Physical bytes for the three slots.</summary>
    private static readonly byte[] Data = [1, 2, 3, 4, 5, 6];

    /// <summary>Byte boundaries for the variable-width representation.</summary>
    private static readonly long[] Offsets = [0, 2, 4, 6];

    /// <summary>Bitmap with the first and last rows valid.</summary>
    private static readonly byte[] Validity = [5];

    /// <summary>First visible binary value.</summary>
    private static readonly byte[] FirstValue = [1, 2];

    /// <summary>Final visible binary value.</summary>
    private static readonly byte[] LastValue = [5, 6];

    /// <summary>Accepts exactly the framed byte, row and cell budgets and preserves values and nulls.</summary>
    /// <param name="kind">Arrow binary type identifier.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)19)]
    [Arguments((byte)15)]
    public async Task AcceptsExactBudgets(byte kind)
    {
        var encoded = CreateStream(kind);
        await using var input = new MemoryStream(encoded);
        var limits = new ArrowReadLimits(encoded.Length, Rows, Rows);
        var batch = await ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).SingleAsync();

        await Assert.That(batch.Length).IsEqualTo(Rows);
        await Assert.That(batch.GetName(0)).IsEqualTo("v");
        await Assert.That(((byte[])batch.GetValue(0, 0)!).AsSpan().SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(batch.GetValue(1, 0)).IsNull();
        await Assert.That(((byte[])batch.GetValue(LastRow, 0)!).AsSpan().SequenceEqual(LastValue)).IsTrue();
        await Assert.That(input.Position).IsEqualTo(input.Length);
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>A one-byte shortfall rejects the record before exposing a batch.</summary>
    /// <param name="kind">Arrow binary type identifier.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)19)]
    [Arguments((byte)15)]
    public async Task RejectsShortByteBudget(byte kind)
    {
        var encoded = CreateStream(kind);
        await using var input = new MemoryStream(encoded);
        var limits = new ArrowReadLimits(encoded.Length - 1, Rows, Rows);
        await using var iterator = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>A one-unit row or cell shortfall rejects the entire batch, including its null cell.</summary>
    /// <param name="kind">Arrow binary type identifier.</param>
    /// <param name="rows">Maximum record rows.</param>
    /// <param name="cells">Maximum logical cells.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)19, Rows - 1, Rows)]
    [Arguments((byte)19, Rows, Rows - 1)]
    [Arguments((byte)15, Rows - 1, Rows)]
    [Arguments((byte)15, Rows, Rows - 1)]
    public async Task RejectsShortRowOrCellBudget(byte kind, int rows, int cells)
    {
        var encoded = CreateStream(kind);
        await using var input = new MemoryStream(encoded);
        var limits = new ArrowReadLimits(encoded.Length, rows, cells);
        await using var iterator = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Cancellation after a batch is delivered stops the next read and leaves the input open.</summary>
    /// <param name="kind">Arrow binary type identifier.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)19)]
    [Arguments((byte)15)]
    public async Task CancelsBetweenBatchReads(byte kind)
    {
        var encoded = CreateStream(kind);
        await using var input = new MemoryStream(encoded);
        using var cancellation = new CancellationTokenSource();
        var limits = new ArrowReadLimits(encoded.Length, Rows, Rows);
        await using var iterator = ArrowIpc.ReadBatchesAsync(input, limits, cancellation.Token).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Creates three two-byte slots, with the middle slot null.</summary>
    /// <param name="kind">Arrow binary type identifier.</param>
    /// <returns>Encoded stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] CreateStream(byte kind) => ArrowWideFixture.Stream(
        kind,
        Rows,
        Data,
        offsets: Offsets,
        width: kind == FixedBinary ? Width : null,
        validity: Validity,
        nullCount: 1);
}
