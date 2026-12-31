// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Conservative flat integer page-index elimination.</summary>
public static partial class Parquet
{
    /// <summary>Private metadata slot, outside the compact field ID domain.</summary>
    private const int PageSelectionKey = -336;

    /// <summary>Maximum allocation for one optional page index.</summary>
    private const int MaximumPageIndexBytes = 4_194_304;

    /// <summary>Maximum header prefix read while verifying indexed page row boundaries.</summary>
    private const int PageIndexHeaderPrefix = 256;

    /// <summary>Tests the original physical row ordinal without renumbering retained rows.</summary>
    /// <param name="group">Row group metadata.</param>
    /// <param name="row">Physical group row ordinal.</param>
    /// <returns>Whether an index proved this row cannot satisfy the predicate.</returns>
    private static bool PageExcluded(Dictionary<int, object> group, int row) =>
        group.GetValueOrDefault(PageSelectionKey) is bool[] excluded && excluded[row];

    /// <summary>Counts complete data pages eliminated by the current group's indexes.</summary>
    /// <param name="group">Row group metadata.</param>
    /// <returns>Number of excluded pages across indexed columns.</returns>
    private static long PageSkipCount(Dictionary<int, object> group)
    {
        long result = 0;
        foreach (var value in ReadList(group, 1))
        {
            if (ReadStruct(value).GetValueOrDefault(PageSelectionKey) is List<ParquetPageSkip> pages)
            {
                result += pages.Count;
            }
        }

        return result;
    }

    /// <summary>Reports page elimination after optional index validation.</summary>
    /// <param name="options">Optional diagnostic callbacks.</param>
    /// <param name="index">Group ordinal.</param>
    /// <param name="group">Planned row group.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void ObserveSkippedPages(ParquetScanOptions? options, int index, Dictionary<int, object> group) =>
        options?.PagesSkipped?.Invoke(index, PageSkipCount(group));

    /// <summary>Loads optional indexes and records only independently proven exclusions.</summary>
    /// <param name="source">Caller-owned seekable file.</param>
    /// <param name="footerStart">End of the data region.</param>
    /// <param name="group">Validated row group.</param>
    /// <param name="schema">Flat schema.</param>
    /// <param name="filter">Complete predicate exclusion proof.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Completion task.</returns>
    private static async ValueTask PlanPageExclusionsAsync(
        Stream source,
        long footerStart,
        Dictionary<int, object> group,
        List<object> schema,
        Func<Dictionary<int, object>, bool> filter,
        CancellationToken token)
    {
        var chunks = ReadList(group, 1);
        var rows = ReadNumber(group, ReadValue3);
        if (rows == 0)
        {
            return;
        }

        bool[]? excluded = null;
        for (var column = 0; column < chunks.Count; column++)
        {
            var field = ReadStruct(schema[column + 1]);
            if (!PruningField(field))
            {
                continue;
            }

            var chunk = ReadStruct(chunks[column]);
            var pages = await TryPageExclusionsAsync(source, footerStart, group, column, filter, token).ConfigureAwait(false);
            if (pages is not { Count: > 0 })
            {
                continue;
            }

            excluded ??= new bool[(int)rows];
            chunk[PageSelectionKey] = pages;
            foreach (var page in pages)
            {
                Array.Fill(excluded, true, page.FirstRow, page.Rows);
            }
        }

        if (excluded is not null)
        {
            group[PageSelectionKey] = excluded;
        }
    }

    /// <summary>Reads indexes atomically, falling back when any optional metadata is damaged.</summary>
    /// <param name="source">Input file.</param>
    /// <param name="footerStart">End of payload region.</param>
    /// <param name="group">Group metadata.</param>
    /// <param name="column">Column ordinal.</param>
    /// <param name="filter">Complete conservative predicate.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Excluded pages or null for a full column read.</returns>
    private static async ValueTask<List<ParquetPageSkip>?> TryPageExclusionsAsync(
        Stream source,
        long footerStart,
        Dictionary<int, object> group,
        int column,
        Func<Dictionary<int, object>, bool> filter,
        CancellationToken token)
    {
        try
        {
            var chunks = ReadList(group, 1);
            var chunk = ReadStruct(chunks[column]);
            if (chunk.ContainsKey(1) || chunk.ContainsKey(ReadValue8) || GetEncryptedColumn(chunk) is not null)
            {
                return null;
            }

            var columnIndex = await ReadOptionalPageIndexAsync(source, chunk, ReadValue6, ReadValue7, footerStart, token).ConfigureAwait(false);
            var offsetIndex = await ReadOptionalPageIndexAsync(source, chunk, ReadValue4, ReadValue5, footerStart, token).ConfigureAwait(false);
            return columnIndex is null || offsetIndex is null
                ? null
                : await ValidatePageExclusionsAsync(source, footerStart, group, column, (columnIndex, offsetIndex), filter, token).ConfigureAwait(false);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    /// <summary>Reads one bounded optional compact index.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="chunk">Column chunk metadata.</param>
    /// <param name="offsetField">Index offset field.</param>
    /// <param name="lengthField">Index length field.</param>
    /// <param name="footerStart">End of data region.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Parsed optional index.</returns>
    private static async ValueTask<Dictionary<int, object>?> ReadOptionalPageIndexAsync(
        Stream source,
        Dictionary<int, object> chunk,
        int offsetField,
        int lengthField,
        long footerStart,
        CancellationToken token)
    {
        if (!chunk.ContainsKey(offsetField) || !chunk.ContainsKey(lengthField))
        {
            return null;
        }

        var start = ReadNumber(chunk, offsetField);
        var length = ReadNumber(chunk, lengthField);
        if (start < ReadValue4 || length is <= 0 or > MaximumPageIndexBytes || start > footerStart || length > footerStart - start)
        {
            return null;
        }

        var data = new byte[(int)length];
        source.Position = start;
        await source.ReadExactlyAsync(data, token).ConfigureAwait(false);
        var cursor = 0;
        var result = ParquetCompact.Read(data, ref cursor);
        return cursor == data.Length ? result : null;
    }

    /// <summary>Validates every page boundary before publishing any exclusions.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="footerStart">End of data region.</param>
    /// <param name="group">Original group.</param>
    /// <param name="column">Flat column ordinal.</param>
    /// <param name="indexes">Column bounds and physical page locations.</param>
    /// <param name="filter">Complete predicate proof.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Verified excluded page spans.</returns>
    private static async ValueTask<List<ParquetPageSkip>?> ValidatePageExclusionsAsync(
        Stream source,
        long footerStart,
        Dictionary<int, object> group,
        int column,
        (Dictionary<int, object> Column, Dictionary<int, object> Offset) indexes,
        Func<Dictionary<int, object>, bool> filter,
        CancellationToken token)
    {
        var locations = ReadList(indexes.Offset, 1);
        var nulls = ReadList(indexes.Column, 1);
        var minima = ReadList(indexes.Column, ReadValue2);
        var maxima = ReadList(indexes.Column, ReadValue3);
        var chunks = ReadList(group, 1);
        var chunk = ReadStruct(chunks[column]);
        var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
        var (start, size) = ReadChunkBounds(detail, footerStart);
        var rows = ReadNumber(group, ReadValue3);
        if (!PageIndexDimensions(indexes.Column, locations.Count, rows, (nulls, minima.Count, maxima.Count)))
        {
            return null;
        }

        var result = new List<ParquetPageSkip>();
        var previousEnd = ReadNumber(detail, ReadDataOffsetField);
        for (var index = 0; index < locations.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var location = ReadStruct(locations[index]);
            var offset = ReadNumber(location, 1);
            var length = ReadNumber(location, ReadValue2);
            var first = ReadNumber(location, ReadValue3);
            var next = index + 1 < locations.Count ? ReadNumber(ReadStruct(locations[index + 1]), ReadValue3) : rows;
            if (!PageIndexRange((offset, length), (start, size, previousEnd))
                || !PageIndexRows((first, next), rows, index))
            {
                return null;
            }

            previousEnd = offset + length;
            if (!await PageIndexHeaderAsync(source, (offset, length, next - first), token).ConfigureAwait(false))
            {
                return null;
            }

            if (nulls[index] is false && filter(PageIndexGroup(group, column, (minima[index], maxima[index]))))
            {
                result.Add(new((int)(offset - start), (int)length, (int)first, (int)(next - first)));
            }
        }

        return previousEnd == start + size ? result : null;
    }

    /// <summary>Requires consistent index vector lengths and valid boundary ordering.</summary>
    /// <param name="index">Column index.</param>
    /// <param name="count">Page location count.</param>
    /// <param name="rows">Group row count.</param>
    /// <param name="vectors">Null, minimum and maximum vector lengths.</param>
    /// <returns>Whether the vectors are consistent.</returns>
    private static bool PageIndexDimensions(Dictionary<int, object> index, int count, long rows, (List<object> Nulls, int Minima, int Maxima) vectors) =>
        ReadNumber(index, ReadValue4) is >= 0 and <= ReadValue2 && count > 0 && count <= rows
        && vectors.Nulls.Count == count && vectors.Minima == count && vectors.Maxima == count && vectors.Nulls.TrueForAll(static value => value is bool);

    /// <summary>Requires consecutive page ranges inside the validated chunk.</summary>
    /// <param name="page">Page offset and total byte length.</param>
    /// <param name="chunk">Chunk range and required next page offset.</param>
    /// <returns>Whether the range is safe.</returns>
    private static bool PageIndexRange((long Offset, long Length) page, (long Start, long Size, long Next) chunk) =>
        page.Offset == chunk.Next && page.Offset >= chunk.Start && page.Length > 0
        && page.Offset <= chunk.Start + chunk.Size && page.Length <= chunk.Start + chunk.Size - page.Offset;

    /// <summary>Requires increasing flat row boundaries beginning at zero.</summary>
    /// <param name="range">First and exclusive final row.</param>
    /// <param name="rows">Group row count.</param>
    /// <param name="index">Page ordinal.</param>
    /// <returns>Whether the rows are safe.</returns>
    private static bool PageIndexRows((long First, long Next) range, long rows, int index) =>
        range.First >= 0 && (index != 0 || range.First == 0) && range.Next > range.First && range.Next <= rows;

    /// <summary>Checks indexed row counts against actual page headers without decoding payloads.</summary>
    /// <param name="source">Input file.</param>
    /// <param name="location">Verified byte range and expected value count.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Whether the page header agrees with the index.</returns>
    private static async ValueTask<bool> PageIndexHeaderAsync(Stream source, (long Offset, long Length, long Rows) location, CancellationToken token)
    {
        var prefix = new byte[(int)Math.Min(location.Length, PageIndexHeaderPrefix)];
        source.Position = location.Offset;
        await source.ReadExactlyAsync(prefix, token).ConfigureAwait(false);
        var cursor = 0;
        var header = ParquetCompact.Read(prefix, ref cursor);
        var kind = ReadNumber(header, 1);
        var page = ReadStruct(header.GetValueOrDefault(kind == 0 ? ReadValue5 : ReadValue8));
        return kind is 0 or ReadValue3 && ReadNumber(page, 1) == location.Rows
            && ReadNumber(header, ReadValue3) == location.Length - cursor;
    }

    /// <summary>Builds an independent group proof with one page's exact signed integer bounds.</summary>
    /// <param name="group">Original group.</param>
    /// <param name="column">Column ordinal.</param>
    /// <param name="bounds">Page bounds in physical representation.</param>
    /// <returns>Isolated page proof metadata.</returns>
    private static Dictionary<int, object> PageIndexGroup(Dictionary<int, object> group, int column, (object Minimum, object Maximum) bounds)
    {
        var chunks = ReadList(group, 1);
        var chunk = ReadStruct(chunks[column]);
        var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
        var statistics = new Dictionary<int, object> { [ReadValue5] = bounds.Maximum, [ReadValue6] = bounds.Minimum, [ReadValue7] = true, [ReadValue8] = true };
        var pageDetail = new Dictionary<int, object>(detail) { [ColumnStatisticsField] = statistics };
        var pageChunk = new Dictionary<int, object>(chunk) { [ReadValue3] = pageDetail };
        var pageChunks = new List<object>(chunks) { [column] = pageChunk };
        return new(group) { [1] = pageChunks };
    }
}
