// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation raised by a borrowed column while ordering is underway.</summary>
public sealed class VectorOrderingCancellationTests
{
    /// <summary>Checks that cancellation during decoding escapes directly and does not publish output.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DuringScan()
    {
        using var source = new CancellationTokenSource();
        using var memory = new CancelingMemory(source);
        var batch = new VectorBatch<long>(VectorColumns.Flat<long>(memory.Memory, null), null);
        int[] destination = [-1, -1];
        await Assert.That(() => VectorOrdering.Sort(batch, false, false, destination, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(Array.TrueForAll(destination, static index => index == -1)).IsTrue();
    }

    /// <summary>Cancels on decoding instead of relying on timing or a large allocation.</summary>
    /// <param name="source">Cancellation source.</param>
    private sealed class CancelingMemory(CancellationTokenSource source) : MemoryManager<long>
    {
        /// <summary>Two borrowed values.</summary>
        private readonly long[] _values = [1, 0];

        /// <summary>Gets column memory without triggering decoding.</summary>
        public override Memory<long> Memory => CreateMemory(_values.Length);

        /// <summary>Cancels when the first value is decoded.</summary>
        /// <returns>The borrowed values.</returns>
        public override Span<long> GetSpan()
        {
            source.Cancel();
            return _values;
        }

        /// <summary>Pinning is not needed by ordering.</summary>
        /// <param name="elementIndex">Requested position.</param>
        /// <returns>No handle is produced.</returns>
        /// <exception cref="NotSupportedException">The borrowed managed memory is not pinnable.</exception>
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        /// <summary>There are no pinned resources.</summary>
        public override void Unpin()
        {
        }

        /// <summary>The test owns the underlying managed values.</summary>
        /// <param name="disposing">Whether to release managed resources.</param>
        protected override void Dispose(bool disposing)
        {
        }
    }
}
