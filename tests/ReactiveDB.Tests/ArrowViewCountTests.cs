// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks independently encoded binary-view variadic buffer counts.</summary>
public sealed class ArrowViewCountTests
{
    /// <summary>Arrow BinaryView union identifier.</summary>
    private const byte BinaryViewType = 23;

    /// <summary>Record batch variadic count vector slot.</summary>
    private const int VariadicField = 4;

    /// <summary>Physical width of a binary view.</summary>
    private const int ViewWidth = 16;

    /// <summary>Byte position of an inline value.</summary>
    private const int InlinePosition = sizeof(int);

    /// <summary>Inline payload byte.</summary>
    private const byte Payload = 42;

    /// <summary>Missing count entry scenario.</summary>
    private const int TooFewCounts = 0;

    /// <summary>Surplus count entry scenario.</summary>
    private const int TooManyCounts = 1;

    /// <summary>Negative external count scenario.</summary>
    private const int NegativeCount = 2;

    /// <summary>Count exceeding the supported integer range scenario.</summary>
    private const int IntegerOverflow = 3;

    /// <summary>Count overflowing buffer arithmetic scenario.</summary>
    private const int ArithmeticOverflow = 4;

    /// <summary>Requires a count vector for a binary-view column.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task MissingVector_ThrowsFormatException() => RejectAsync(null);

    /// <summary>Requires exactly one nonnegative bounded count per binary-view column.</summary>
    /// <param name="scenario">Malformed count vector case.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(TooFewCounts)]
    [Arguments(TooManyCounts)]
    [Arguments(NegativeCount)]
    [Arguments(IntegerOverflow)]
    [Arguments(ArithmeticOverflow)]
    public Task InvalidVector_ThrowsFormatException(int scenario)
    {
        long[] counts = scenario switch
        {
            TooFewCounts => [],
            TooManyCounts => [0, 0],
            NegativeCount => [-1],
            IntegerOverflow => [(long)int.MaxValue + 1],
            _ => [long.MaxValue],
        };
        return RejectAsync(counts);
    }

    /// <summary>Requires external buffer descriptors to match the declared count.</summary>
    /// <param name="extraDescriptor">Whether an undeclared external buffer is present.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task BufferCountMismatch_ThrowsFormatException(bool extraDescriptor) => RejectAsync([extraDescriptor ? 0 : 1], extraDescriptor);

    /// <summary>Reads an inline value when the explicit external buffer count is zero.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ZeroExternalBuffers_ReadsInlineValue()
    {
        await using var input = new MemoryStream(CreateStream([0], false));
        var rows = await ArrowIpcTests.ReadAllAsync(input, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(Convert.ToHexString((byte[])rows[0]["v"]!)).IsEqualTo("2A");
    }

    /// <summary>Checks that a malformed independently encoded stream is rejected.</summary>
    /// <param name="counts">Count vector, or null to omit it.</param>
    /// <param name="extraDescriptor">Whether to append an external buffer descriptor.</param>
    /// <returns>The assertion task.</returns>
    private static async Task RejectAsync(long[]? counts, bool extraDescriptor = false)
    {
        await using var input = new MemoryStream(CreateStream(counts, extraDescriptor));
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<FormatException>();
    }

    /// <summary>Builds a binary-view batch without invoking the production writer.</summary>
    /// <param name="counts">Count vector, or null to omit it.</param>
    /// <param name="extraDescriptor">Whether to append an external buffer descriptor.</param>
    /// <returns>The IPC stream bytes.</returns>
    private static byte[] CreateStream(long[]? counts, bool extraDescriptor)
    {
        var body = new byte[ViewWidth];
        BinaryPrimitives.WriteInt32LittleEndian(body, 1);
        body[InlinePosition] = Payload;
        long[] buffers = extraDescriptor ? [0, 0, 0, ViewWidth, ViewWidth, 0] : [0, 0, 0, ViewWidth];
        var batch = Batch(1, [1, 0], buffers);
        if (counts is not null)
        {
            batch[VariadicField] = new ReadOnlyMemory<long>(counts);
        }

        return [.. SchemaFrame(Field("v", BinaryViewType, false)), .. BatchFrame(batch, body)];
    }
}
