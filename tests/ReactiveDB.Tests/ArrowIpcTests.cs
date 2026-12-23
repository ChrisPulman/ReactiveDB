// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads Arrow IPC streams written by the independent Apache Arrow C# implementation.</summary>
public sealed class ArrowIpcTests
{
    /// <summary>Rows in the first independent batch.</summary>
    private const int FirstRows = 3;

    /// <summary>Rows in the third independent batch.</summary>
    private const int WideRows = 11;

    /// <summary>Fractional offset of the generated required double values.</summary>
    private const double Half64 = 0.5;

    /// <summary>Byte count of the end-of-stream marker.</summary>
    private const int EndMarkerBytes = 8;

    /// <summary>Independent multi-batch primitive stream fixture.</summary>
    private const string Primitives = "primitives.arrows";

    /// <summary>Field names in schema order.</summary>
    private static readonly string[] Names = ["i32", "u64", "i8", "i16", "i64", "u8", "u16", "u32", "flag", "text"];

    /// <summary>Reads every value, null, type and batch boundary of the independent fixture.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsIndependentStream()
    {
        await using var stream = new MemoryStream(await ReadFixtureAsync(Primitives));
        var rows = await ReadAllAsync(stream, CancellationToken.None);
        await AssertExpectedAsync(rows);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads sequentially from a non-seekable stream that returns one byte per read.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsNonSeekableTrickle()
    {
        await using var stream = new TrickleStream(await ReadFixtureAsync(Primitives));
        await AssertExpectedAsync(await ReadAllAsync(stream, CancellationToken.None));
    }

    /// <summary>Accepts a clean end after a complete message without the end-of-stream marker.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task AcceptsMissingEndMarker()
    {
        var bytes = await ReadFixtureAsync(Primitives);
        await using var stream = new MemoryStream(bytes, 0, bytes.Length - EndMarkerBytes);
        await AssertExpectedAsync(await ReadAllAsync(stream, CancellationToken.None));
    }

    /// <summary>Reads HALF, SINGLE and DOUBLE values bit for bit, including signed zero, extremes, NaN payloads, infinities and nulls.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsIndependentFloatingPoint()
    {
        ushort[] halves = [0x8000, 0x0000, 0x7BFF, 0xFBFF, 0x0001, 0x7E01, 0x7C00, 0xFC00];
        uint[] singles = [0x8000_0000, 0, 0x7F7F_FFFF, 0xFF7F_FFFF, 1, 0x7FC0_0001, 0x7F80_0000, 0xFF80_0000];
        ulong[] doubles = [0x8000_0000_0000_0000, 0, 0x7FEF_FFFF_FFFF_FFFF, 0xFFEF_FFFF_FFFF_FFFF, 1, 0x7FF8_0000_0000_0001, 0x7FF0_0000_0000_0000, 0xFFF0_0000_0000_0000];
        await using var stream = new MemoryStream(await ReadFixtureAsync("floats.arrows"));
        var rows = await ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(halves.Length + 1);
        for (var row = 0; row < halves.Length; row++)
        {
            await Assert.That(BitConverter.HalfToUInt16Bits((Half)rows[row]["f16"]!)).IsEqualTo(halves[row]);
            await Assert.That(BitConverter.SingleToUInt32Bits((float)rows[row]["f32"]!)).IsEqualTo(singles[row]);
            await Assert.That(BitConverter.DoubleToUInt64Bits((double)rows[row]["f64"]!)).IsEqualTo(doubles[row]);
            await Assert.That(rows[row]["required"]).IsEqualTo(row + Half64);
        }

        var last = rows[halves.Length];
        await Assert.That(last["f16"]).IsNull();
        await Assert.That(last["f32"]).IsNull();
        await Assert.That(last["f64"]).IsNull();
        await Assert.That(last["required"]).IsEqualTo(halves.Length + Half64);
    }

    /// <summary>Reads a schema followed directly by the end-of-stream marker.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsSchemaOnlyStream()
    {
        await using var stream = new MemoryStream(await ReadFixtureAsync("schema-only.arrows"));
        await Assert.That((await ReadAllAsync(stream, CancellationToken.None)).Count).IsEqualTo(0);
    }

    /// <summary>Reads the independent UTF-8 dictionary fixture through the managed batch API.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsDictionaryFixture()
    {
        const int last = 2;
        await using var stream = new MemoryStream(await ReadFixtureAsync("dictionary.arrows"));
        var batch = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetName(0)).IsEqualTo("tag");
        await Assert.That(batch.GetValue(0, 0)).IsEqualTo("x");
        await Assert.That(batch.GetValue(1, 0)).IsEqualTo("y");
        await Assert.That(batch.GetValue(last, 0)).IsEqualTo("x");
    }

    /// <summary>Reads the independent nullable date32 fixture as calendar dates.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsIndependentDate32()
    {
        await using var stream = new MemoryStream(await ReadFixtureAsync("date32.arrows"));
        var rows = await ReadAllAsync(stream, CancellationToken.None);
        const int rowCount = 2;
        const int year = 2024;
        const int month = 2;
        const int day = 29;
        await Assert.That(rows.Count).IsEqualTo(rowCount);
        await Assert.That(rows[0]["day"]).IsEqualTo(new DateOnly(year, month, day));
        await Assert.That(rows[1]["day"]).IsNull();
    }

    /// <summary>Reads the independent LargeUtf8 fixture.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsIndependentLargeUtf8()
    {
        await using var stream = new MemoryStream(await ReadFixtureAsync("large-utf8.arrows"));
        var rows = await ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["big"]).IsEqualTo("z");
    }

    /// <summary>Reads the first independent primitive batch with per-buffer compression.</summary>
    /// <param name="fixture">Independently encoded IPC stream.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("zstd.arrows")]
    [Arguments("lz4.arrows")]
    public async Task ReadsIndependentCompressedStream(string fixture)
    {
        await using var stream = new MemoryStream(await ReadFixtureAsync(fixture));
        var rows = await ReadAllAsync(stream, CancellationToken.None);
        var expected = Expected();
        await Assert.That(rows.Count).IsEqualTo(FirstRows);
        for (var row = 0; row < rows.Count; row++)
        {
            await Assert.That(rows[row].Keys.SequenceEqual(Names)).IsTrue();
            for (var column = 0; column < Names.Length; column++)
            {
                await Assert.That(rows[row][Names[column]]).IsEqualTo(expected[row][column]);
            }
        }
    }

    /// <summary>Rejects valid Arrow features outside the supported subset with explicit errors.</summary>
    /// <param name="name">Fixture name.</param>
    /// <param name="message">Expected message fragment.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("primitives.arrow", "file format")]
    public async Task RejectsUnsupportedFeatures(string name, string message)
    {
        await using var stream = new MemoryStream(await ReadFixtureAsync(name));
        var exception = await Assert.That(() => ReadAllAsync(stream, CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(exception!.Message).Contains(message);
    }

    /// <summary>Rejects a stream that ends before its schema.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsStreamWithoutSchema()
    {
        await using var marker = new MemoryStream(await ReadFixtureAsync("eos-only.arrows"));
        _ = await Assert.That(() => ReadAllAsync(marker, CancellationToken.None)).Throws<FormatException>();
        await using var empty = new MemoryStream();
        _ = await Assert.That(() => ReadAllAsync(empty, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Validates arguments eagerly.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ValidatesArguments()
    {
        _ = await Assert.That(static () => ArrowIpc.ReadStreamAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        _ = await Assert.That(() => ArrowIpc.ReadStreamAsync(closed, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Observes cancellation before reading and between rows.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ObservesCancellation()
    {
        var bytes = await ReadFixtureAsync(Primitives);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await using var first = new MemoryStream(bytes);
        _ = await Assert.That(() => ReadAllAsync(first, canceled.Token)).Throws<OperationCanceledException>();

        using var source = new CancellationTokenSource();
        await using var second = new MemoryStream(bytes);
        var seen = 0;
        _ = await Assert.That(async () =>
        {
            await foreach (var row in ArrowIpc.ReadStreamAsync(second, source.Token))
            {
                _ = row;
                seen++;
                await source.CancelAsync();
            }
        }).Throws<OperationCanceledException>();
        await Assert.That(seen).IsEqualTo(1);

        using var outer = new CancellationTokenSource();
        using var inner = new CancellationTokenSource();
        await using var third = new MemoryStream(bytes);
        var linked = 0;
        await foreach (var row in ArrowIpc.ReadStreamAsync(third, outer.Token).WithCancellation(inner.Token))
        {
            linked += row.Count;
        }

        await Assert.That(linked).IsEqualTo(Names.Length * (FirstRows + WideRows));
    }

    /// <summary>Stops on early disposal without closing the caller's stream.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task StopsOnEarlyDisposal()
    {
        await using var stream = new MemoryStream(await ReadFixtureAsync(Primitives));
        var rows = ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).GetAsyncEnumerator();
        await using (rows.ConfigureAwait(false))
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That(rows.Current.Count).IsEqualTo(Names.Length);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Loads a pinned fixture from the source tree.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The fixture bytes.</returns>
    /// <exception cref="FileNotFoundException">The fixture cannot be found.</exception>
    internal static Task<byte[]> ReadFixtureAsync(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "ReactiveDB.Tests", "Fixtures", "ArrowIpc", name);
            if (File.Exists(candidate))
            {
                return File.ReadAllBytesAsync(candidate);
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Pinned Arrow fixture not found.", name);
    }

    /// <summary>Materializes every row.</summary>
    /// <param name="stream">The Arrow IPC stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rows.</returns>
    internal static async Task<List<IReadOnlyDictionary<string, object?>>> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        List<IReadOnlyDictionary<string, object?>> rows = [];
        await foreach (var row in ArrowIpc.ReadStreamAsync(stream, cancellationToken))
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Compares every row, key order and boxed CLR type.</summary>
    /// <param name="rows">Rows read from the fixture.</param>
    /// <returns>The assertion task.</returns>
    internal static async Task AssertExpectedAsync(List<IReadOnlyDictionary<string, object?>> rows)
    {
        var expected = Expected();
        await Assert.That(rows.Count).IsEqualTo(FirstRows + WideRows);
        for (var row = 0; row < rows.Count; row++)
        {
            await Assert.That(rows[row].Keys.SequenceEqual(Names)).IsTrue();
            for (var column = 0; column < Names.Length; column++)
            {
                await Assert.That(rows[row][Names[column]]).IsEqualTo(expected[row][column]);
            }
        }
    }

    /// <summary>Builds the rows written by the fixture generator.</summary>
    /// <returns>Expected values in schema order.</returns>
    private static List<object?[]> Expected()
    {
        List<object?[]> rows =
        [
            [1, ulong.MaxValue, sbyte.MinValue, short.MinValue, long.MinValue, byte.MaxValue, ushort.MaxValue, uint.MaxValue, true, "a"],
            [null, 0UL, null, null, null, null, null, null, false, string.Empty],
            [int.MinValue, 1UL, sbyte.MaxValue, short.MaxValue, long.MaxValue, (byte)0, (ushort)0, 0U, null, null],
        ];
        const uint nullEvery = 3;
        const uint flagEvery = 4;
        const int offset = 5;
        const long scale = 1_000_000_000_000L;
        for (var x = 0U; x < WideRows; x++)
        {
            rows.Add(
            [
                x % nullEvery == 0 ? null : (int)x,
                (ulong)x,
                (sbyte)(x - offset),
                null,
                x * scale,
                (byte)x,
                (ushort)x,
                x,
                x % flagEvery == 1 ? null : uint.IsEvenInteger(x),
                WideText(x),
            ]);
        }

        return rows;
    }

    /// <summary>Builds the generated text value for one wide-batch row.</summary>
    /// <param name="x">The zero-based row within the batch.</param>
    /// <returns>The expected text or null.</returns>
    private static string? WideText(uint x)
    {
        const uint textEvery = 5;
        const uint unicodeRow = 7;
        if (x % textEvery == textEvery - 1)
        {
            return null;
        }

        return x == unicodeRow ? "東京😀" : new string('x', (int)x);
    }

    /// <summary>Provides a non-seekable stream that returns at most one byte per read.</summary>
    /// <param name="buffer">The stream contents.</param>
    private sealed class TrickleStream(byte[] buffer) : MemoryStream(buffer)
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
    }
}
