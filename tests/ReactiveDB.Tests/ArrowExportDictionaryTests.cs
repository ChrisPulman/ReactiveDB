// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Checks standalone IPC exports from dictionary-encoded input.</summary>
public sealed class ArrowExportDictionaryTests
{
    /// <summary>First logical value.</summary>
    private const byte First = 11;

    /// <summary>Repeated logical value.</summary>
    private const byte Second = 22;

    /// <summary>Each lease resolves indices without relying on earlier dictionary messages.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExportsIndependentLogicalValues()
    {
        const int rows = 2;
        const int budget = 4096;
        await using var input = CreateInput();
        var source = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        var values = new List<object?>();
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(source, rows, budget, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                await using var stream = new MemoryStream(lease.Memory.ToArray());
                var batch = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
                await Assert.That(batch.Fields[0].DictionaryId).IsNull();
                await Assert.That(batch.Length).IsEqualTo(rows);
                values.Add(batch.GetValue(0, 0));
                values.Add(batch.GetValue(1, 0));
            }
        }

        await Assert.That(values.SequenceEqual([(int)Second, null, (int)Second, (int)First])).IsTrue();
    }

    /// <summary>Builds a nullable Int32 dictionary column with signed byte indices.</summary>
    /// <returns>A framed stream with one dictionary and one record batch.</returns>
    private static MemoryStream CreateInput()
    {
        const int dictionarySlot = 4;
        const int bits = 32;
        const int alignment = 8;
        const int indexBits = 8;
        const long id = 1;
        const int count = 2;
        const int rows = 4;
        const byte dictionaryType = 2;
        const byte validity = 0b1101;
        var field = ArrowFlatBuilder.IntField("v", bits, true);
        field[dictionarySlot] = new SortedDictionary<int, object> { [0] = id, [1] = new SortedDictionary<int, object> { [0] = indexBits, [1] = true } };
        byte[] body = [First, 0, 0, 0, Second, 0, 0, 0];
        var dictionary = ArrowFlatBuilder.Batch(count, [count, 0], [0, 0, 0, body.Length]);
        var header = new SortedDictionary<int, object> { [0] = id, [1] = dictionary };
        var indices = ArrowFlatBuilder.Batch(rows, [rows, 1], [0, 1, alignment, rows]);
        return new([
            .. ArrowFlatBuilder.SchemaFrame(field),
            .. ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(dictionaryType, header, body.Length), body),
            .. ArrowFlatBuilder.BatchFrame(indices, [validity, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0, 0]),
        ]);
    }
}
