// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Independent indexed-page fixtures and seeded differential scans.</summary>
public sealed partial class ParquetPruningTests
{
    /// <summary>Rows in each independently encoded data page.</summary>
    private const int IndexPageRows = 256;

    /// <summary>Page count in the independent fixture.</summary>
    private const int IndexPageCount = 8;

    /// <summary>Seed for deterministic fixture variation.</summary>
    private const uint IndexSeed = 336;

    /// <summary>Linear generator multiplier for deterministic non-security test data.</summary>
    private const uint IndexMultiplier = 1_664_525;

    /// <summary>Linear generator increment for deterministic non-security test data.</summary>
    private const uint IndexIncrement = 1_013_904_223;

    /// <summary>Disjoint integer range width per page.</summary>
    private const int IndexRange = 100;

    /// <summary>Equality literal selecting the fourth data page.</summary>
    private const int IndexMatch = 350;

    /// <summary>Selective equality expression.</summary>
    private const string IndexEquality = "x = 350";

    /// <summary>Trailing optional index byte corruption.</summary>
    private const int IndexTrailingByte = 10;

    /// <summary>Indexed size disagrees with a valid page header.</summary>
    private const int IndexHeaderSize = 11;

    /// <summary>Chunk ends beyond the final indexed page.</summary>
    private const int IndexChunkEnd = 12;

    /// <summary>Malformed data page kind.</summary>
    private const int IndexPageKind = 13;

    /// <summary>Number of ordinary index-only corruption scenarios.</summary>
    private const int IndexDamageScenarios = 12;

    /// <summary>Checks page pruning against complete decoding for seeded data and boolean predicates.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IndexedPagesAgreeWithSeededFullScan()
    {
        foreach (var predicate in new[] { IndexEquality, "x < 10", "x >= 700", "x BETWEEN 300 AND 450", "x = 350 OR x = 750", "NOT (x >= 100 AND x < 700)", "x IN (150, 350, 750)" })
        {
            await using var indexed = IndexedFixture();
            await using var complete = IndexedFixture();
            var optimized = await IndexResults(indexed, predicate, true);
            var residual = await IndexResults(complete, predicate, false);
            await Assert.That(optimized).IsEquivalentTo(residual);
            await Assert.That(indexed.ReadBytes).IsLessThan(complete.ReadBytes);
        }
    }

    /// <summary>Missing and damaged optional indexes retain all rows required by residual evaluation.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DamagedPageIndexesFallBack()
    {
        foreach (var scenario in Enumerable.Range(0, IndexDamageScenarios))
        {
            await using var indexed = IndexedFixture(scenario);
            await using var complete = IndexedFixture(scenario);
            await Assert.That(await IndexResults(indexed, IndexEquality, true)).IsEquivalentTo(await IndexResults(complete, IndexEquality, false));
        }
    }

    /// <summary>Skipped pages retain physical file positions in the exposed virtual column.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IndexedPagesKeepPhysicalRowNumbers()
    {
        await using var indexed = IndexedFixture();
        await using var complete = IndexedFixture();
        var actual = await IndexPositions(indexed, true);
        var expected = await IndexPositions(complete, false);
        await Assert.That(actual).IsEquivalentTo(expected);
        await Assert.That(actual.Count).IsGreaterThan(0);
        foreach (var position in actual)
        {
            await Assert.That(position).IsGreaterThanOrEqualTo((long)Wire3 * IndexPageRows);
            await Assert.That(position).IsLessThan((long)Wire4 * IndexPageRows);
        }
    }

    /// <summary>Diagnostics count excluded pages without changing the physical group ordinal.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IndexedPagesReportExcludedPages()
    {
        await using var stream = IndexedFixture();
        var observations = new List<(int Group, long Pages)>();
        var options = new ParquetScanOptions { PagesSkipped = (group, pages) => observations.Add((group, pages)) };
        await foreach (var row in stream.QueryParquetAsync("SELECT x FROM read_parquet('input') WHERE x = 350", null, options, default))
        {
            await Assert.That(row["x"]).IsEqualTo(IndexMatch);
        }

        await Assert.That(observations).IsEquivalentTo(new[] { (0, (long)IndexPageCount - 1) });
    }

    /// <summary>Version two pages retain the same rows under optional index pruning.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IndexedVersionTwoPagesAgreeWithFullScan()
    {
        await using var indexed = IndexedFixture(versionTwo: true);
        await using var complete = IndexedFixture(versionTwo: true);
        await Assert.That(await IndexResults(indexed, IndexEquality, true)).IsEquivalentTo(await IndexResults(complete, IndexEquality, false));
        await Assert.That(indexed.ReadBytes).IsLessThan(complete.ReadBytes);
    }

    /// <summary>Invalid chunk ends and page kinds cannot be hidden by index pruning.</summary>
    /// <param name="damage">Primary data corruption scenario.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments(IndexChunkEnd)]
    [Arguments(IndexPageKind)]
    public async Task IndexedInvalidPageDataFails(int damage)
    {
        await using var indexed = IndexedFixture(damage);
        await using var complete = IndexedFixture(damage);
        await Assert.ThrowsAsync<FormatException>(async () => await IndexResults(indexed, IndexEquality, true));
        await Assert.ThrowsAsync<FormatException>(async () => await IndexResults(complete, IndexEquality, false));
    }

    /// <summary>Empty groups require no page index or physical values.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IndexedEmptyGroupRemainsEmpty()
    {
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        var detail = new Dictionary<int, object> { [1] = 1, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0, [Wire5] = 0L, [Wire7] = 0L, [Wire9] = (long)Wire4 };
        FinishIndexFixture(stream, new Dictionary<int, object> { [Wire3] = detail }, 0);
        await Assert.That(await IndexResults(stream, IndexEquality, true)).IsEmpty();
    }

    /// <summary>A short optional range read falls back while the data and footer remain readable.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IndexedShortOptionalReadFallsBack()
    {
        await using var fixture = IndexedFixture();
        var bytes = fixture.ToArray();
        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - Wire8));
        var cursor = bytes.Length - Wire8 - footerLength;
        var metadata = ParquetCompact.Read(bytes, ref cursor);
        var group = (Dictionary<int, object>)((List<object>)metadata[Wire4])[0];
        var chunk = (Dictionary<int, object>)((List<object>)group[1])[0];
        await using var indexed = new ParquetIndexShortReadStream(bytes, (long)chunk[Wire6], (int)chunk[Wire7]);
        await Assert.That(await IndexResults(indexed, IndexEquality, true)).IsEquivalentTo(await IndexResults(fixture, IndexEquality, false));
    }

    /// <summary>Reads physical positions through an indexed predicate.</summary>
    /// <param name="stream">Independent file.</param>
    /// <param name="pruning">Enable page elimination.</param>
    /// <returns>Physical row numbers of matches.</returns>
    private static async Task<List<long>> IndexPositions(Stream stream, bool pruning)
    {
        var result = new List<long>();
        var options = new ParquetScanOptions { EnablePageIndexPruning = pruning, FileRowNumber = "physical" };
        await foreach (var row in stream.QueryParquetAsync("SELECT x, physical FROM read_parquet('input') WHERE x = 350 ORDER BY physical", null, options, default))
        {
            result.Add((long)row["physical"]!);
        }

        return result;
    }

    /// <summary>Materializes deterministic query results under the selected pruning mode.</summary>
    /// <param name="stream">Independent fixture.</param>
    /// <param name="predicate">Complete SQL predicate.</param>
    /// <param name="pruning">Enable optional page pruning.</param>
    /// <returns>Ordered scalar results.</returns>
    private static async Task<List<int>> IndexResults(Stream stream, string predicate, bool pruning)
    {
        var result = new List<int>();
        var options = new ParquetScanOptions { EnablePageIndexPruning = pruning };
        await foreach (var row in stream.QueryParquetAsync($"SELECT x FROM read_parquet('input') WHERE {predicate} ORDER BY x", null, options, default))
        {
            result.Add((int)row["x"]!);
        }

        return result;
    }

    /// <summary>Builds one group with independently serialized column and offset indexes.</summary>
    /// <param name="damage">Optional metadata corruption scenario; negative means valid.</param>
    /// <param name="versionTwo">Write version two data page headers.</param>
    /// <returns>Seekable counting stream.</returns>
    private static CountingStream IndexedFixture(int damage = -1, bool versionTwo = false)
    {
        var stream = new CountingStream();
        stream.Write("PAR1"u8);
        var minima = new List<object>();
        var maxima = new List<object>();
        var locations = new List<object>();
        WriteIndexedPages(stream, minima, maxima, locations, (damage, versionTwo));
        var dataSize = stream.Position - Wire4;
        using var columnIndex = new MemoryStream();
        columnIndex.WriteByte(0x19);
        columnIndex.WriteByte((IndexPageCount << Wire4) | 1);
        for (var index = 0; index < IndexPageCount; index++)
        {
            columnIndex.WriteByte(Wire2);
        }

        Struct(columnIndex, new Dictionary<int, object> { [Wire2] = minima, [Wire3] = maxima, [Wire4] = 0 });
        DamageIndexLocations(damage, columnIndex, locations);
        var columnStart = stream.Position;
        stream.Write(columnIndex.ToArray());
        var offsetStart = stream.Position;
        Struct(stream, new Dictionary<int, object> { [1] = locations });
        var chunk = new Dictionary<int, object>
        {
            [Wire3] = new Dictionary<int, object>
            {
                [1] = 1, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0,
                [Wire5] = (long)IndexPageCount * IndexPageRows, [Wire7] = dataSize, [Wire9] = (long)Wire4,
            },
            [Wire4] = offsetStart, [Wire5] = (int)(stream.Position - offsetStart),
            [Wire6] = columnStart, [Wire7] = (int)columnIndex.Length,
        };
        DamageIndexChunk(damage, chunk);
        FinishIndexFixture(stream, chunk);
        return stream;
    }

    /// <summary>Writes deterministic data pages with exact independent bounds.</summary>
    /// <param name="stream">File payload.</param>
    /// <param name="minima">Minimum vector.</param>
    /// <param name="maxima">Maximum vector.</param>
    /// <param name="locations">Physical page locations.</param>
    /// <param name="options">Optional header damage and page version.</param>
    private static void WriteIndexedPages(Stream stream, List<object> minima, List<object> maxima, List<object> locations, (int Damage, bool VersionTwo) options)
    {
        var seed = IndexSeed;
        for (var pageIndex = 0; pageIndex < IndexPageCount; pageIndex++)
        {
            using var page = new MemoryStream();
            var values = new int[IndexPageRows];
            var minimum = int.MaxValue;
            var maximum = int.MinValue;
            for (var row = 0; row < values.Length; row++)
            {
                seed = unchecked((seed * IndexMultiplier) + IndexIncrement);
                values[row] = (pageIndex * IndexRange) + (int)(seed % IndexRange);
                minimum = Math.Min(minimum, values[row]);
                maximum = Math.Max(maximum, values[row]);
            }

            minima.Add(BitConverter.GetBytes(minimum));
            maxima.Add(BitConverter.GetBytes(maximum));
            WriteIndexPageHeader(page, values.Length, options);
            foreach (var value in values)
            {
                page.Write(BitConverter.GetBytes(value));
            }

            locations.Add(new Dictionary<int, object> { [1] = stream.Position, [Wire2] = (int)page.Length, [Wire3] = (long)pageIndex * IndexPageRows });
            stream.Write(page.ToArray());
        }
    }

    /// <summary>Writes independent version one or two data page headers.</summary>
    /// <param name="page">Page output.</param>
    /// <param name="rows">Page value count.</param>
    /// <param name="options">Optional header damage and page version.</param>
    private static void WriteIndexPageHeader(Stream page, int rows, (int Damage, bool VersionTwo) options)
    {
        var versionTwo = options.VersionTwo || options.Damage == IndexPageKind;
        var detail = versionTwo
            ? new Dictionary<int, object> { [1] = rows, [Wire2] = 0, [Wire3] = rows, [Wire4] = 0, [Wire5] = 0, [Wire6] = 0, [Wire7] = false }
            : new Dictionary<int, object> { [1] = rows, [Wire2] = 0, [Wire3] = Wire3, [Wire4] = Wire3 };
        var kind = options switch
        {
            (IndexPageKind, _) => Wire2,
            (_, true) => Wire3,
            _ => 0,
        };
        Struct(page, new Dictionary<int, object> { [1] = kind, [Wire2] = rows * sizeof(int), [Wire3] = rows * sizeof(int), [versionTwo ? Wire8 : Wire5] = detail });
    }

    /// <summary>Finishes the independent footer and file trailer.</summary>
    /// <param name="stream">File output.</param>
    /// <param name="chunk">Indexed column metadata.</param>
    /// <param name="rows">Physical file row count.</param>
    private static void FinishIndexFixture(Stream stream, Dictionary<int, object> chunk, long rows = IndexPageCount * IndexPageRows)
    {
        var metadata = new Dictionary<int, object>
        {
            [Wire2] = new List<object> { new Dictionary<int, object> { [Wire5] = 1 }, new Dictionary<int, object> { [1] = 1, [Wire3] = 0, [Wire4] = "x"u8.ToArray() } },
            [Wire3] = rows,
            [Wire4] = new List<object> { new Dictionary<int, object> { [1] = new List<object> { chunk }, [Wire3] = rows } },
            [Wire7] = new List<object> { new Dictionary<int, object> { [1] = new Dictionary<int, object>() } },
        };
        var footerStart = stream.Position;
        Struct(stream, metadata);
        Span<byte> footerLength = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(footerLength, (int)(stream.Position - footerStart));
        stream.Write(footerLength);
        stream.Write("PAR1"u8);
    }

    /// <summary>Damages optional index payloads while preserving valid data pages.</summary>
    /// <param name="damage">Corruption scenario.</param>
    /// <param name="columnIndex">Column index bytes.</param>
    /// <param name="locations">Offset index locations.</param>
    private static void DamageIndexLocations(int damage, MemoryStream columnIndex, List<object> locations)
    {
        if (damage == 0)
        {
            columnIndex.SetLength(1);
        }

        if (damage == 1)
        {
            ((Dictionary<int, object>)locations[1])[Wire3] = 0L;
        }

        if (damage == Wire2)
        {
            ((Dictionary<int, object>)locations[1])[1] = long.MaxValue;
        }

        if (damage == Wire3)
        {
            ((Dictionary<int, object>)locations[0])[Wire2] = -1;
        }

        if (damage == Wire4)
        {
            _ = locations.Remove(locations[^1]);
        }

        if (damage == Wire5)
        {
            ((Dictionary<int, object>)locations[1])[Wire3] = (long)IndexPageRows + 1;
        }

        if (damage == IndexTrailingByte)
        {
            columnIndex.WriteByte(0);
        }

        if (damage != IndexHeaderSize)
        {
            return;
        }

        var first = (Dictionary<int, object>)locations[0];
        var second = (Dictionary<int, object>)locations[1];
        first[Wire2] = (int)first[Wire2] + 1;
        second[1] = (long)second[1] + 1;
    }

    /// <summary>Damages only optional index references in the footer.</summary>
    /// <param name="damage">Corruption scenario.</param>
    /// <param name="chunk">Column metadata.</param>
    private static void DamageIndexChunk(int damage, Dictionary<int, object> chunk)
    {
        if (damage == Wire6)
        {
            _ = chunk.Remove(Wire4);
        }

        if (damage == Wire7)
        {
            chunk[Wire6] = long.MaxValue;
        }

        if (damage == Wire8)
        {
            chunk[Wire7] = int.MaxValue;
        }

        if (damage == Wire9)
        {
            chunk[Wire5] = 0;
        }

        if (damage != IndexChunkEnd)
        {
            return;
        }

        var detail = (Dictionary<int, object>)chunk[Wire3];
        detail[Wire7] = (long)detail[Wire7] + 1;
    }
}
