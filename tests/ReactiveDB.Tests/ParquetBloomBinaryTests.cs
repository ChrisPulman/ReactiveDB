// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Bloom filters for binary, string and fixed UUID values.</summary>
public sealed class ParquetBloomBinaryTests
{
    /// <summary>Text column name.</summary>
    private const string Text = "text";

    /// <summary>Variable binary column name.</summary>
    private const string Binary = "payload";

    /// <summary>UUID column name.</summary>
    private const string Id = "id";

    /// <summary>Repeated dictionary text.</summary>
    private const string Repeated = "repeat";

    /// <summary>First binary payload encoded as hexadecimal.</summary>
    private const string FirstBinary = "00FF";

    /// <summary>Second binary payload encoded as hexadecimal.</summary>
    private const string SecondBinary = "0102";

    /// <summary>Rows per row group.</summary>
    private const int GroupSize = 3;

    /// <summary>Bytes in each split-block filter.</summary>
    private const int FilterBytes = 64;

    /// <summary>UTF-8 bytes of the first text.</summary>
    private const string UnicodeBytes = "636166C3A920F09F9880";

    /// <summary>UTF-8 bytes of the repeated text.</summary>
    private const string RepeatedBytes = "726570656174";

    /// <summary>UTF-8 bytes of the second Unicode text.</summary>
    private const string JapaneseBytes = "E697A5E69CAC";

    /// <summary>Network-order UUID bytes.</summary>
    private const string FirstUuidBytes = "00112233445566778899AABBCCDDEEFF";

    /// <summary>All-zero UUID bytes.</summary>
    private const string ZeroUuidBytes = "00000000000000000000000000000000";

    /// <summary>All-one UUID bytes.</summary>
    private const string LastUuidBytes = "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF";

    /// <summary>Declared output columns.</summary>
    private static readonly IReadOnlyDictionary<string, Type> Schema = new Dictionary<string, Type> { [Text] = typeof(string), [Binary] = typeof(byte[]), [Id] = typeof(Guid) };

    /// <summary>Writes compressed dictionary pages, verifies raw physical probes and reads logical values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryTextAndUuid_FiltersMatchPhysicalValues()
    {
        var first = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        var last = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var data = new IReadOnlyDictionary<string, object?>[]
        {
            Row("café 😀", Convert.FromHexString(FirstBinary), first),
            Row(Repeated, [], Guid.Empty),
            Row(Repeated, Convert.FromHexString(FirstBinary), first),
            Row("日本", Convert.FromHexString(SecondBinary), last),
            Row(null, null, null),
            Row(string.Empty, [], Guid.Empty),
        };
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize, Compression = ParquetCompression.Gzip, WritePageChecksums = true, DictionaryEncoding = true, BloomFilterBytes = FilterBytes };
        await using var stream = new MemoryStream();
        await Assert.That(await Parquet.WriteAsync(data.ToAsyncEnumerable(), Schema, stream, options, CancellationToken.None)).IsEqualTo((long)data.Length);
        await CheckFiltersAsync(stream, Text, [UnicodeBytes, RepeatedBytes], [JapaneseBytes, string.Empty]);
        await CheckFiltersAsync(stream, Binary, [FirstBinary, string.Empty], [SecondBinary, string.Empty]);
        await CheckFiltersAsync(stream, Id, [FirstUuidBytes, ZeroUuidBytes], [LastUuidBytes, ZeroUuidBytes]);
        await ProbeAsync(stream, Text, UnicodeBytes, 0);
        await ProbeAsync(stream, Text, JapaneseBytes, 1);
        await ProbeAsync(stream, Text, string.Empty, 1);
        await ProbeAsync(stream, Binary, string.Empty, 0);
        await ProbeAsync(stream, Id, FirstUuidBytes, 0);
        await ProbeAsync(stream, Id, LastUuidBytes, 1);
        stream.Position = 0;
        var read = await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(read.Length).IsEqualTo(data.Length);
        for (var index = 0; index < read.Length; index++)
        {
            await Assert.That(read[index][Text]).IsEqualTo(data[index][Text]);
            await Assert.That(read[index][Id]).IsEqualTo(data[index][Id]);
            if (data[index][Binary] is byte[] expected)
            {
                await Assert.That(Convert.ToHexString((byte[])read[index][Binary]!)).IsEqualTo(Convert.ToHexString(expected));
            }
            else
            {
                await Assert.That(read[index][Binary]).IsNull();
            }
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A UTF-8 value longer than the stack buffer retains its full physical Bloom input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongUnicodeText_IsIncludedInBloom()
    {
        const int repeatCount = 150;
        const int stackThreshold = 256;
        var text = $"{new string('é', repeatCount)}😀";
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        await Assert.That(bytes.Length).IsGreaterThan(stackThreshold);
        IReadOnlyDictionary<string, object?>[] rows = [Row(text, [], Guid.Empty)];
        var options = new ParquetWriteOptions { BloomFilterBytes = FilterBytes };
        await using var stream = new MemoryStream();
        await Assert.That(await Parquet.WriteAsync(rows.ToAsyncEnumerable(), Schema, stream, options, CancellationToken.None)).IsEqualTo(1L);
        stream.Position = 0;
        var matches = await Parquet.ProbeBloomFiltersAsync(stream, [Text], bytes, CancellationToken.None);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0] == true).IsTrue();
        stream.Position = 0;
        var read = await Parquet.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(read[Text]).IsEqualTo(text);
    }

    /// <summary>Checks all filter bytes against independently specified physical values for each group.</summary>
    /// <param name="stream">Parquet source.</param>
    /// <param name="column">Leaf column name.</param>
    /// <param name="first">First group physical values in hexadecimal.</param>
    /// <param name="second">Second group physical values in hexadecimal.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckFiltersAsync(Stream stream, string column, string[] first, string[] second)
    {
        stream.Position = 0;
        var filters = await Parquet.ReadBloomFiltersAsync(stream, [column], CancellationToken.None);
        const int groups = 2;
        await Assert.That(filters.Count).IsEqualTo(groups);
        await Assert.That(filters[0]).IsNotNull();
        await Assert.That(filters[1]).IsNotNull();
        await Assert.That(Convert.ToHexString(filters[0]!.ToBytes())).IsEqualTo(ExpectedFilter(first));
        await Assert.That(Convert.ToHexString(filters[1]!.ToBytes())).IsEqualTo(ExpectedFilter(second));
    }

    /// <summary>Builds expected bitsets directly from raw physical bytes without writer encoding.</summary>
    /// <param name="values">Expected hexadecimal values.</param>
    /// <returns>Encoded filter bits.</returns>
    private static string ExpectedFilter(string[] values)
    {
        var filter = new ParquetBloomFilter(FilterBytes);
        foreach (var value in values)
        {
            filter.Add(Convert.FromHexString(value));
        }

        return Convert.ToHexString(filter.ToBytes());
    }

    /// <summary>Probes a particular row group with independently specified physical bytes.</summary>
    /// <param name="stream">Parquet source.</param>
    /// <param name="column">Leaf column name.</param>
    /// <param name="hex">Physical value bytes.</param>
    /// <param name="group">Expected matching group.</param>
    /// <returns>Test completion.</returns>
    private static async Task ProbeAsync(Stream stream, string column, string hex, int group)
    {
        stream.Position = 0;
        var matches = await Parquet.ProbeBloomFiltersAsync(stream, [column], Convert.FromHexString(hex), CancellationToken.None);
        await Assert.That(matches[group] == true).IsTrue();
    }

    /// <summary>Creates one nullable logical input row.</summary>
    /// <param name="text">Text value.</param>
    /// <param name="binary">Binary value.</param>
    /// <param name="id">UUID value.</param>
    /// <returns>Column values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(string? text, byte[]? binary, Guid? id) =>
        new Dictionary<string, object?> { [Text] = text, [Binary] = binary, [Id] = id };
}
