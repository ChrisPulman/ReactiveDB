// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ensures decoded batch views preserve row ranges, binary ownership and nulls.</summary>
public sealed class ArrowManagedBatchTests
{
    /// <summary>Exercises retained views after the original stream is disposed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const int pair = 2;
        const int count = 3;
        const string label = "label";
        const string data = "data";
        var schema = new Dictionary<string, Type> { [label] = typeof(string), [data] = typeof(byte[]) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [label] = "α", [data] = Array.Empty<byte>() },
            new Dictionary<string, object?> { [label] = null, [data] = null },
            new Dictionary<string, object?> { [label] = "温度", [data] = new byte[] { 1, 0 } },
        ];
        ArrowManagedBatch batch;
        await using (var output = new MemoryStream())
        {
            _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
            output.Position = 0;
            batch = await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
            await Assert.That(output.CanRead).IsTrue();
        }

        await Assert.That(batch.ColumnCount).IsEqualTo(pair);
        await Assert.That(batch.Length).IsEqualTo(count);
        await Assert.That(batch.GetName(0)).IsEqualTo(label);
        var lastTwo = batch.Slice(1, pair);
        await Assert.That(lastTwo.GetValue(0, 0)).IsNull();
        await Assert.That(lastTwo.GetValue(0, 1)).IsNull();
        var last = lastTwo.Slice(1, 1);
        await Assert.That(last.GetValue(0, 0)).IsEqualTo("温度");
        var copy = (byte[])last.GetValue(0, 1)!;
        copy[0] = 0;
        await Assert.That(((byte[])batch.GetValue(pair, 1)!)[0]).IsEqualTo((byte)1);
        await Assert.That(last.Slice(1, 0).Length).IsEqualTo(0);
        await Assert.That(() => last.GetName(pair)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => last.GetValue(1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => last.GetValue(0, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => last.Slice(-1, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => last.Slice(1, int.MaxValue)).Throws<ArgumentOutOfRangeException>();
    }
}
