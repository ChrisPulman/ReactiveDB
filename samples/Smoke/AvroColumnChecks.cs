// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks physical and logical indexed Avro projection through public consumer APIs.</summary>
internal static class AvroColumnChecks
{
    /// <summary>Number of physical records.</summary>
    private const int RowCount = 6;

    /// <summary>Record count per compression block.</summary>
    private const int BlockRows = 2;

    /// <summary>Physical date used by the fixture.</summary>
    private const int Day = 20_000;

    /// <summary>Identifier field name.</summary>
    private const string Id = "id";

    /// <summary>Date field name.</summary>
    private const string Date = "date";

    /// <summary>Writer schema includes fields deliberately excluded from projection.</summary>
    private const string Schema = """
        {"type":"record","name":"Telemetry","fields":[{"name":"id","type":"int"},
        {"name":"text","type":"string"},{"name":"date","type":{"type":"int","logicalType":"date"}},
        {"name":"blob","type":"bytes"}]}
        """;

    /// <summary>Round-trips selected columns in requested order through complete and cross-block scans.</summary>
    /// <returns>Whether physical and logical projected values and key order are preserved.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(), AvroCodec.Deflate, BlockRows, CancellationToken.None);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        string[] columns = [Date, Id];
        var physical = await AvroFile.ReadColumnsAsync(stream, index, columns, CancellationToken.None).ToArrayAsync();
        var logical = await AvroFile.ReadColumnsLogicalAsync(stream, index, columns, CancellationToken.None).ToArrayAsync();
        const int rangeRows = 4;
        var range = await AvroFile.ReadRangeColumnsAsync(stream, index, 1, rangeRows, columns, CancellationToken.None).ToArrayAsync();
        var logicalRange = await AvroFile.ReadRangeColumnsLogicalAsync(stream, index, 1, rangeRows, columns, CancellationToken.None).ToArrayAsync();
        return Values(physical, 0, RowCount, false) && Values(logical, 0, RowCount, true)
            && Values(range, 1, rangeRows, false) && Values(logicalRange, 1, rangeRows, true) && stream.CanRead;
    }

    /// <summary>Checks requested key ordering, exclusion of other fields and exact projected values.</summary>
    /// <param name="rows">Decoded projection.</param>
    /// <param name="first">Expected first identifier.</param>
    /// <param name="count">Expected record count.</param>
    /// <param name="logical">Whether dates should use DateOnly.</param>
    /// <returns>Whether all projected rows match.</returns>
    private static bool Values(IReadOnlyDictionary<string, object?>[] rows, int first, int count, bool logical)
    {
        if (rows.Length != count)
        {
            return false;
        }

        object date = logical ? DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(Day) : Day;
        const int width = 2;
        for (var row = 0; row < rows.Length; row++)
        {
            if (rows[row].Count != width || string.Join(',', rows[row].Keys) != "date,id"
                || !Equals(rows[row][Id], first + row) || !Equals(rows[row][Date], date))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Produces physical writer rows including unselected string and binary payloads.</summary>
    /// <returns>Telemetry records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var row = 0; row < RowCount; row++)
        {
            yield return new Dictionary<string, object?> { [Id] = row, ["text"] = $"sensor-{row}", [Date] = Day, ["blob"] = new[] { (byte)row } };
        }
    }
}
#endif
