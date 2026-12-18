// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Independent compact wire fixtures for file Bloom probing.</summary>
public sealed class ParquetBloomProbeTests
{
    /// <summary>Offset-only metadata selector.</summary>
    private const int OffsetOnlyMode = 2;

    /// <summary>Serialized split block bytes.</summary>
    private const int BlockBytes = 32;

    /// <summary>Probes independently serialized empty and saturated split blocks.</summary>
    /// <param name="saturated">Whether every bit is set.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Probe(bool saturated)
    {
        await using var stream = Fixture(saturated, 0);
        var result = await Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], default);
        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(result[0]).IsEqualTo((bool?)saturated);
        await Assert.That(stream.CanRead).IsTrue();
        await foreach (var row in stream.QueryBloomProbeAsync("SELECT row_group_id, might_contain FROM parquet_bloom_probe('input')", ["x"], [], default))
        {
            await Assert.That(row["might_contain"]).IsEqualTo((object)saturated);
        }

        var missing = await Parquet.ProbeBloomFiltersAsync(stream, ["other"], [], default);
        await Assert.That(missing.Count).IsEqualTo(0);
    }

    /// <summary>Distinguishes absent metadata from excluded membership and accepts legacy offset-only metadata.</summary>
    /// <param name="mode">Metadata variant.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task OptionalMetadata(int mode)
    {
        await using var stream = Fixture(false, mode);
        var results = await Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], default);
        await Assert.That(results[0]).IsEqualTo(mode == 1 ? null : (bool?)false);
    }

    /// <summary>Rejects invalid sizes and unsupported header unions.</summary>
    /// <param name="headerHex">Independent serialized header.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("15001C1C00001C1C00001C1C000000")]
    [Arguments("15041C1C00001C1C00001C1C000000")]
    [Arguments("15C0808080011C1C00001C1C00001C1C000000")]
    [Arguments("1580011C1C00001C1C00001C1C000000")]
    [Arguments("15401C001C1C00001C1C000000")]
    [Arguments("15401C1C150200001C1C00001C1C000000")]
    public async Task InvalidHeader(string headerHex)
    {
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(Convert.FromHexString(headerHex));
        stream.Write(new byte[BlockBytes]);
        var footer = Convert.FromHexString("491C191C3C39180178B60800000000");
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], default));
    }

    /// <summary>Probes every row group in footer order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MultipleGroups()
    {
        await using var valid = Fixture(false, 0);
        await using var stream = new MemoryStream();
        const int payloadLength = 51;
        const int groupCount = 2;
        stream.Write(valid.ToArray().AsSpan(0, payloadLength));
        var footer = Convert.FromHexString("492C191C3C39180178B608155E000000191C3C39180178B608155E00000000");
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        var results = await Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], default);
        await Assert.That(results.Count).IsEqualTo(groupCount);
        await Assert.That(results[0] is false).IsTrue();
        await Assert.That(results[1] is false).IsTrue();
    }

    /// <summary>Rejects declared lengths with extra trailing bytes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TrailingFilterBytes()
    {
        await using var valid = Fixture(false, 0);
        await using var stream = new MemoryStream();
        const int payloadLength = 51;
        stream.Write(valid.ToArray().AsSpan(0, payloadLength));
        stream.WriteByte(0);
        var footer = Convert.FromHexString("491C191C3C39180178B608156000000000");
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], default));
    }

    /// <summary>Disposes SQL enumeration promptly when its consumer stops.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StopQuery()
    {
        await using var stream = Fixture(false, 0);
        await using var rows = stream.QueryBloomProbeAsync("SELECT row_group_id FROM parquet_bloom_probe('input')", ["x"], [], default).GetAsyncEnumerator();
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await Assert.That(rows.Current["row_group_id"]).IsEqualTo((object)0);
        using var methodCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        await using var sourceRows = stream.ReadBloomProbeRowsAsync(["x"], [], methodCancellation.Token).GetAsyncEnumerator(enumerationCancellation.Token);
        await Assert.That(await sourceRows.MoveNextAsync()).IsTrue();
    }

    /// <summary>Requires the actual table function and preserves quoted tokens.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task QueryValidation()
    {
        await using var stream = Fixture(false, 0);
        await Assert.ThrowsAsync<ArgumentNullException>(() => ConsumeSql(stream, null!));
        await Assert.ThrowsAsync<FormatException>(() => ConsumeSql(stream, "SELECT 'parquet_bloom_probe(''input'')'"));
        await Assert.ThrowsAsync<FormatException>(() => ConsumeSql(stream, "SELECT 1"));
        await Assert.ThrowsAsync<FormatException>(() => ConsumeSql(stream, "SELECT \"might_contain FROM parquet_bloom_probe('input')"));
        await ConsumeSql(stream, "SELECT \"might_contain\" FROM parquet_bloom_probe('input')");
    }

    /// <summary>Inspections return independently owned filters.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InspectionOwnership()
    {
        await using var stream = Fixture(false, 0);
        var filters = await Parquet.ReadBloomFiltersAsync(stream, ["x"], default);
        filters[0]!.Add([]);
        await Assert.That(filters[0]!.MightContain([])).IsTrue();
        var repeated = await Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], default);
        await Assert.That(repeated[0] is false).IsTrue();
        var differentDepth = await Parquet.ProbeBloomFiltersAsync(stream, ["root", "x"], [], default);
        await Assert.That(differentDepth.Count).IsEqualTo(0);
    }

    /// <summary>Rejects malformed offset and serialized length metadata.</summary>
    /// <param name="footerHex">Independent footer wire data.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("491C191C3C39180178C55E00000000")]
    [Arguments("491C191C3C39180178B600155E00000000")]
    [Arguments("491C191C3C39180178B6FE7F155E00000000")]
    [Arguments("491C191C3C39180178B608150000000000")]
    [Arguments("491C191C3C39180178B608157E00000000")]
    [Arguments("491C191C3C39180178B608150200000000")]
    [Arguments("491C191C3C39180178B608155C00000000")]
    [Arguments("491C191C1801612C39180178B608155E00000000")]
    public async Task InvalidMetadata(string footerHex)
    {
        await using var valid = Fixture(false, 0);
        await using var stream = new MemoryStream();
        const int payloadLength = 51;
        stream.Write(valid.ToArray().AsSpan(0, payloadLength));
        var footer = Convert.FromHexString(footerHex);
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], default));
    }

    /// <summary>Rejects malformed headers before allocating bitsets.</summary>
    /// <param name="position">Byte position.</param>
    /// <param name="value">Malformed byte.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(5, 0)]
    [Arguments(5, 2)]
    [Arguments(7, 44)]
    [Arguments(11, 44)]
    [Arguments(15, 44)]
    public async Task Malformed(int position, byte value)
    {
        await using var valid = Fixture(false, 0);
        var bytes = valid.ToArray();
        bytes[position] = value;
        await using var malformed = new MemoryStream(bytes);
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ProbeBloomFiltersAsync(malformed, ["x"], [], default));
    }

    /// <summary>Checks arguments and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ArgumentsAndCancellation()
    {
        await using var stream = Fixture(false, 0);
        var disposed = new MemoryStream();
        await disposed.DisposeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ProbeBloomFiltersAsync(disposed, ["x"], [], default));
        await using var pipe = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.In);
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ProbeBloomFiltersAsync(pipe, ["x"], [], default));
        await Assert.ThrowsAsync<ArgumentNullException>(static () => Parquet.ProbeBloomFiltersAsync(null!, ["x"], [], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.ProbeBloomFiltersAsync(stream, null!, [], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Parquet.ProbeBloomFiltersAsync(stream, ["x"], null!, default));
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ProbeBloomFiltersAsync(stream, [], [], default));
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ProbeBloomFiltersAsync(stream, [string.Empty], [], default));
        await Assert.ThrowsAsync<OperationCanceledException>(() => Parquet.ProbeBloomFiltersAsync(stream, ["x"], [], new(true)));
    }

    /// <summary>Consumes the actual SQL projection.</summary>
    /// <param name="source">Fixture stream.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Completion.</returns>
    private static async Task ConsumeSql(Stream source, string sql)
    {
        await foreach (var row in source.QueryBloomProbeAsync(sql, ["x"], [], default))
        {
            await Assert.That(row["might_contain"] is false).IsTrue();
        }
    }

    /// <summary>Builds a footer and Bloom header directly from compact wire bytes.</summary>
    /// <param name="saturated">Bitset fill.</param>
    /// <param name="metadataMode">Optional metadata variant.</param>
    /// <returns>File stream.</returns>
    private static MemoryStream Fixture(bool saturated, int metadataMode)
    {
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(Convert.FromHexString("15401C1C00001C1C00001C1C000000"));
        var blocks = new byte[BlockBytes];
        if (saturated)
        {
            Array.Fill(blocks, byte.MaxValue);
        }

        stream.Write(blocks);
        var footer = Convert.FromHexString(metadataMode switch
        {
            1 => "491C191C3C3918017800000000",
            OffsetOnlyMode => "491C191C3C39180178B60800000000",
            _ => "491C191C3C39180178B608155E00000000",
        });
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
    }
}
