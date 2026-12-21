// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises typed Parquet writing and Arrow IPC writing.</summary>
internal static class WriterChecks
{
    /// <summary>Nested list column.</summary>
    private const string Tags = "tags";

    /// <summary>Decimal column.</summary>
    private const string Amount = "amount";

    /// <summary>Exact 38-digit decimal column.</summary>
    private const string Wide = "wide";

    /// <summary>Exact 38-digit value that CLR decimal cannot hold.</summary>
    private const string WideText = "-9999999999999999999999999999.9999999999";

    /// <summary>Timestamp column.</summary>
    private const string Stamp = "stamp";

    /// <summary>Decimal value that needs a sixteen-byte fixed-length column.</summary>
    private const decimal Money = -123456789.0123456789M;

    /// <summary>Arrow value column.</summary>
    private const string Value = "value";

    /// <summary>Checks decimal, timestamp and nested Parquet output and Arrow stream and file output.</summary>
    /// <returns>Whether every value read back unchanged.</returns>
    internal static async Task<bool> VerifyAsync() => await CheckParquetAsync().ConfigureAwait(false)
        && await CheckArrowAsync().ConfigureAwait(false)
        && await CheckArrowTemporalAsync().ConfigureAwait(false);

    /// <summary>Round trips temporal values and nulls through both Arrow IPC containers.</summary>
    /// <returns>Whether the temporal values retain their types and precision.</returns>
    private static async Task<bool> CheckArrowTemporalAsync()
    {
        const string date = "date";
        const string time = "time";
        const string timestamp = "timestamp";
        const string zoned = "zoned";
        const string duration = "duration";
        const int fraction = 1_234_560;
        var day = DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-1);
        var clock = new TimeOnly(TimeSpan.TicksPerDay - TimeSpan.TicksPerSecond + fraction + 1);
        var stamp = day.ToDateTime(TimeOnly.MinValue).AddTicks(fraction);
        var offset = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(1)).AddTicks(fraction);
        var elapsed = TimeSpan.FromTicks(-fraction);
        var schema = new Dictionary<string, Type>
        {
            [date] = typeof(DateOnly),
            [time] = typeof(TimeOnly),
            [timestamp] = typeof(DateTime),
            [zoned] = typeof(DateTimeOffset),
            [duration] = typeof(TimeSpan),
        };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [date] = day, [time] = clock, [timestamp] = stamp, [zoned] = offset, [duration] = elapsed },
            new Dictionary<string, object?>(),
        ];
        var token = CancellationToken.None;
        await using var stream = new MemoryStream();
        await using var file = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, stream, token).ConfigureAwait(false);
        _ = await ArrowIpc.WriteFileAsync(rows.ToAsyncEnumerable(), schema, file, token).ConfigureAwait(false);
        stream.Position = 0;
        file.Position = 0;
        var fromStream = await ArrowIpc.ReadStreamAsync(stream, token).ToArrayAsync().ConfigureAwait(false);
        var fromFile = await ArrowIpc.ReadFileAsync(file, token).ToArrayAsync().ConfigureAwait(false);
        return fromStream.Length == rows.Length && fromFile.Length == rows.Length
            && ValuesMatch(fromStream[0]) && AllNull(fromStream[1])
            && ValuesMatch(fromFile[0]) && AllNull(fromFile[1]);

        bool ValuesMatch(IReadOnlyDictionary<string, object?> first) =>
            Equals(first[date], day) && Equals(first[time], clock) && Equals(first[duration], elapsed)
            && first[timestamp] is DateTime { Kind: DateTimeKind.Unspecified } actualStamp && actualStamp == stamp
            && first[zoned] is DateTimeOffset actualOffset && actualOffset.Offset == TimeSpan.Zero && actualOffset == offset;

        static bool AllNull(IReadOnlyDictionary<string, object?> second) =>
            second[date] is null && second[time] is null && second[timestamp] is null && second[zoned] is null && second[duration] is null;
    }

    /// <summary>Round trips a decimal, a UTC timestamp and a list of nullable strings through Parquet.</summary>
    /// <returns>Whether the row read back unchanged.</returns>
    private static async Task<bool> CheckParquetAsync()
    {
        const int precision = 38;
        const int scale = 10;
        ParquetField[] fields =
        [
            ParquetField.Decimal(Amount, precision, scale),
            ParquetField.Decimal(Wide, precision, scale),
            ParquetField.Timestamp(Stamp, ParquetTimeUnit.Microseconds, true),
            ParquetField.List(Tags, ParquetField.Scalar("element", typeof(string))),
        ];
        var stamp = new DateTime(2024, 2, 29, 23, 59, 59, DateTimeKind.Utc);
        var row = new Dictionary<string, object?> { [Amount] = Money, [Wide] = ExactDecimal.Parse(WideText), [Stamp] = stamp, [Tags] = new object?[] { "a", null } };
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(new[] { row }.ToAsyncEnumerable(), fields, output, CancellationToken.None).ConfigureAwait(false);
        output.Position = 0;
        var actual = await Parquet.ReadAsync(output, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return actual[Amount] is Money && actual[Wide] is ExactDecimal wide && wide.ToString() == WideText && actual[Stamp] is DateTime { Kind: DateTimeKind.Utc } read && read == stamp
            && actual[Tags] is System.Collections.Immutable.ImmutableArray<object?> tags && tags is ["a", null];
    }

    /// <summary>Round trips a value and a null through the Arrow IPC stream and file formats.</summary>
    /// <returns>Whether both formats read back unchanged.</returns>
    private static async Task<bool> CheckArrowAsync()
    {
        var schema = new Dictionary<string, Type> { [Value] = typeof(long) };
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Value] = long.MinValue }, new Dictionary<string, object?>()];
        await using var stream = new MemoryStream();
        await using var file = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None).ConfigureAwait(false);
        _ = await ArrowIpc.WriteFileAsync(rows.ToAsyncEnumerable(), schema, file, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        file.Position = 0;
        var fromStream = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        var fromFile = await ArrowIpc.ReadFileAsync(file, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return fromStream is [{ } first, { } second] && first[Value] is long.MinValue && second[Value] is null
            && fromFile is [{ } fileFirst, { } fileSecond] && fileFirst[Value] is long.MinValue && fileSecond[Value] is null
            && await CheckRetainedExportAsync(stream).ConfigureAwait(false)
            && await CheckBoundedImportAsync(stream, file).ConfigureAwait(false);
    }

    /// <summary>Verifies that a late framing limit prevents publication and both exact budgets commit once.</summary>
    /// <param name="stream">Two-row IPC stream.</param>
    /// <param name="file">Two-row IPC file.</param>
    /// <returns>Whether both imports preserved the integer and the null.</returns>
    private static async Task<bool> CheckBoundedImportAsync(MemoryStream stream, MemoryStream file)
    {
        const int rows = 2;
        var token = CancellationToken.None;
        var target = new Table<int, (int Index, long? Number)>(static item => item.Index);
        stream.Position = 0;
        try
        {
            _ = await target.InsertArrowStreamAsync(stream, new(stream.Length - 1, rows, rows), Project, token).ConfigureAwait(false);
            return false;
        }
        catch (InvalidDataException) when (target.Version == 0 && target.Current.Rows.IsEmpty)
        {
            // The end marker exceeded the limit after both rows were decoded.
        }

        stream.Position = 0;
        file.Position = 0;
        var other = new Table<int, (int Index, long? Number)>(static item => item.Index);
        var streamVersion = await target.InsertArrowStreamAsync(stream, new(stream.Length, rows, rows), Project, token).ConfigureAwait(false);
        var fileVersion = await other.InsertArrowFileAsync(file, new(file.Length, rows, rows), Project, token).ConfigureAwait(false);
        return streamVersion == 1 && fileVersion == 1 && Matches(target.Current) && Matches(other.Current);

        static (int Index, long? Number) Project(ArrowManagedBatch batch, int row) => (row, (long?)batch.GetValue(row, 0));

        static bool Matches(Table<int, (int Index, long? Number)>.Snapshot snapshot) =>
            snapshot.Rows.Count == rows && snapshot.Rows[0].Number == long.MinValue && snapshot.Rows[1].Number is null;
    }

    /// <summary>Reads a retained stream after early enumeration exit and disposal of the original handle.</summary>
    /// <param name="stream">Two-row source stream.</param>
    /// <returns>Whether the retained stream contains exactly the first row.</returns>
    private static async Task<bool> CheckRetainedExportAsync(MemoryStream stream)
    {
        const int maxBytes = 4096;
        var token = CancellationToken.None;
        stream.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(stream, token).SingleAsync(token).ConfigureAwait(false);
        var exports = ArrowIpc.ExportBatchesAsync(batch, 1, maxBytes, MemoryPool<byte>.Shared, token);
        ArrowExportBatch retained;
        using (var first = await exports.FirstAsync(token).ConfigureAwait(false))
        {
            retained = first.Retain();
        }

        using (retained)
        {
            await using var input = new MemoryStream(retained.Memory.ToArray(), false);
            var row = await ArrowIpc.ReadStreamAsync(input, token).SingleAsync(token).ConfigureAwait(false);
            return retained.RowCount == 1 && input.Length <= maxBytes && row[Value] is long.MinValue;
        }
    }
}
