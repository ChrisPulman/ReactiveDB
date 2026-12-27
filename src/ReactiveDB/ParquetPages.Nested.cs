// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes nested physical column pages with aligned levels.</summary>
internal static partial class ParquetPages
{
    /// <summary>Decodes bounded nested pages, preserving null and repetition entries.</summary>
    /// <param name="data">Encoded column pages.</param>
    /// <param name="type">Physical type name.</param>
    /// <param name="width">Fixed byte array width.</param>
    /// <param name="codec">Compression identifier.</param>
    /// <param name="count">Encoded level pair count.</param>
    /// <param name="levels">Schema repetition and definition maxima.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Aligned repetition, definition and physical values.</returns>
    /// <exception cref="FormatException">Invalid nested pages.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static (uint[] Repetition, uint[] Definition, object?[] Values) DecodeNested(
        byte[] data,
        string type,
        int width,
        int codec,
        int count,
        (int MaxRepetition, int MaxDefinition) levels,
        CancellationToken token) =>
        DecodeNestedBounded(data, type, width, codec, (count, new ParquetReadBudget(null)), levels, token);

    /// <summary>Decodes nested pages against the remaining allowance for the entire read.</summary>
    /// <param name="data">Encoded column pages.</param>
    /// <param name="type">Physical type name.</param>
    /// <param name="width">Fixed byte array width.</param>
    /// <param name="codec">Compression identifier.</param>
    /// <param name="bounds">Encoded level pair count and shared read budget.</param>
    /// <param name="levels">Schema repetition and definition maxima.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Aligned repetition, definition and physical values.</returns>
    /// <exception cref="FormatException">Invalid nested pages.</exception>
    /// <exception cref="InvalidDataException">The input exceeds the read budget.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static (uint[] Repetition, uint[] Definition, object?[] Values) DecodeNestedBounded(
        byte[] data,
        string type,
        int width,
        int codec,
        (int Count, ParquetReadBudget Budget) bounds,
        (int MaxRepetition, int MaxDefinition) levels,
        CancellationToken token) =>
        DecodeNestedBounded(data, type, width, codec, (bounds.Count, bounds.Budget, null), levels, token);

    /// <summary>Decodes nested pages against the remaining allowance for the entire read.</summary>
    /// <param name="data">Encoded column pages.</param>
    /// <param name="type">Physical type name.</param>
    /// <param name="width">Fixed byte array width.</param>
    /// <param name="codec">Compression identifier.</param>
    /// <param name="bounds">Encoded level pair count and shared read budget.</param>
    /// <param name="levels">Schema repetition and definition maxima.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Aligned repetition, definition and physical values.</returns>
    /// <exception cref="FormatException">Invalid nested pages.</exception>
    /// <exception cref="InvalidDataException">The input exceeds the read budget.</exception>
    internal static (uint[] Repetition, uint[] Definition, object?[] Values) DecodeNestedBounded(
        byte[] data,
        string type,
        int width,
        int codec,
        (int Count, ParquetReadBudget Budget, ParquetEncryptedPages? Encryption) bounds,
        (int MaxRepetition, int MaxDefinition) levels,
        CancellationToken token)
    {
        var (count, budget, encryption) = bounds;
        ValidateNested(data, type, width, codec, count, levels);
        token.ThrowIfCancellationRequested();
        var repetitions = new List<uint>();
        var definitions = new List<uint>();
        var result = new List<object?>();
        object[]? dictionary = null;
        var offset = 0;
        var pageNumber = 0;
        try
        {
            while (offset < data.Length)
            {
                token.ThrowIfCancellationRequested();
                var (header, body, rawSize) = ReadPageBody(data, ref offset, pageNumber, budget, encryption);
                pageNumber++;
                var kind = Number(header, 1);
                if (kind == Tag2)
                {
                    dictionary = ReadDictionary(header, body, codec, rawSize, type, width, (dictionary, result.Count, budget));
                    continue;
                }

                var page = ReadPageHeader(header, kind, count - result.Count);
                var n = Number(page, 1);
                var (repetition, definition, values) = ReadNestedValues(page, body, kind, codec, rawSize, n, levels);
                ValidateNestedStart(result.Count, kind, n, repetition);
                var present = CountNested(definition, (uint)levels.MaxDefinition);
                if (kind == Tag3 && (Number(page, Tag2) != n - present || Number(page, Tag3) != CountNested(repetition, 0)))
                {
                    throw new FormatException("Page null or row count mismatch.");
                }

                var decoded = DecodeValues(page, kind, type, width, values, present, dictionary);
                AppendNested((repetitions, definitions, result), (repetition, definition, decoded), levels.MaxDefinition, token);
            }
        }
        catch (InvalidDataException exception) when (!budget.Exceeded)
        {
            throw new FormatException("Invalid nested page.", exception);
        }

        if (result.Count != count)
        {
            throw new FormatException("Column value count mismatch.");
        }

        return (repetitions.ToArray(), definitions.ToArray(), result.ToArray());
    }

    /// <summary>Reads separate level streams and the physical value payload.</summary>
    /// <param name="page">Page metadata.</param>
    /// <param name="body">Stored page payload.</param>
    /// <param name="kind">Page version identifier.</param>
    /// <param name="codec">Compression identifier.</param>
    /// <param name="rawSize">Expanded payload size.</param>
    /// <param name="count">Level count.</param>
    /// <param name="maxima">Schema maxima.</param>
    /// <returns>Levels and expanded physical values.</returns>
    /// <exception cref="FormatException">Invalid nested framing.</exception>
    private static (uint[] Repetition, uint[] Definition, byte[] Values) ReadNestedValues(
        Dictionary<int, object> page,
        byte[] body,
        int kind,
        int codec,
        int rawSize,
        int count,
        (int MaxRepetition, int MaxDefinition) maxima)
    {
        if (kind == 0)
        {
            if ((maxima.MaxRepetition > 0 && Number(page, Tag4) != Tag3) || (maxima.MaxDefinition > 0 && Number(page, Tag3) != Tag3))
            {
                throw new FormatException("Nested V1 levels require RLE.");
            }

            body = Expand(body, codec, rawSize);
            var levels = ParquetLevels.DecodeV1(body, count, maxima.MaxRepetition, maxima.MaxDefinition);
            return (levels.Repetition, levels.Definition, body[levels.Consumed..]);
        }

        var repetitionBytes = Number(page, Tag6);
        var definitionBytes = Number(page, Tag5);
        var nested = ParquetLevels.DecodeV2(body, count, maxima.MaxRepetition, maxima.MaxDefinition, repetitionBytes, definitionBytes);
        if (nested.Consumed > rawSize)
        {
            throw new FormatException("Level sections exceed expanded page.");
        }

        return (nested.Repetition, nested.Definition, Expand(body[nested.Consumed..], IsCompressed(page) ? codec : 0, rawSize - nested.Consumed));
    }

    /// <summary>Counts matching levels.</summary>
    /// <param name="levels">Decoded levels.</param>
    /// <param name="maximum">Matching value.</param>
    /// <returns>Matching count.</returns>
    private static int CountNested(uint[] levels, uint maximum)
    {
        var count = 0;
        foreach (var level in levels)
        {
            if (level == maximum)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Appends aligned entries.</summary>
    /// <param name="target">Output arrays.</param>
    /// <param name="source">Page arrays.</param>
    /// <param name="maximum">Maximum definition.</param>
    /// <param name="token">Cancellation token.</param>
    private static void AppendNested(
        (List<uint> Repetition, List<uint> Definition, List<object?> Values) target,
        (uint[] Repetition, uint[] Definition, object[] Values) source,
        int maximum,
        CancellationToken token)
    {
        var index = 0;
        for (var i = 0; i < source.Definition.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            target.Repetition.Add(source.Repetition[i]);
            target.Definition.Add(source.Definition[i]);
            var present = source.Definition[i] == maximum;
            target.Values.Add(present ? source.Values[index] : null);
            if (present)
            {
                index++;
            }
        }
    }

    /// <summary>Validates dimensions before allocation.</summary>
    /// <param name="data">Column bytes.</param>
    /// <param name="type">Physical type.</param>
    /// <param name="width">Fixed width.</param>
    /// <param name="codec">Codec identifier.</param>
    /// <param name="count">Pair count.</param>
    /// <param name="levels">Schema maxima.</param>
    /// <exception cref="FormatException">Invalid dimensions.</exception>
    private static void ValidateNested(byte[] data, string type, int width, int codec, int count, (int MaxRepetition, int MaxDefinition) levels)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(type);
        if (count is < 0 or > MaximumValues || !IsSupportedCodec(codec))
        {
            throw new FormatException("Invalid nested column dimensions.");
        }

        ValidateNestedType(type);
        if (type == "FIXED_LEN_BYTE_ARRAY" && width is <= 0 or > MaximumPageBytes)
        {
            throw new FormatException("Invalid nested physical width.");
        }

        const int maximumLevel = 64;
        if (levels.MaxRepetition < 0 || levels.MaxDefinition < levels.MaxRepetition || levels.MaxDefinition > maximumLevel)
        {
            throw new FormatException("Invalid nested schema maxima.");
        }
    }

    /// <summary>Validates physical types.</summary>
    /// <param name="type">Physical type.</param>
    /// <exception cref="FormatException">Invalid type.</exception>
    private static void ValidateNestedType(string type)
    {
        if (type is not ("BOOLEAN" or "INT32" or "INT64" or "INT96" or "FLOAT" or "DOUBLE" or "BYTE_ARRAY" or "FIXED_LEN_BYTE_ARRAY"))
        {
            throw new FormatException("Invalid nested physical type.");
        }
    }

    /// <summary>Reads and checks a bounded page payload.</summary>
    /// <param name="data">Column input.</param>
    /// <param name="offset">Current position.</param>
    /// <param name="pageNumber">Zero-based page number within this column chunk.</param>
    /// <param name="budget">Shared allowance for the current read.</param>
    /// <param name="encryption">Optional authenticated page framing.</param>
    /// <returns>Header, payload and validated expanded size.</returns>
    /// <exception cref="FormatException">Invalid sizes or checksum.</exception>
    /// <exception cref="InvalidDataException">The expanded page exceeds the read budget.</exception>
    private static (Dictionary<int, object> Header, byte[] Body, int RawSize) ReadPageBody(
        byte[] data,
        ref int offset,
        int pageNumber,
        ParquetReadBudget budget,
        ParquetEncryptedPages? encryption)
    {
        if (encryption is not null)
        {
            var page = encryption.Read(data, ref offset);
            budget.ConsumeBytes(page.RawSize);
            return page;
        }

        var pageOffset = offset;
        var header = ParquetCompact.Read(data, ref offset);
        var rawSize = Number(header, Tag2);
        var size = Number(header, Tag3);
        ValidateSize(rawSize, size, data.Length - offset);
        budget.ConsumeBytes(rawSize);
        var body = data.AsSpan(offset, size).ToArray();
        offset += size;
        if (header.ContainsKey(Tag4) && unchecked((uint)Number(header, Tag4)) != ParquetGzip.Checksum(body))
        {
            throw new FormatException($"Parquet checksum mismatch on page {pageNumber} at byte offset {pageOffset}.");
        }

        return (header, body, rawSize);
    }

    /// <summary>Checks page row boundaries.</summary>
    /// <param name="written">Entries already written.</param>
    /// <param name="kind">Page kind.</param>
    /// <param name="n">Page count.</param>
    /// <param name="repetition">Repetition levels.</param>
    /// <exception cref="FormatException">Illegal continuation.</exception>
    private static void ValidateNestedStart(int written, int kind, int n, uint[] repetition)
    {
        if ((written == 0 || kind == Tag3) && n > 0 && repetition[0] != 0)
        {
            throw new FormatException("Column begins with a continuation.");
        }
    }
}
