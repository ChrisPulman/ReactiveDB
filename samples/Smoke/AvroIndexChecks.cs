// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks public indexed Avro block and range reads in the packaged consumer.</summary>
internal static class AvroIndexChecks
{
    /// <summary>Number of encoded records.</summary>
    private const int RowCount = 6;

    /// <summary>Records per container block.</summary>
    private const int BlockRows = 2;

    /// <summary>Physical date value used to check logical range decoding.</summary>
    private const int Day = 20_000;

    /// <summary>Schema shared by physical and logical read paths.</summary>
    private const string Schema = """
        {"type":"record","name":"Telemetry","fields":[{"name":"id","type":"int"},
        {"name":"date","type":{"type":"int","logicalType":"date"}}]}
        """;

    /// <summary>Verifies indexed reads across block boundaries for plain and compressed containers.</summary>
    /// <returns>Whether all index and decoding checks succeed.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        foreach (var codec in new[] { AvroCodec.None, AvroCodec.Deflate })
        {
            if (!await CheckAsync(codec))
            {
                return false;
            }
        }

        return await AvroColumnChecks.VerifyAsync().ConfigureAwait(false);
    }

    /// <summary>Writes one container and checks its index, final block and cross-block ranges.</summary>
    /// <param name="codec">Container codec.</param>
    /// <returns>Whether indexed reads preserve physical and logical records.</returns>
    private static async Task<bool> CheckAsync(AvroCodec codec)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(), codec, BlockRows, CancellationToken.None);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        if (!Metadata(index, codec, stream.Length))
        {
            return false;
        }

        const int finalBlock = 2;
        const int finalStart = 4;
        const int rangeRows = 4;
        var block = await AvroFile.ReadBlockAsync(stream, index, finalBlock, CancellationToken.None).ToArrayAsync();
        var range = await AvroFile.ReadRangeAsync(stream, index, 1, rangeRows, CancellationToken.None).ToArrayAsync();
        var logical = await AvroFile.ReadRangeLogicalAsync(stream, index, 1, rangeRows, CancellationToken.None).ToArrayAsync();
        var logicalBlock = await AvroFile.ReadBlockLogicalAsync(stream, index, finalBlock, CancellationToken.None).ToArrayAsync();
        return Values(block, finalStart, BlockRows, false) && Values(range, 1, rangeRows, false)
            && Values(logical, 1, rangeRows, true) && Values(logicalBlock, finalStart, BlockRows, true) && stream.CanRead;
    }

    /// <summary>Checks index-level counts and physical block locations.</summary>
    /// <param name="index">Parsed container index.</param>
    /// <param name="codec">Expected codec.</param>
    /// <param name="length">Container byte length.</param>
    /// <returns>Whether metadata describes the written container.</returns>
    private static bool Metadata(AvroFileIndex index, AvroCodec codec, long length)
    {
        if (index.RecordCount != RowCount || index.Codec != codec || index.Length != length || index.Blocks.Count != RowCount / BlockRows)
        {
            return false;
        }

        for (var block = 0; block < index.Blocks.Count; block++)
        {
            var entry = index.Blocks[block];
            if (entry.FirstRecord != block * BlockRows || entry.RecordCount != BlockRows
                || entry.PayloadOffset <= entry.Offset || entry.PayloadLength <= 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks each selected record against its original identifier and date.</summary>
    /// <param name="rows">Decoded records.</param>
    /// <param name="first">First expected identifier.</param>
    /// <param name="count">Expected record count.</param>
    /// <param name="logical">Whether dates should be converted to DateOnly.</param>
    /// <returns>Whether all selected values match.</returns>
    private static bool Values(IReadOnlyDictionary<string, object?>[] rows, int first, int count, bool logical)
    {
        if (rows.Length != count)
        {
            return false;
        }

        object date = logical ? DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(Day) : Day;
        for (var row = 0; row < rows.Length; row++)
        {
            if (!Equals(rows[row]["id"], first + row) || !Equals(rows[row]["date"], date))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Produces repeatable physical records without test-helper dependencies.</summary>
    /// <returns>Writer input records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var row = 0; row < RowCount; row++)
        {
            yield return new Dictionary<string, object?> { ["id"] = row, ["date"] = Day };
        }
    }
}
#endif
