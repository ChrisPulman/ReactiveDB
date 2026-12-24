// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks Bloom filters for nested and logical Parquet leaves.</summary>
public sealed class ParquetBloomNestedTests
{
    /// <summary>Serialized split-block filter size.</summary>
    private const int FilterBytes = 256;

    /// <summary>Rows per group.</summary>
    private const int GroupSize = 2;

    /// <summary>Expected number of rows in the file.</summary>
    private const long RowCount = 4;

    /// <summary>Precision of the narrow decimal.</summary>
    private const int SmallPrecision = 5;

    /// <summary>Precision of the long decimal.</summary>
    private const int LongPrecision = 12;

    /// <summary>Precision requiring fixed-length binary decimal storage.</summary>
    private const int WidePrecision = 20;

    /// <summary>Fractional decimal digits.</summary>
    private const int Scale = 2;

    /// <summary>Unscaled narrow decimal value.</summary>
    private const int SmallUnscaled = -1234;

    /// <summary>Unscaled long decimal value.</summary>
    private const long LongUnscaled = 12_345_678_901;

    /// <summary>Timestamp physical value in microseconds since the Unix epoch.</summary>
    private const long TimestampMicros = 1_000_000;

    /// <summary>First list element.</summary>
    private const int FirstElement = 42;

    /// <summary>Second list element.</summary>
    private const int SecondElement = -7;

    /// <summary>Narrow and wide decimal sample value.</summary>
    private const decimal SmallValue = -12.34M;

    /// <summary>Long decimal sample value.</summary>
    private const decimal LongValue = 123456789.01M;

    /// <summary>Struct field name.</summary>
    private const string Metrics = "metrics";

    /// <summary>Narrow decimal field name.</summary>
    private const string Small = "small";

    /// <summary>Long decimal field name.</summary>
    private const string Large = "large";

    /// <summary>Fixed-width decimal field name.</summary>
    private const string Wide = "wide";

    /// <summary>Timestamp field name.</summary>
    private const string Instant = "instant";

    /// <summary>List field name.</summary>
    private const string Items = "items";

    /// <summary>Conventional list element name.</summary>
    private const string Element = "element";

    /// <summary>Nested populated leaves admit physical probes; null-only groups have empty filters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedPhysicalValuesAndNullsAsync()
    {
        ParquetField[] fields =
        [
            ParquetField.Struct(
                Metrics,
                [
                    ParquetField.Decimal(Small, SmallPrecision, Scale),
                    ParquetField.Decimal(Large, LongPrecision, Scale),
                    ParquetField.Decimal(Wide, WidePrecision, Scale),
                    ParquetField.Timestamp(Instant, ParquetTimeUnit.Microseconds, true),
                ]),
            ParquetField.List(Items, ParquetField.Scalar(Element, typeof(int))),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                [Metrics] = new Dictionary<string, object?> { [Small] = SmallValue, [Large] = LongValue, [Wide] = SmallValue, [Instant] = DateTime.UnixEpoch.AddSeconds(1) },
                [Items] = new object?[] { FirstElement, null, SecondElement },
            },
            new Dictionary<string, object?> { [Metrics] = null, [Items] = null },
            new Dictionary<string, object?> { [Metrics] = null, [Items] = Array.Empty<object>() },
            new Dictionary<string, object?> { [Metrics] = new Dictionary<string, object?>(), [Items] = new object?[] { null } },
        ];
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize, BloomFilterBytes = FilterBytes };
        await Assert.That(await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, options, CancellationToken.None))
            .IsEqualTo(RowCount);

        await CheckAsync(output, [Metrics, Small], Int32Bytes(SmallUnscaled));
        await CheckAsync(output, [Metrics, Large], Int64Bytes(LongUnscaled));
        await CheckAsync(output, [Metrics, Wide], Convert.FromHexString("FFFFFFFFFFFFFFFB2E"));
        await CheckAsync(output, [Metrics, Instant], Int64Bytes(TimestampMicros));
        await CheckAsync(output, [Items, "list", Element], Int32Bytes(FirstElement));
        await CheckAsync(output, [Items, "list", Element], Int32Bytes(SecondElement));
        await Assert.That(output.CanRead).IsTrue();
    }

    /// <summary>Checks a physical value in the populated group and its absence from the all-null group.</summary>
    /// <param name="stream">Written file.</param>
    /// <param name="path">Physical schema path.</param>
    /// <param name="value">Physical bytes, excluding length prefixes.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(Stream stream, string[] path, byte[] value)
    {
        var filters = await Parquet.ReadBloomFiltersAsync(stream, path, CancellationToken.None);
        await Assert.That(filters.Count).IsEqualTo(GroupSize);
        await Assert.That(filters[0]?.MightContain(value) == true).IsTrue();
        await Assert.That(filters[1]?.MightContain(value) == false).IsTrue();
        var probes = await Parquet.ProbeBloomFiltersAsync(stream, path, value, CancellationToken.None);
        await Assert.That(probes.Count).IsEqualTo(GroupSize);
        await Assert.That(probes[0] == true).IsTrue();
        await Assert.That(probes[1] == false).IsTrue();
    }

    /// <summary>Encodes an INT32 physical value.</summary>
    /// <param name="value">Signed value.</param>
    /// <returns>Little-endian bytes.</returns>
    private static byte[] Int32Bytes(int value)
    {
        var bytes = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>Encodes an INT64 physical value.</summary>
    /// <param name="value">Signed value.</param>
    /// <returns>Little-endian bytes.</returns>
    private static byte[] Int64Bytes(long value)
    {
        var bytes = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        return bytes;
    }
}
