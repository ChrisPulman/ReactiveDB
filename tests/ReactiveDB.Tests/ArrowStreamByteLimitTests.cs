// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cumulative byte limits at Arrow IPC stream framing boundaries.</summary>
public sealed class ArrowStreamByteLimitTests
{
    /// <summary>Width of the integer field in bits.</summary>
    private const int Width = 32;

    /// <summary>Continuation marker followed by a zero metadata length.</summary>
    private static readonly byte[] EndMarker = [.. BitConverter.GetBytes(uint.MaxValue), .. new byte[sizeof(int)]];

    /// <summary>Consumes exactly the available budget with explicit or implicit termination.</summary>
    /// <param name="terminated">Whether the stream includes an end marker.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AcceptsExactBudget(bool terminated)
    {
        var (schema, record) = CreateFrames();
        await using var input = new MemoryStream([.. schema, .. record, .. (terminated ? EndMarker : [])]);
        var limits = new ArrowReadLimits(input.Length, 1, 1);
        var batch = await ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).SingleAsync();
        await Assert.That(batch.Length).IsEqualTo(1);
        await Assert.That(input.Position).IsEqualTo(input.Length);
    }

    /// <summary>Rejects an over-budget prefix, schema, record metadata or record body before yielding the row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsShortFrameBudgets()
    {
        var (schema, record) = CreateFrames();
        var total = schema.Length + record.Length;
        int[] boundaries = [sizeof(int), EndMarker.Length, schema.Length, total - sizeof(long), total];
        foreach (var boundary in boundaries)
        {
            await using var input = new MemoryStream([.. schema, .. record]);
            var limits = new ArrowReadLimits(boundary - 1, 1, 1);
            await using var iterator = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();
            await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
        }
    }

    /// <summary>Charges an explicit end marker after returning the preceding complete record.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsShortEndMarkerBudget()
    {
        var (schema, record) = CreateFrames();
        await using var input = new MemoryStream([.. schema, .. record, .. EndMarker]);
        var limits = new ArrowReadLimits(input.Length - 1, 1, 1);
        await using var iterator = ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Creates a one-row stream with an eight-byte padded body.</summary>
    /// <returns>Schema and record frames without the optional terminator.</returns>
    private static (byte[] Schema, byte[] Record) CreateFrames()
    {
        var schema = ArrowFlatBuilder.SchemaFrame(ArrowFlatBuilder.IntField("value", Width, false));
        var header = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, sizeof(int)]);
        return (schema, ArrowFlatBuilder.BatchFrame(header, new byte[sizeof(long)]));
    }
}
