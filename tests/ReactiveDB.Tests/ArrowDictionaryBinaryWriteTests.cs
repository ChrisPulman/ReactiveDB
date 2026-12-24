// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binary dictionary writing and ownership of mutable values.</summary>
public sealed class ArrowDictionaryBinaryWriteTests
{
    /// <summary>Selected binary column.</summary>
    private const string Column = "data";

    /// <summary>Maximum distinct values in the dictionary.</summary>
    private const int MaxEntries = 2;

    /// <summary>First value used by the mutable producer.</summary>
    private const byte First = 11;

    /// <summary>Second value used by the mutable producer.</summary>
    private const byte Second = 22;

    /// <summary>Rows in the repeated-content fixture.</summary>
    private const int RepeatedRows = 4;

    /// <summary>Row containing the second distinct value.</summary>
    private const int SecondValueRow = 2;

    /// <summary>Row containing null.</summary>
    private const int NullRow = 3;

    /// <summary>Rows yielded by the mutable producer.</summary>
    private const int MutableRows = 3;

    /// <summary>Expected repeated binary content.</summary>
    private static readonly byte[] RepeatedValue = [First, Second];

    /// <summary>Expected first one-byte content.</summary>
    private static readonly byte[] FirstValue = [First];

    /// <summary>Expected second one-byte content.</summary>
    private static readonly byte[] SecondValue = [Second];

    /// <summary>Equal content shares an entry, null remains null, and decoded arrays have independent ownership.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DeduplicatesContentAndReturnsIndependentArrays()
    {
        IReadOnlyDictionary<string, object?>[] input =
        [
            Row([First, Second]),
            Row([First, Second]),
            Row([Second]),
            Row(null),
        ];
        Dictionary<string, Type> schema = new() { [Column] = typeof(byte[]) };
        await using var stream = new MemoryStream();
        var written = await ArrowIpc.WriteDictionaryStreamAsync(
            input.ToAsyncEnumerable(),
            schema,
            new([Column], MaxEntries),
            stream,
            CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)RepeatedRows);
        stream.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.Fields[0].DictionaryId).IsNotNull();
        stream.Position = 0;
        var rows = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RepeatedRows);
        var first = (byte[])rows[0][Column]!;
        var duplicate = (byte[])rows[1][Column]!;
        await Assert.That(first.SequenceEqual(RepeatedValue)).IsTrue();
        await Assert.That(duplicate.SequenceEqual(RepeatedValue)).IsTrue();
        await Assert.That(ReferenceEquals(first, duplicate)).IsFalse();
        first[0] = 0;
        await Assert.That(duplicate[0]).IsEqualTo(First);
        await Assert.That(((byte[])rows[SecondValueRow][Column]!).SequenceEqual(SecondValue)).IsTrue();
        await Assert.That(rows[NullRow][Column]).IsNull();
    }

    /// <summary>Snapshots a reused producer buffer before its next asynchronous mutation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SnapshotsReusedInputBuffer()
    {
        Dictionary<string, Type> schema = new() { [Column] = typeof(byte[]) };
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteDictionaryStreamAsync(
            ReusedBuffer(),
            schema,
            new([Column], MaxEntries),
            stream,
            CancellationToken.None);
        stream.Position = 0;
        var rows = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(MutableRows);
        await Assert.That(((byte[])rows[0][Column]!).SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(((byte[])rows[1][Column]!).SequenceEqual(SecondValue)).IsTrue();
        await Assert.That(((byte[])rows[SecondValueRow][Column]!).SequenceEqual(FirstValue)).IsTrue();
    }

    /// <summary>Creates one binary row.</summary>
    /// <param name="value">Binary value or null.</param>
    /// <returns>A row for the selected column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(byte[]? value) => new() { [Column] = value };

    /// <summary>Mutates and reuses the same byte array between asynchronous yields.</summary>
    /// <returns>Rows sharing the producer buffer.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReusedBuffer()
    {
        byte[] bytes = [First];
        yield return Row(bytes);
        await Task.Yield();
        bytes[0] = Second;
        yield return Row(bytes);
        await Task.Yield();
        bytes[0] = First;
        yield return Row(bytes);
    }
}
