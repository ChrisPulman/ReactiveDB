// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies isolation of binary Delta Lake partition values across readers.</summary>
public sealed class DeltaLakeConcurrentBinaryTests
{
    /// <summary>File represented by the fixture.</summary>
    private const string FilePath = "a.parquet";

    /// <summary>Fixture partition column.</summary>
    private const string Partition = "p";

    /// <summary>Encoded binary partition value.</summary>
    private const string Value = "abc";

    /// <summary>Replacement byte used to test isolation.</summary>
    private const byte MutatedByte = 0;

    /// <summary>Concurrent readers receive independent buffers even when one reader mutates its value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPartitionValues_ConcurrentBinaryReaders_ReturnIndependentBuffers()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync("binary", Value);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<object?> ReadAsync()
        {
            await start.Task;
            return snapshot.GetPartitionValues(FilePath)[Partition];
        }

        var reader1 = Task.Run(ReadAsync);
        var reader2 = Task.Run(ReadAsync);

        start.SetResult();
        var values = await Task.WhenAll(reader1, reader2);
        var first = await Assert.That(values[0]).IsTypeOf<byte[]>();
        var second = await Assert.That(values[1]).IsTypeOf<byte[]>();
        var expected = "abc"u8.ToArray();
        await Assert.That(first.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(second.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(ReferenceEquals(first, second)).IsFalse();

        var writer = Task.Run(() => first![0] = MutatedByte);
        var observer = Task.Run(async () =>
        {
            await writer;
            return second.AsSpan().SequenceEqual(expected);
        });
        var observed = await observer;

        await Assert.That(observed).IsTrue();
        var freshValue = snapshot.GetPartitionValues(FilePath)[Partition];
        var fresh = await Assert.That(freshValue).IsTypeOf<byte[]>();
        await Assert.That(fresh.AsSpan().SequenceEqual(expected)).IsTrue();
    }
}
