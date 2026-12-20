// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Wire fixtures for the portable writer.</summary>
public sealed class ParquetWriteTests
{
    /// <summary>Fixture value 4.</summary>
    private const int Fixture4 = 4;

    /// <summary>Fixture value 17.</summary>
    private const int Fixture17 = 17;

    /// <summary>Fixture value 21.</summary>
    private const int Fixture21 = 21;

    /// <summary>Fixture value 10.</summary>
    private const int Fixture10 = 10;

    /// <summary>Fixture value 42.</summary>
    private const int Fixture42 = 42;

    /// <summary>Fixture value 130.</summary>
    private const int Fixture130 = 130;

    /// <summary>Fixture value 1025.</summary>
    private const int Fixture1025 = 1025;

    /// <summary>Checks raw encoder boundaries and distant random sequences.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnappyEncoder()
    {
        var random = new byte[ushort.MaxValue + Fixture1025];
        System.Security.Cryptography.RandomNumberGenerator.Fill(random);
        var distant = new byte[ushort.MaxValue + Fixture1025];
        Convert.FromHexString("01020304").CopyTo(distant, 0);
        Convert.FromHexString("01020304").CopyTo(distant, distant.Length - Fixture4);
        foreach (var bytes in new[] { Array.Empty<byte>(), new byte[] { 1 }, new byte[Fixture1025], random, distant })
        {
            var compressed = ParquetSnappyEncoder.Compress(bytes);
            await Assert.That(ParquetSnappy.Decompress(compressed, bytes.Length)).IsEquivalentTo(bytes);
        }

        await Assert.ThrowsAsync<ArgumentNullException>(static () =>
        {
            _ = ParquetSnappyEncoder.Compress(null!);
            return Task.CompletedTask;
        });
    }

    /// <summary>Checks standardized compression identifiers in the column metadata.</summary>
    /// <param name="compression">Writer mode.</param>
    /// <param name="expected">Expected wire identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetCompression.Brotli, 4)]
    [Arguments(ParquetCompression.Lz4Raw, 7)]
    public async Task CompressionMetadata(ParquetCompression compression, int expected)
    {
        const int trailerBytes = 8;
        const int metadataField = 3;
        await using var output = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, compression, CancellationToken.None);
        var bytes = output.ToArray();
        var trailer = bytes.Length - trailerBytes;
        var offset = trailer - System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(trailer));
        var footer = ParquetCompact.Read(bytes, ref offset);
        var groups = (List<object>)footer[Fixture4];
        var group = (Dictionary<int, object>)groups[0];
        var columns = (List<object>)group[1];
        var column = (Dictionary<int, object>)columns[0];
        var metadata = (Dictionary<int, object>)column[metadataField];
        await Assert.That((int)metadata[Fixture4]).IsEqualTo(expected);
    }

    /// <summary>Reads every selectable page codec through the actual reader.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompressionRoundTrip()
    {
        foreach (var codec in Enum.GetValues<ParquetCompression>())
        {
            await using var output = new MemoryStream();
            await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, codec, CancellationToken.None);
            output.Position = 0;
            var count = 0;
            await foreach (var row in Parquet.ReadAsync(output, CancellationToken.None))
            {
                await Assert.That(row["x"]).IsEqualTo(Fixture42);
                count++;
            }

            await Assert.That(count).IsEqualTo(1);
            await using var large = new MemoryStream();
            await Parquet.WriteAsync(ManyRows(), new Dictionary<string, Type> { ["Int32"] = typeof(int) }, large, codec, CancellationToken.None);
            large.Position = 0;
            var total = 0;
            await foreach (var row in Parquet.ReadAsync(large, CancellationToken.None))
            {
                total++;
            }

            await Assert.That(total).IsEqualTo(Fixture1025);
        }

        await using var invalid = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, invalid, (ParquetCompression)(-1), CancellationToken.None).AsTask());
    }

    /// <summary>Checks the exact single optional integer page bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerWire()
    {
        await using var output = new MemoryStream();
        var count = await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo(1);
        var bytes = output.ToArray();
        await Assert.That(Convert.ToHexString(bytes.AsSpan(0, Fixture4))).IsEqualTo("50415231");
        await Assert.That(Convert.ToHexString(bytes.AsSpan(Fixture4, Fixture17))).IsEqualTo("1500151415142C15021500150615060000");
        await Assert.That(Convert.ToHexString(bytes.AsSpan(Fixture21, Fixture10))).IsEqualTo("0200000003012A000000");
    }

    /// <summary>Checks multiple groups, all primitive types, nulls and large metadata lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Groups()
    {
        var schema = new Dictionary<string, Type>();
        var types = new[] { typeof(bool), typeof(int), typeof(long), typeof(float), typeof(double), typeof(string), typeof(byte[]) };
        foreach (var type in types)
        {
            schema.Add(type.Name, type);
        }

        for (var i = 0; i < Fixture130; i++)
        {
            schema.Add(new string('a', Fixture130) + i, typeof(int));
        }

        await using var output = new MemoryStream();
        var count = await Parquet.WriteAsync(ManyRows(), schema, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo(Fixture1025);
        await Assert.That(Convert.ToHexString(output.ToArray().AsSpan((int)output.Length - Fixture4))).IsEqualTo("50415231");
        await using var empty = new MemoryStream();
        await Assert.That(await Parquet.WriteAsync(Empty(), schema, empty, CancellationToken.None)).IsEqualTo(0);
        await using var asynchronous = new MemoryStream();
        await Assert.That(await Parquet.WriteAsync(AsynchronousRows(false), schema, asynchronous, CancellationToken.None)).IsEqualTo(1);
    }

    /// <summary>Rejects invalid arguments and mismatched values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        await using var output = new MemoryStream();
        await using var readOnly = new MemoryStream([], false);
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.WriteAsync(null!, schema, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.WriteAsync(Rows(), null!, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.WriteAsync(Rows(), schema, null!, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.WriteAsync(Rows(), schema, readOnly, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.WriteAsync(Rows(), new Dictionary<string, Type>(), output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { [string.Empty] = typeof(int) }, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(decimal) }, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = null! }, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(string) }, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.WriteAsync(NullRows(), schema, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.WriteAsync(AsynchronousRows(true), schema, output, CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<NullReferenceException>(() => Parquet.WriteAsync(new NullEnumeratorRows(), schema, output, CancellationToken.None).AsTask());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Parquet.WriteAsync(Rows(), schema, output, cancellation.Token).AsTask());
    }

    /// <summary>Cancels a caller-stream write after the first row group reaches the stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelledStreamWriteLeavesOpenPartialOutput()
    {
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        await using var output = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Parquet.WriteAsync(CancellingRows(cancellation), schema, output, cancellation.Token).AsTask());
        await Assert.That(output.CanWrite).IsTrue();
        await Assert.That(output.CanRead).IsTrue();
        var bytes = output.ToArray();
        await Assert.That(bytes.Length).IsGreaterThan(Fixture4);
        await Assert.That(bytes.AsSpan(0, Fixture4).SequenceEqual("PAR1"u8)).IsTrue();
        await Assert.That(bytes.AsSpan(bytes.Length - Fixture4).SequenceEqual("PAR1"u8)).IsFalse();
        output.Position = 0;
        await Assert.ThrowsAsync<FormatException>(async () =>
        {
            await foreach (var row in Parquet.ReadAsync(output, CancellationToken.None))
            {
                _ = row;
            }
        });
    }

    /// <summary>Produces one complete row group and then cancels the write.</summary>
    /// <param name="cancellation">The source cancelled after the first group.</param>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CancellingRows(CancellationTokenSource cancellation)
    {
        for (var i = 0; i < Fixture1025; i++)
        {
            yield return new Dictionary<string, object?> { ["x"] = i };
        }

        await cancellation.CancelAsync();
        yield return new Dictionary<string, object?> { ["x"] = 0 };
    }

    /// <summary>Produces a single integer row.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["x"] = Fixture42 };
    }

    /// <summary>Produces mixed primitive rows.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ManyRows()
    {
        await Task.CompletedTask;
        for (var i = 0; i < Fixture1025; i++)
        {
            var row = new Dictionary<string, object?>();
            row["Boolean"] = true;
            row["Int32"] = i;
            row["Int64"] = (long)i;
            row["Single"] = 1F;
            row["Double"] = 1D;
            row["String"] = i == 0 ? null : "é";
            row["Byte[]"] = new[] { (byte)i };
            yield return row;
        }
    }

    /// <summary>Produces no rows.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }

    /// <summary>Produces an invalid row.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> NullRows()
    {
        await Task.CompletedTask;
        yield return null!;
    }

    /// <summary>Suspends during movement and disposal.</summary>
    /// <param name="invalid">Whether to produce an invalid row.</param>
    /// <returns>Asynchronous input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> AsynchronousRows(bool invalid)
    {
        try
        {
            await Task.Yield();
            yield return invalid ? null! : new Dictionary<string, object?>();
        }
        finally
        {
            await Task.Yield();
        }
    }

    /// <summary>Exercises defensive disposal when an invalid source returns no enumerator.</summary>
    private sealed class NullEnumeratorRows : IAsyncEnumerable<IReadOnlyDictionary<string, object?>>
    {
        /// <summary>Returns an invalid enumerator.</summary>
        /// <param name="cancellationToken">Cancellation signal.</param>
        /// <returns>A null enumerator.</returns>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken) => null!;
    }
}
