// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes flat physical column chunks.</summary>
internal static partial class ParquetPages
{
    /// <summary>Physical signed integer type.</summary>
    private const string Int32Type = "INT32";

    /// <summary>Parquet BYTE_STREAM_SPLIT encoding identifier.</summary>
    private const int ByteStreamSplitEncoding = 9;

    /// <summary>Adaptive lossless floating point encoding identifier.</summary>
    private const int AlpEncoding = 10;

    /// <summary>Wire format constant Tag2.</summary>
    private const int Tag2 = 2;

    /// <summary>Wire format constant Tag3.</summary>
    private const int Tag3 = 3;

    /// <summary>Wire format constant Tag4.</summary>
    private const int Tag4 = 4;

    /// <summary>Wire format constant Tag5.</summary>
    private const int Tag5 = 5;

    /// <summary>Wire format constant Tag6.</summary>
    private const int Tag6 = 6;

    /// <summary>Wire format constant Tag7.</summary>
    private const int Tag7 = 7;

    /// <summary>Wire format constant Tag8.</summary>
    private const int Tag8 = 8;

    /// <summary>Wire format constant MaximumValues.</summary>
    private const int MaximumValues = 16_777_216;

    /// <summary>Wire format constant MaximumPageBytes.</summary>
    private const int MaximumPageBytes = 67_108_864;

    /// <summary>Decode physical page data.</summary>
    /// <param name="data">The data value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="optional">The optional value.</param>
    /// <param name="codec">The codec value.</param>
    /// <param name="count">The count value.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object?[] Decode(byte[] data, string type, int width, bool optional, int codec, int count, CancellationToken token) =>
        DecodeBounded(data, type, width, optional, codec, (count, new ParquetReadBudget(null)), token);

    /// <summary>Decodes flat pages against a shared scan budget.</summary>
    /// <param name="data">The data value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="optional">The optional value.</param>
    /// <param name="codec">The codec value.</param>
    /// <param name="bounds">Expected physical value count and shared scan budget.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    /// <exception cref="InvalidDataException">A configured scan limit was exceeded.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object?[] DecodeBounded(byte[] data, string type, int width, bool optional, int codec, (int Count, ParquetReadBudget Budget) bounds, CancellationToken token) =>
        DecodeBounded(data, type, width, optional, codec, (bounds.Count, bounds.Budget, null), token);

    /// <summary>Decodes flat pages against a shared scan budget.</summary>
    /// <param name="data">The data value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="optional">The optional value.</param>
    /// <param name="codec">The codec value.</param>
    /// <param name="bounds">Expected physical value count and shared scan budget.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    /// <exception cref="InvalidDataException">A configured scan limit was exceeded.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object?[] DecodeBounded(
        byte[] data,
        string type,
        int width,
        bool optional,
        int codec,
        (int Count, ParquetReadBudget Budget, ParquetEncryptedPages? Encryption) bounds,
        CancellationToken token) =>
        DecodeBounded(data, type, width, optional, codec, (bounds.Count, bounds.Budget, bounds.Encryption, null), token);

    /// <summary>Decodes indexed flat pages while retaining original physical positions.</summary>
    /// <param name="data">Sparse chunk data.</param>
    /// <param name="type">Physical storage.</param>
    /// <param name="width">Fixed storage width.</param>
    /// <param name="optional">Whether null levels are present.</param>
    /// <param name="codec">Compression codec.</param>
    /// <param name="bounds">Expected values, budget, encryption and verified skipped pages.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Values in original physical row order.</returns>
    /// <exception cref="FormatException">An encoded page is invalid.</exception>
    /// <exception cref="InvalidDataException">A configured scan limit was exceeded.</exception>
    internal static object?[] DecodeBounded(
        byte[] data,
        string type,
        int width,
        bool optional,
        int codec,
        (int Count, ParquetReadBudget Budget, ParquetEncryptedPages? Encryption, IReadOnlyList<ParquetPageSkip>? Skipped) bounds,
        CancellationToken token)
    {
        try
        {
            return DecodeCore(data, type, width, optional, codec, bounds, token);
        }
        catch (InvalidDataException exception) when (!bounds.Budget.Exceeded)
        {
            throw new FormatException("Invalid encoded page.", exception);
        }
    }

    /// <summary>Decodes flat pages against a shared scan budget.</summary>
    /// <param name="data">The data value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="optional">The optional value.</param>
    /// <param name="codec">The codec value.</param>
    /// <param name="bounds">Expected physical value count and shared scan budget.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    /// <exception cref="InvalidDataException">A configured scan limit was exceeded.</exception>
    private static object?[] DecodeCore(
        byte[] data,
        string type,
        int width,
        bool optional,
        int codec,
        (int Count, ParquetReadBudget Budget, ParquetEncryptedPages? Encryption, IReadOnlyList<ParquetPageSkip>? Skipped) bounds,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(type);
        var (count, budget, encryption, skipped) = bounds;
        if (count is < 0 or > MaximumValues || !IsSupportedCodec(codec))
        {
            throw new FormatException("Invalid column parameters.");
        }

        var result = new List<object?>();
        object[]? dictionary = null;
        var offset = 0;
        var skipIndex = 0;
        for (var pageNumber = 0; offset < data.Length; pageNumber++)
        {
            token.ThrowIfCancellationRequested();
            if (SkipIndexedPage(skipped, ref skipIndex, ref offset, result))
            {
                continue;
            }

            var (header, body, rawSize) = ReadPageBody(data, ref offset, pageNumber, budget, encryption);
            var kind = Number(header, 1);

            if (kind == Tag2)
            {
                dictionary = ReadDictionary(header, body, codec, rawSize, type, width, (dictionary, result.Count, budget));
                continue;
            }

            var page = ReadPageHeader(header, kind, count - result.Count);
            var n = Number(page, 1);
            var (levels, values) = ReadValues(page, body, kind, codec, rawSize, optional, n);
            var decoded = DecodeValues(page, kind, type, width, values, CountPresent(levels, n), dictionary);
            Append(result, levels, decoded, n);
        }

        if (result.Count != count)
        {
            throw new FormatException("Column value count mismatch.");
        }

        return result.ToArray();
    }

    /// <summary>Advances over one verified excluded page without decoding its body.</summary>
    /// <param name="skipped">Verified excluded pages.</param>
    /// <param name="index">Next skipped page.</param>
    /// <param name="offset">Original chunk cursor.</param>
    /// <param name="result">Original row slots.</param>
    /// <returns>Whether the cursor advanced.</returns>
    private static bool SkipIndexedPage(IReadOnlyList<ParquetPageSkip>? skipped, ref int index, ref int offset, List<object?> result)
    {
        if (skipped is null || index >= skipped.Count || skipped[index].Offset != offset)
        {
            return false;
        }

        var skip = skipped[index];
        index++;
        for (var row = 0; row < skip.Rows; row++)
        {
            result.Add(null);
        }

        offset += skip.Length;
        return true;
    }

    /// <summary>Number physical page data.</summary>
    /// <param name="fields">The fields value.</param>
    /// <param name="key">The key value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static int Number(Dictionary<int, object> fields, int key) =>
    fields.TryGetValue(key, out var value) && value is int number ? number : throw new FormatException("Missing integer field.");

    /// <summary>Structure physical page data.</summary>
    /// <param name="fields">The fields value.</param>
    /// <param name="key">The key value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static Dictionary<int, object> Structure(Dictionary<int, object> fields, int key) =>
    fields.TryGetValue(key, out var value) && value is Dictionary<int, object> nested ? nested : throw new FormatException("Missing page header.");

    /// <summary>Expand physical page data.</summary>
    /// <param name="data">The data value.</param>
    /// <param name="codec">The codec value.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static byte[] Expand(byte[] data, int codec, int expected)
    {
        var compressed = codec switch
        {
            Tag2 => ParquetGzip.Decompress, Tag4 => ParquetBrotli.Decompress, Tag6 => ParquetZstandard.Decompress,
            ParquetLegacyLz4.Codec => ParquetLegacyLz4.Decompress, Tag7 => ParquetLz4.Decompress, _ => (Func<byte[], int, byte[]>)ParquetSnappy.Decompress
        };
        var expanded = codec == 0 || (data.Length == 0 && expected == 0) ? data : compressed(data, expected);
        return expanded.Length == expected ? expanded : throw new FormatException("Page length mismatch.");
    }

    /// <summary>Checks supported compression identifiers.</summary>
    /// <param name="codec">Compression identifier.</param>
    /// <returns>Whether the codec can be decoded.</returns>
    private static bool IsSupportedCodec(int codec) => codec is 0 or 1 or Tag2 or Tag4 or ParquetLegacyLz4.Codec or Tag6 or Tag7;

    /// <summary>Reads dictionary values.</summary>
    /// <param name="header">The header value.</param>
    /// <param name="body">The body value.</param>
    /// <param name="codec">The codec value.</param>
    /// <param name="rawSize">The rawSize value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="state">Existing dictionary, written count and shared scan budget.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static object[] ReadDictionary(
        Dictionary<int, object> header,
        byte[] body,
        int codec,
        int rawSize,
        string type,
        int width,
        (object[]? Dictionary, int Written, ParquetReadBudget Budget) state)
    {
        if (state.Dictionary is not null || state.Written != 0)
        {
            throw new FormatException("Misplaced dictionary.");
        }

        var dh = Structure(header, Tag7);
        if (Number(dh, Tag2) is not (0 or Tag2))
        {
            throw new FormatException("Invalid dictionary encoding.");
        }

        var count = Number(dh, 1);
        if (count is < 0 or > MaximumValues)
        {
            throw new FormatException("Invalid dictionary count.");
        }

        state.Budget.ConsumeValues(count);
        return ParquetPlain.Decode(type, Expand(body, codec, rawSize), count, width);
    }

    /// <summary>Reads levels and encoded values.</summary>
    /// <param name="page">The page value.</param>
    /// <param name="body">The body value.</param>
    /// <param name="kind">The kind value.</param>
    /// <param name="codec">The codec value.</param>
    /// <param name="rawSize">The rawSize value.</param>
    /// <param name="optional">The optional value.</param>
    /// <param name="n">The n value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static (uint[]? Levels, byte[] Values) ReadValues(Dictionary<int, object> page, byte[] body, int kind, int codec, int rawSize, bool optional, int n)
    {
        if (kind == 0)
        {
            return ReadV1(page, Expand(body, codec, rawSize), optional, n);
        }

        var definitions = Number(page, Tag5);
        ValidateV2Levels(page, body.Length, rawSize, optional, definitions);
        var repetitions = Number(page, Tag6);
        if (repetitions != 0)
        {
            _ = ParquetRle.Decode(body[..repetitions], 0, n);
        }

        var levelEnd = repetitions + definitions;
        var levels = optional ? ParquetRle.Decode(body[repetitions..levelEnd], 1, n) : null;
        var compressed = IsCompressed(page);
        return (levels, Expand(body[levelEnd..], compressed ? codec : 0, rawSize - levelEnd));
    }

    /// <summary>Reads the encoding from the appropriate data page header.</summary>
    /// <param name="page">Data page header.</param>
    /// <param name="kind">Page version.</param>
    /// <returns>The value encoding identifier.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int ValueEncoding(Dictionary<int, object> page, int kind) => Number(page, kind == 0 ? Tag2 : Tag4);

    /// <summary>Decodes physical values.</summary>
    /// <param name="page">The page value.</param>
    /// <param name="kind">The kind value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="values">The values value.</param>
    /// <param name="present">The present value.</param>
    /// <param name="dictionary">The dictionary value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static object[] DecodeValues(Dictionary<int, object> page, int kind, string type, int width, byte[] values, int present, object[]? dictionary)
    {
        var encoding = ValueEncoding(page, kind);
        object[] decoded;
        if (encoding == 0)
        {
            decoded = ParquetPlain.Decode(type, values, present, width);
        }
        else if (encoding == Tag3 && type == "BOOLEAN")
        {
            decoded = DecodeBooleans(values, present);
        }
        else if (encoding == Tag5)
        {
            decoded = DecodeDelta(type, values, present);
        }
        else if (encoding is Tag6 or Tag7)
        {
            decoded = ParquetDeltaBytes.Decode(type, values, present, width, encoding == Tag7);
        }
        else if (encoding == ByteStreamSplitEncoding)
        {
            decoded = ParquetByteStreamSplit.Decode(type, values, present, width);
        }
        else if (encoding == AlpEncoding)
        {
            decoded = ParquetAlp.Decode(type, values, present);
        }
        else if (IsDictionaryEncoding(encoding, dictionary, values))
        {
            decoded = DecodeDictionary(values, present, dictionary!);
        }
        else
        {
            throw new FormatException("Unsupported value encoding.");
        }

        return decoded;
    }

    /// <summary>Decodes length-prefixed boolean hybrid values.</summary>
    /// <param name="values">Framed encoded values.</param>
    /// <param name="present">Defined value count.</param>
    /// <returns>Boxed booleans.</returns>
    private static object[] DecodeBooleans(byte[] values, int present)
    {
        var bits = ParquetRle.Decode(values, 1, present, true);
        var decoded = new object[present];
        for (var i = 0; i < present; i++)
        {
            decoded[i] = bits[i] != 0;
        }

        return decoded;
    }

    /// <summary>Checks dictionary prerequisites.</summary>
    /// <param name="encoding">The encoding input.</param>
    /// <param name="dictionary">The dictionary input.</param>
    /// <param name="values">The values input.</param>
    /// <returns>Whether dictionary decoding applies.</returns>
    private static bool IsDictionaryEncoding(int encoding, object[]? dictionary, byte[] values) => encoding is Tag2 or Tag8 && dictionary is not null && values.Length > 0;

    /// <summary>Resolves dictionary indices.</summary>
    /// <param name="values">Encoded indices.</param>
    /// <param name="present">Value count.</param>
    /// <param name="dictionary">Dictionary values.</param>
    /// <returns>Physical values.</returns>
    /// <exception cref="FormatException">Invalid dictionary index or index width.</exception>
    private static object[] DecodeDictionary(byte[] values, int present, object[] dictionary)
    {
        const int maximumWidth = 32;
        if (values[0] > maximumWidth)
        {
            throw new FormatException("Invalid dictionary index width.");
        }

        var indices = ParquetRle.Decode(values[1..], values[0], present);
        var decoded = new object[present];
        for (var i = 0; i < present; i++)
        {
            if (indices[i] >= dictionary.Length)
            {
                throw new FormatException("Dictionary index out of range.");
            }

            decoded[i] = dictionary[indices[i]];
        }

        return decoded;
    }

    /// <summary>Decodes an integer delta stream with exact page boundaries.</summary>
    /// <param name="type">Physical type.</param>
    /// <param name="values">Encoded bytes.</param>
    /// <param name="present">Defined value count.</param>
    /// <returns>Boxed physical values.</returns>
    /// <exception cref="FormatException">Invalid delta page.</exception>
    private static object[] DecodeDelta(string type, byte[] values, int present)
    {
        if (type is not (Int32Type or "INT64"))
        {
            throw new FormatException("Delta encoding requires integers.");
        }

        var integers = ParquetDeltaBinary.Decode(values, out var consumed, type == Int32Type, present);
        if (consumed != values.Length || integers.Length != present)
        {
            throw new FormatException("Delta page length mismatch.");
        }

        var result = new object[present];
        for (var i = 0; i < present; i++)
        {
            result[i] = type == Int32Type ? (object)(int)integers[i] : integers[i];
        }

        return result;
    }

    /// <summary>Appends physical values with nulls.</summary>
    /// <param name="result">The result value.</param>
    /// <param name="levels">The levels value.</param>
    /// <param name="decoded">The decoded value.</param>
    /// <param name="n">The n value.</param>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static void Append(List<object?> result, uint[]? levels, object[] decoded, int n)
    {
        var index = 0;
        for (var i = 0; i < n; i++)
        {
            var hasValue = levels is null || levels[i] == 1;
            result.Add(hasValue ? decoded[index] : null);
            if (hasValue)
            {
                index++;
            }
        }
    }

    /// <summary>Counts defined values.</summary>
    /// <param name="levels">The levels value.</param>
    /// <param name="n">The n value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static int CountPresent(uint[]? levels, int n)
    {
        if (levels is null)
        {
            return n;
        }

        var present = 0;
        foreach (var level in levels)
        {
            if (level == 1)
            {
                present++;
            }
        }

        return present;
    }

    /// <summary>Validates a data page header.</summary>
    /// <param name="header">The header value.</param>
    /// <param name="kind">The kind value.</param>
    /// <param name="remaining">The remaining value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static Dictionary<int, object> ReadPageHeader(Dictionary<int, object> header, int kind, int remaining)
    {
        if (kind is not (0 or Tag3))
        {
            throw new FormatException("Unsupported page type.");
        }

        var page = Structure(header, kind == 0 ? Tag5 : Tag8);
        var n = Number(page, 1);
        if (n < 0 || n > remaining)
        {
            throw new FormatException("Invalid value count.");
        }

        return page;
    }

    /// <summary>Reads v1 definition levels.</summary>
    /// <param name="page">The page value.</param>
    /// <param name="body">The body value.</param>
    /// <param name="optional">The optional value.</param>
    /// <param name="n">The n value.</param>
    /// <returns>The decoded result.</returns>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static (uint[]? Levels, byte[] Values) ReadV1(Dictionary<int, object> page, byte[] body, bool optional, int n)
    {
        if (!optional)
        {
            return (null, body);
        }

        if (Number(page, Tag3) != Tag3 || body.Length < Tag4)
        {
            throw new FormatException("Invalid definition levels.");
        }

        var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(body);
        if (length < 0 || length > body.Length - Tag4)
        {
            throw new FormatException("Invalid level length.");
        }

        var start = length + Tag4;
        return (ParquetRle.Decode(body[..start], 1, n, true), body[start..]);
    }

    /// <summary>Validates v2 level lengths.</summary>
    /// <param name="page">The page value.</param>
    /// <param name="size">The size value.</param>
    /// <param name="rawSize">The rawSize value.</param>
    /// <param name="optional">The optional value.</param>
    /// <param name="definitions">The definitions value.</param>
    /// <exception cref="FormatException">Invalid page data.</exception>
    private static void ValidateV2Levels(Dictionary<int, object> page, int size, int rawSize, bool optional, int definitions)
    {
        var repetitions = Number(page, Tag6);
        if (repetitions < 0 || repetitions > size || repetitions > rawSize || definitions < 0
            || definitions > size - repetitions || definitions > rawSize - repetitions || (!optional && definitions != 0))
        {
            throw new FormatException("Invalid v2 levels.");
        }
    }

    /// <summary>Validates page allocation bounds.</summary>
    /// <param name="rawSize">Uncompressed length.</param>
    /// <param name="size">Compressed length.</param>
    /// <param name="remaining">Remaining input.</param>
    /// <exception cref="FormatException">Invalid size.</exception>
    private static void ValidateSize(int rawSize, int size, int remaining)
    {
        if (rawSize is < 0 or > MaximumPageBytes || size is < 0 or > MaximumPageBytes || size > remaining)
        {
            throw new FormatException("Invalid page size.");
        }
    }

    /// <summary>Reads the optional compression flag.</summary>
    /// <param name="page">Page metadata.</param>
    /// <returns>Whether values are compressed.</returns>
    /// <exception cref="FormatException">Invalid flag type.</exception>
    private static bool IsCompressed(Dictionary<int, object> page)
    {
        if (!page.TryGetValue(Tag7, out var flag))
        {
            return true;
        }

        return flag is bool compressed ? compressed : throw new FormatException("Invalid compression flag.");
    }
}
