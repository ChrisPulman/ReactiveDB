// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Verifies leased IPC export validation and framing limits.</summary>
public sealed class ArrowExportArgumentTests
{
    /// <summary>Rejects missing input or pool before enumeration begins.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingArguments()
    {
        var batch = CreateBatch();
        await Assert.That(static () => ArrowIpc.ExportBatchesAsync(null!, 1, int.MaxValue, MemoryPool<byte>.Shared, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowIpc.ExportBatchesAsync(batch, 1, int.MaxValue, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects invalid row and byte limits before enumeration begins.</summary>
    /// <param name="limit">Invalid budget.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task RejectsNonpositiveLimits(int limit)
    {
        var batch = CreateBatch();
        var pool = MemoryPool<byte>.Shared;
        await Assert.That(() => ArrowIpc.ExportBatchesAsync(batch, limit, int.MaxValue, pool, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ArrowIpc.ExportBatchesAsync(batch, 1, limit, pool, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a budget one byte short of a complete standalone IPC stream.</summary>
    /// <param name="rows">Visible row count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task RejectsIncompleteFrame(int rows)
    {
        var batch = CreateBatch().Slice(0, rows);
        await using var reference = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(batch, reference, CancellationToken.None);
        var budget = checked((int)reference.Length - 1);
        var output = ArrowIpc.ExportBatchesAsync(batch, 1, budget, MemoryPool<byte>.Shared, CancellationToken.None);
        await using var enumerator = output.GetAsyncEnumerator();
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Constructs a single integer row for argument and framing checks.</summary>
    /// <returns>Managed input batch.</returns>
    private static ArrowManagedBatch CreateBatch() => new([new("value", false, sizeof(int), true, false)], [[1]], 0, 1);
}
