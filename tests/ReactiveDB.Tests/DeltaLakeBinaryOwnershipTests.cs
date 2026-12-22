// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies ownership of mutable binary partition values.</summary>
public sealed class DeltaLakeBinaryOwnershipTests
{
    /// <summary>Delta binary schema type.</summary>
    private const string BinaryType = "binary";

    /// <summary>Physical value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Number of physical rows.</summary>
    private const int RowCount = 2;

    /// <summary>Partition column name.</summary>
    private const string Partition = "p";

    /// <summary>Fixture file path.</summary>
    private const string Path = "a.parquet";

    /// <summary>Original first binary byte.</summary>
    private const byte FirstByte = 65;

    /// <summary>Original second binary byte.</summary>
    private const byte SecondByte = 66;

    /// <summary>Caller replacement byte.</summary>
    private const byte ChangedByte = 99;

    /// <summary>Returned maps own their binary values independently of the snapshot.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task GetPartitionValues_DetachesBinaryValue()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(BinaryType, "AB");
        var first = (byte[])snapshot.GetPartitionValues(Path)[Partition]!;
        first[0] = ChangedByte;
        var second = (byte[])snapshot.GetPartitionValues(Path)[Partition]!;
        await Assert.That(second[0]).IsEqualTo(FirstByte);
        await Assert.That(second[1]).IsEqualTo(SecondByte);
    }

    /// <summary>Predicate mutations cannot change restored rows or retained snapshot values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PredicateMutation_DoesNotLeak()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(BinaryType, "AB");
        var data = await CreateFileAsync();
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(data, false));
        }
        var rows = await snapshot.ReadPartitionsAsync(
            Resolve,
            static values =>
            {
                ((byte[])values[Partition]!)[0] = ChangedByte;
                return true;
            },
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(((byte[])rows[0][Partition]!)[0]).IsEqualTo(FirstByte);
        await Assert.That(((byte[])snapshot.GetPartitionValues(Path)[Partition]!)[0]).IsEqualTo(FirstByte);
    }

    /// <summary>Mutation before advancing the enumerator cannot affect the next row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FirstRowMutation_DoesNotAffectNextRow()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(BinaryType, "AB");
        var data = await CreateFileAsync();
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(data, false));
        }
        await using var enumerator = snapshot.ReadAsync(Resolve, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        ((byte[])enumerator.Current[Partition]!)[0] = ChangedByte;
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(((byte[])enumerator.Current[Partition]!)[0]).IsEqualTo(FirstByte);
        await Assert.That(((byte[])enumerator.Current[Partition]!)[1]).IsEqualTo(SecondByte);
        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Writes two physical rows with the partition column omitted.</summary>
    /// <returns>The encoded Parquet file.</returns>
    private static async Task<byte[]> CreateFileAsync()
    {
        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [ValueColumn] = 1 },
            new Dictionary<string, object?> { [ValueColumn] = RowCount },
        ];
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { [ValueColumn] = typeof(int) }, stream, CancellationToken.None);
        return stream.ToArray();
    }
}
