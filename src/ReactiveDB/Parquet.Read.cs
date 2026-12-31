// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads flat Parquet tables from caller-owned streams.</summary>
public static partial class Parquet
{
    /// <summary>Parquet wire format constant.</summary>
    private const int ReadLogicalTypeField = 10;

    /// <summary>Maximum footer allocation: 64 MiB.</summary>
    private const int ReadMaximumFooterBytes = 67_108_864;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadDictionaryOffsetField = 11;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadMinimumFileBytes = 12;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadMaximumGroupRows = 16_777_216;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadConvertedInt32 = 17;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadConvertedInt64 = 18;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadValue2 = 2;

    /// <summary>Maximum column chunk allocation: 256 MiB.</summary>
    private const int ReadMaximumChunkBytes = 268_435_456;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadValue3 = 3;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadInt32Bits = 32;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadValue4 = 4;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadValue5 = 5;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadValue6 = 6;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadInt64Bits = 64;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadMaximumSchemaElements = 65_536;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadValue7 = 7;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadValue8 = 8;

    /// <summary>Parquet wire format constant.</summary>
    private const int ReadDataOffsetField = 9;

    /// <summary>Rejects malformed text without allocating a decoder for each value.</summary>
    private static readonly UTF8Encoding ReadUtf8 = new(false, true);

    /// <summary>Reads rows from a caller-owned, seekable Parquet stream.</summary>
    /// <param name="source">The readable, seekable stream, which remains open.</param>
    /// <param name="cancellationToken">The token used to cancel reading and enumeration.</param>
    /// <returns>Rows in file order, keyed by column name.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable or not seekable.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Stream source, CancellationToken cancellationToken) =>
        ReadCore(source, null, cancellationToken);

    /// <summary>Reads rows under a fresh set of limits on every enumeration.</summary>
    /// <param name="source">Caller-owned, readable, seekable input.</param>
    /// <param name="limits">File and selected row group decode limits.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Decoded rows in file order.</returns>
    /// <exception cref="ArgumentNullException">The input or limits are null.</exception>
    /// <exception cref="ArgumentException">The input is unreadable or not seekable.</exception>
    /// <exception cref="InvalidDataException">Enumeration exceeded a configured limit.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Stream source, ParquetReadLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return ReadCore(source, limits, cancellationToken);
    }

    /// <summary>Reads a Parquet file using host-provided encryption credentials.</summary>
    /// <param name="source">Caller-owned, readable, seekable input.</param>
    /// <param name="encryption">Encryption credentials and optional expected file identity.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Authenticated rows in file order.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadEncryptedAsync(
        Stream source,
        ParquetEncryptionReadOptions encryption,
        CancellationToken cancellationToken)
    {
        ValidateReadSource(source);
        ArgumentNullException.ThrowIfNull(encryption);
        return ReadRowsAsync(source, cancellationToken, options: (null, encryption));
    }

    /// <summary>Reads a Parquet file using host-provided encryption credentials and decode limits.</summary>
    /// <param name="source">Caller-owned, readable, seekable input.</param>
    /// <param name="limits">File and selected row group decode limits.</param>
    /// <param name="encryption">Encryption credentials and optional expected file identity.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Authenticated rows in file order.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadEncryptedAsync(
        Stream source,
        ParquetReadLimits limits,
        ParquetEncryptionReadOptions encryption,
        CancellationToken cancellationToken)
    {
        ValidateReadSource(source);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(encryption);
        return ReadRowsAsync(source, cancellationToken, options: (limits, encryption));
    }

    /// <summary>Validates a column chunk before allocating its buffer.</summary>
    /// <param name="detail">Column metadata.</param>
    /// <param name="footerStart">The end of the data region.</param>
    /// <returns>The chunk offset and byte count.</returns>
    /// <exception cref="FormatException">The chunk crosses the data region.</exception>
    internal static (long Start, long Size) ReadChunkBounds(Dictionary<int, object> detail, long footerStart)
    {
        var start = ReadNumber(detail, ReadDataOffsetField);
        if (detail.ContainsKey(ReadDictionaryOffsetField))
        {
            var dictionaryOffset = ReadNumber(detail, ReadDictionaryOffsetField);
            if (dictionaryOffset != 0)
            {
                start = start == 0 && ReadNumber(detail, ReadValue5) == 0 ? dictionaryOffset : Math.Min(start, dictionaryOffset);
            }
        }

        var size = ReadNumber(detail, ReadValue7);
        if (start < ReadValue4 || size < 0 || size > ReadMaximumChunkBytes || start > footerStart || size > footerStart - start)
        {
            throw new FormatException("Invalid column chunk bounds.");
        }

        return (start, size);
    }

    /// <summary>Validates the input before enumeration.</summary>
    /// <param name="source">Parquet stream.</param>
    /// <param name="limits">Optional decode limits.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>File rows.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The stream must be readable and seekable.</exception>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadCore(Stream source, ParquetReadLimits? limits, CancellationToken cancellationToken)
    {
        ValidateReadSource(source);
        return ReadRowsAsync(source, cancellationToken, options: (limits, null));
    }

    /// <summary>Requires a seekable input for footer discovery and column reads.</summary>
    /// <param name="source">Parquet input.</param>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be read or positioned.</exception>
    private static void ValidateReadSource(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }
    }

    /// <summary>Reads the footer once and prepares the physical layout for repeated groups.</summary>
    /// <param name="source">Input file.</param>
    /// <param name="limits">Optional decode limits.</param>
    /// <param name="token">Read cancellation.</param>
    /// <param name="encryption">Optional host-provided encryption credentials.</param>
    /// <param name="rawFutureLogical">Optional scan policy for future logical types.</param>
    /// <returns>Prepared metadata and row plan.</returns>
    private static async ValueTask<PreparedRead> PrepareReadAsync(
        Stream source,
        ParquetReadLimits? limits,
        CancellationToken token,
        ParquetEncryptionReadOptions? encryption = null,
        bool? rawFutureLogical = null)
    {
        token.ThrowIfCancellationRequested();
        var budget = new ParquetReadBudget(limits);
        budget.CheckFile(source.Length);
        var footer = await ReadFooterAsync(source, token, encryption).ConfigureAwait(false);
        return new(footer, ReadRowPlan(footer.Metadata, rawFutureLogical ?? limits?.ReadUnknownLogicalTypesAsPhysical, token), budget);
    }

    /// <summary>Enumerates validated row groups in file order.</summary>
    /// <param name="source">The readable, seekable stream, which remains open.</param>
    /// <param name="cancellationToken">The token used to cancel reading and enumeration.</param>
    /// <param name="scan">Optional scan pruning, virtual column name and flat projection.</param>
    /// <param name="projection">Optional nested field projection.</param>
    /// <param name="prepared">Optional scan prepared by SQL binding.</param>
    /// <param name="identifiers">Optional identifier projection aliases.</param>
    /// <param name="options">Optional read limits and host-provided encryption credentials.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRowsAsync(
        Stream source,
        [EnumeratorCancellation] CancellationToken cancellationToken,
        (Func<Dictionary<int, object>, ValueTask<bool>>? Exclude, string? FileRowNumber, int[]? FlatColumns) scan = default,
        NestedProjection? projection = null,
        PreparedRead? prepared = null,
        Dictionary<string, int>? identifiers = null,
        (ParquetReadLimits? Limits, ParquetEncryptionReadOptions? Encryption) options = default)
    {
        var context = prepared ?? await PrepareReadAsync(source, options.Limits, cancellationToken, options.Encryption).ConfigureAwait(false);
        var budget = context.Budget;
        var (metadata, footerStart) = context.Footer;
        var (schema, schemaRows, plan) = context.Layout;
        var (exclude, fileRowNumber, sqlColumns) = scan;
        await AuthenticateReadModulesAsync(source, metadata, footerStart, cancellationToken).ConfigureAwait(false);

        (projection, var flatProjection, var bindings) = PrepareIdentifierProjection(context, identifiers, projection, cancellationToken);

        long total = 0;
        foreach (var groupValue in ReadList(metadata, ReadValue4))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var group = ReadStruct(groupValue);
            var (rows, chunks) = ReadGroupDimensions(group, plan, schema.Count - 1);

            var firstRow = total;
            total = checked(total + rows);
            if (exclude is not null && await exclude(group).ConfigureAwait(false))
            {
                continue;
            }

            budget.ConsumeRows(rows);
            if (ReadNestedRows(plan, projection))
            {
                var rowNumber = firstRow;
                foreach (var nestedRow in await ReadNestedGroupAsync(source, schema, schemaRows, plan, chunks, (rows, footerStart, projection, budget), cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var projected = ProjectIdentifierRow(nestedRow, bindings, cancellationToken);
                    yield return AddNestedFileRowNumber(projected, fileRowNumber, rowNumber);
                    rowNumber++;
                }

                continue;
            }

            var (names, columns) = await ReadFlatColumnsAsync(source, schema, chunks, rows, (footerStart, budget), flatProjection ?? sqlColumns, cancellationToken).ConfigureAwait(false);
            (names, columns) = BindFlatColumns(names, columns, bindings);
            foreach (var row in ReadFlatGroupRows(group, (names, columns), (firstRow, rows, fileRowNumber), cancellationToken))
            {
                yield return row;
            }
        }

        if (total != ReadNumber(metadata, ReadValue3))
        {
            throw new FormatException("File row count mismatch.");
        }
    }

    /// <summary>Checks whether the scan needs to assemble nested values.</summary>
    /// <param name="plan">Physical layout.</param>
    /// <param name="projection">Selected leaves, when restricted.</param>
    /// <returns>Whether any nested leaves require decoding.</returns>
    private static bool ReadNestedRows([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] ParquetNestedPlan? plan, NestedProjection? projection) =>
        plan is not null && projection is not { Leaves.Count: 0 };

    /// <summary>Appends an optional virtual column to a nested row.</summary>
    /// <param name="row">Decoded row.</param>
    /// <param name="name">Virtual column name.</param>
    /// <param name="position">Physical position in the file.</param>
    /// <returns>The output row.</returns>
    private static IReadOnlyDictionary<string, object?> AddNestedFileRowNumber(IReadOnlyDictionary<string, object?> row, string? name, long position) =>
        name is null ? row : new Dictionary<string, object?>(row, StringComparer.Ordinal) { [name] = position };

    /// <summary>Emits retained rows at their original positions in a flat row group.</summary>
    /// <param name="group">Row group metadata and optional page pruning result.</param>
    /// <param name="decoded">Names and decoded columns.</param>
    /// <param name="range">File position, group length and optional virtual column name.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The retained rows in file order.</returns>
    private static IEnumerable<IReadOnlyDictionary<string, object?>> ReadFlatGroupRows(
        Dictionary<int, object> group,
        (string[] Names, object?[][] Columns) decoded,
        (long First, long Count, string? NumberName) range,
        CancellationToken token)
    {
        for (var index = 0; index < range.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            if (PageExcluded(group, index))
            {
                continue;
            }

            var row = ReadRow(decoded.Names, decoded.Columns, index);
            if (range.NumberName is { } numberName)
            {
                row.Add(numberName, range.First + index);
            }

            yield return row;
        }
    }

    /// <summary>Authenticates auxiliary modules when the footer is encrypted.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="metadata">Validated footer metadata.</param>
    /// <param name="footerStart">End of the data region.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>A task representing authentication completion.</returns>
    private static async ValueTask AuthenticateReadModulesAsync(
        Stream source,
        Dictionary<int, object> metadata,
        long footerStart,
        CancellationToken cancellationToken)
    {
        if (IsEncryptedMetadata(metadata))
        {
            await AuthenticateFileModulesAsync(source, metadata, footerStart, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Decodes requested flat chunks in projection order.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="schema">Raw schema.</param>
    /// <param name="chunks">Physical column metadata.</param>
    /// <param name="rows">Logical row count.</param>
    /// <param name="bounds">End of data and remaining budget.</param>
    /// <param name="flatProjection">Requested ordinals or null for every column.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Decoded names and values.</returns>
    private static async ValueTask<(string[] Names, object?[][] Columns)> ReadFlatColumnsAsync(
        Stream source,
        List<object> schema,
        List<object> chunks,
        long rows,
        (long FooterStart, ParquetReadBudget Budget) bounds,
        int[]? flatProjection,
        CancellationToken cancellationToken)
    {
        var columnCount = flatProjection?.Length ?? chunks.Count;
        var columns = new object?[columnCount][];
        var names = new string[columnCount];
        for (var column = 0; column < columnCount; column++)
        {
            var ordinal = flatProjection?[column] ?? column;
            (names[column], columns[column]) = await ReadColumnAsync(source, schema[ordinal + 1], chunks[ordinal], rows, bounds.FooterStart, bounds.Budget, cancellationToken).ConfigureAwait(false);
        }

        return (names, columns);
    }

    /// <summary>Checks physical column and logical row counts.</summary>
    /// <param name="group">Group metadata.</param>
    /// <param name="plan">Optional nested plan.</param>
    /// <param name="flatColumns">Flat schema column count.</param>
    /// <returns>Validated dimensions and chunks.</returns>
    /// <exception cref="FormatException">Dimensions are invalid.</exception>
    private static (long Rows, List<object> Chunks) ReadGroupDimensions(Dictionary<int, object> group, ParquetNestedPlan? plan, int flatColumns)
    {
        var rows = ReadNumber(group, ReadValue3);
        var chunks = ReadList(group, 1);
        if (rows is < 0 or > ReadMaximumGroupRows || chunks.Count != (plan?.Leaves.Count ?? flatColumns))
        {
            throw new FormatException("Invalid row group dimensions.");
        }

        return (rows, chunks);
    }

    /// <summary>Plans flat or nested rows from bounded schema metadata.</summary>
    /// <param name="metadata">File metadata.</param>
    /// <param name="rawFutureLogical">Optional future logical type policy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Physical elements, schema rows and optional nested plan.</returns>
    /// <exception cref="FormatException">Schema dimensions are invalid.</exception>
    private static (List<object> Schema, List<ParquetSchemaRow> Rows, ParquetNestedPlan? Plan) ReadRowPlan(
        Dictionary<int, object> metadata,
        bool? rawFutureLogical,
        CancellationToken cancellationToken)
    {
        var schema = ReadList(metadata, ReadValue2);
        if (schema.Count is < ReadValue2 or > ReadMaximumSchemaElements)
        {
            throw new FormatException("Invalid schema dimensions.");
        }

        var flat = IsFlatReadSchema(schema);
        var schemaRows = new List<ParquetSchemaRow>();
        if (!flat || rawFutureLogical.HasValue)
        {
            _ = CountFileMetadataLeaves(metadata);
            var schemaIndex = 0;
            ReadSchemaRows(schema, ref schemaIndex, [], schemaRows, rawFutureLogical, cancellationToken);
        }

        return (schema, schemaRows, flat ? null : ParquetNestedPlan.Create(schemaRows, cancellationToken));
    }

    /// <summary>Determines whether each field directly represents one physical value per row.</summary>
    /// <param name="schema">Physical schema elements in preorder.</param>
    /// <returns>Whether the schema has only scalar fields.</returns>
    private static bool IsFlatReadSchema(List<object> schema)
    {
        var flat = ReadNumber(ReadStruct(schema[0]), ReadValue5) == schema.Count - 1;
        for (var index = 1; index < schema.Count && flat; index++)
        {
            var field = ReadStruct(schema[index]);
            var repetition = ReadNumber(field, ReadValue3);
            if (repetition is < 0 or > ReadValue2 || field.ContainsKey(ReadValue5))
            {
                flat = false;
                break;
            }

            flat = repetition != ReadValue2;
        }

        return flat;
    }

    /// <summary>Loads and assembles a nested row group.</summary>
    /// <param name="source">File stream.</param>
    /// <param name="schema">Raw schema.</param>
    /// <param name="schemaRows">Schema rows.</param>
    /// <param name="plan">Physical leaf plan.</param>
    /// <param name="chunks">Chunk metadata.</param>
    /// <param name="bounds">Row count and data boundary.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Assembled rows.</returns>
    private static async Task<System.Collections.Immutable.ImmutableArray<IReadOnlyDictionary<string, object?>>> ReadNestedGroupAsync(
        Stream source,
        List<object> schema,
        List<ParquetSchemaRow> schemaRows,
        ParquetNestedPlan plan,
        List<object> chunks,
        (long Rows, long FooterStart, NestedProjection? Projection, ParquetReadBudget Budget) bounds,
        CancellationToken cancellationToken)
    {
        var leaves = bounds.Projection?.Leaves ?? plan.Leaves;
        var decoded = new ParquetDecodedLeaf[leaves.Count];
        for (var index = 0; index < leaves.Count; index++)
        {
            var leaf = leaves[index];
            var chunk = await ReadNestedChunkCoreAsync(
                source,
                schema[leaf.SchemaIndex],
                chunks[leaf.Ordinal],
                leaf,
                (bounds.Rows, bounds.FooterStart),
                bounds.Budget,
                cancellationToken).ConfigureAwait(false);
            var page = ParquetPages.DecodeNestedBounded(
                chunk.Data,
                chunk.Type,
                chunk.Width,
                chunk.Codec,
                (chunk.ValueCount, bounds.Budget, CreateEncryptedPageReader(ReadStruct(chunks[leaf.Ordinal]))),
                (leaf.MaxRepetitionLevel, leaf.MaxDefinitionLevel),
                cancellationToken);
            ReadUuidOrConvert(chunk.Field, chunk.Physical, chunk.Width, page.Values);
            decoded[index] = new(page.Repetition, page.Definition, page.Values);
        }

        return ParquetNestedRows.Create(bounds.Projection?.Schema ?? schemaRows, decoded, (int)bounds.Rows, cancellationToken);
    }

    /// <summary>Materializes one row and rejects duplicate column names.</summary>
    /// <param name="names">Column names in schema order.</param>
    /// <param name="columns">Decoded column values.</param>
    /// <param name="row">The row index.</param>
    /// <returns>A dictionary containing the row values.</returns>
    /// <exception cref="FormatException">Column names are duplicated.</exception>
    private static Dictionary<string, object?> ReadRow(string[] names, object?[][] columns, int row)
    {
        var result = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
        for (var column = 0; column < columns.Length; column++)
        {
            AddFlatColumn(result, names[column], columns[column][row]);
        }

        return result;
    }

    /// <summary>Resolves aliases once per group and shares decoded columns across repeated projections.</summary>
    /// <param name="names">Names of selected physical columns.</param>
    /// <param name="columns">Decoded column arrays.</param>
    /// <param name="bindings">Output names and physical paths.</param>
    /// <returns>Columns in the requested output order.</returns>
    private static (string[] Names, object?[][] Columns) BindFlatColumns(
        string[] names,
        object?[][] columns,
        Dictionary<string, IReadOnlyList<string>>? bindings)
    {
        if (bindings is null)
        {
            return (names, columns);
        }

        var physical = new Dictionary<string, object?[]>(names.Length, StringComparer.Ordinal);
        for (var index = 0; index < names.Length; index++)
        {
            AddFlatColumn(physical, names[index], columns[index]);
        }

        var aliases = new string[bindings.Count];
        var selected = new object?[bindings.Count][];
        var ordinal = 0;
        foreach (var binding in bindings)
        {
            aliases[ordinal] = binding.Key;
            selected[ordinal] = physical[binding.Value[0]];
            ordinal++;
        }

        return (aliases, selected);
    }

    /// <summary>Rejects ambiguous column names before exposing a row.</summary>
    /// <typeparam name="T">Column or scalar value.</typeparam>
    /// <param name="target">Destination map.</param>
    /// <param name="name">Column name.</param>
    /// <param name="value">Decoded value.</param>
    /// <exception cref="FormatException">A column name was repeated.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void AddFlatColumn<T>(Dictionary<string, T> target, string name, T value)
    {
        if (!target.TryAdd(name, value))
        {
            throw new FormatException("Duplicate column names.");
        }
    }

    /// <summary>Validates file markers and decodes the compact metadata footer.</summary>
    /// <param name="source">The readable, seekable stream, which remains open.</param>
    /// <param name="cancellationToken">The token used to cancel reading and enumeration.</param>
    /// <param name="encryption">Optional host-provided encryption credentials.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static async Task<(Dictionary<int, object> Metadata, long Start)> ReadFooterAsync(
        Stream source,
        CancellationToken cancellationToken,
        ParquetEncryptionReadOptions? encryption = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = source.Length;
        if (length < ReadMinimumFileBytes)
        {
            throw FooterError(encryption is not null, "Truncated Parquet file.");
        }

        var header = new byte[ReadValue4];
        source.Position = 0;
        await source.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var trailer = new byte[ReadValue8];
        source.Position = length - ReadValue8;
        await source.ReadExactlyAsync(trailer, cancellationToken).ConfigureAwait(false);
        var encrypted = header.AsSpan().SequenceEqual("PARE"u8);
        var magic = encrypted ? "PARE"u8 : "PAR1"u8;
        if (!header.AsSpan().SequenceEqual(magic) || !trailer.AsSpan(ReadValue4).SequenceEqual(magic))
        {
            throw FooterError(encrypted || encryption is not null, "Invalid Parquet magic.");
        }

        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(trailer);
        if (footerLength is <= 0 or > ReadMaximumFooterBytes || footerLength > length - ReadMinimumFileBytes)
        {
            throw FooterError(encrypted || encryption is not null, "Invalid footer length.");
        }

        var footerStart = length - ReadValue8 - footerLength;
        var footer = new byte[footerLength];
        source.Position = footerStart;
        await source.ReadExactlyAsync(footer, cancellationToken).ConfigureAwait(false);
        var metadata = ReadProtectedFooter(footer, encrypted, encryption);
        await VerifyFileDigestAsync(source, metadata, cancellationToken).ConfigureAwait(false);
        return (metadata, footerStart);
    }

    /// <summary>Validates and decodes one flat column chunk.</summary>
    /// <param name="source">The readable, seekable stream, which remains open.</param>
    /// <param name="fieldValue">The column schema element.</param>
    /// <param name="chunkValue">The column chunk metadata.</param>
    /// <param name="rows">The rows input.</param>
    /// <param name="footerStart">The end of the data region.</param>
    /// <param name="budget">Remaining decode allowance.</param>
    /// <param name="cancellationToken">The token used to cancel reading and enumeration.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static async Task<(string Name, object?[] Values)> ReadColumnAsync(
        Stream source,
        object fieldValue,
        object chunkValue,
        long rows,
        long footerStart,
        ParquetReadBudget budget,
        CancellationToken cancellationToken)
    {
        var field = ReadStruct(fieldValue);
        var physical = ReadNumber(field, 1);
        var repetition = ReadNumber(field, ReadValue3);
        var name = ReadText(field, ReadValue4);
        var chunk = ReadStruct(chunkValue);
        if (chunk.ContainsKey(1))
        {
            throw new FormatException("External column files are unsupported.");
        }

        var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
        var path = ReadList(detail, ReadValue3);
        if (ReadNumber(detail, 1) != physical || path.Count != 1 || ReadTextValue(path[0]) != name || ReadNumber(detail, ReadValue5) != rows)
        {
            throw new FormatException("Column metadata does not match schema.");
        }

        var (start, size) = ReadChunkBounds(detail, footerStart);

        budget.ConsumeValues(rows);
        var data = new byte[(int)size];
        var skipped = chunk.GetValueOrDefault(PageSelectionKey) as List<ParquetPageSkip>;
        var readOffset = 0;
        foreach (var page in skipped ?? [])
        {
            source.Position = start + readOffset;
            await source.ReadExactlyAsync(data.AsMemory(readOffset, page.Offset - readOffset), cancellationToken).ConfigureAwait(false);
            readOffset = page.Offset + page.Length;
        }

        source.Position = start + readOffset;
        await source.ReadExactlyAsync(data.AsMemory(readOffset), cancellationToken).ConfigureAwait(false);
        var type = ReadPhysicalType(physical);

        var width = field.ContainsKey(ReadValue2) ? checked((int)ReadNumber(field, ReadValue2)) : 0;
        var values = ParquetPages.DecodeBounded(
            data,
            type,
            width,
            repetition == 1,
            checked((int)ReadNumber(detail, ReadValue4)),
            ((int)rows, budget, CreateEncryptedPageReader(chunk), skipped),
            cancellationToken);
        ReadUuidOrConvert(field, physical, width, values);
        return (name, values);
    }

    /// <summary>Validates logical annotations and converts text columns.</summary>
    /// <param name="field">The field input.</param>
    /// <param name="physical">The physical type identifier.</param>
    /// <param name="values">The values input.</param>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static void ReadConvert(Dictionary<int, object> field, long physical, object?[] values)
    {
        if (ReadDocumentsOrPrimitives(field, physical, values))
        {
            return;
        }

        var utf8 = field.ContainsKey(ReadValue6) && ReadNumber(field, ReadValue6) == 0;
        if (ReadConvertTimestamp(field, physical, values))
        {
            return;
        }

        if (field.TryGetValue(ReadLogicalTypeField, out var logical))
        {
            var annotation = ReadStruct(logical);
            if (annotation.Count != 1 || !ReadLogicalSupported(annotation, physical))
            {
                throw new FormatException("Unsupported logical type.");
            }

            utf8 = annotation.ContainsKey(1);
        }

        if (field.ContainsKey(ReadValue6) && !ReadConvertedSupported(ReadNumber(field, ReadValue6), physical))
        {
            throw new FormatException("Unsupported converted type.");
        }

        ReadConvertIntegers(field, values);
        ReadConvertText(values, utf8);
    }

    /// <summary>Checks supported legacy converted type annotations.</summary>
    /// <param name="converted">The converted input.</param>
    /// <param name="physical">The physical type identifier.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static bool ReadConvertedSupported(long converted, long physical) =>
        (converted, physical) is (0, ReadValue6) or (>= ReadUnsignedByte and <= ReadUnsignedWord, 1) or (ReadUnsignedLong, ReadValue2)
        or (>= ReadSignedByte and <= ReadConvertedInt32, 1) or (ReadConvertedInt64, ReadValue2);

    /// <summary>Checks supported string and signed integer logical annotations.</summary>
    /// <param name="annotation">The annotation input.</param>
    /// <param name="physical">The physical type identifier.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static bool ReadLogicalSupported(Dictionary<int, object> annotation, long physical)
    {
        if (annotation.ContainsKey(1))
        {
            return physical == ReadValue6;
        }

        if (!annotation.TryGetValue(ReadLogicalTypeField, out var integerValue))
        {
            return false;
        }

        var integer = ReadStruct(integerValue);
        return integer.GetValueOrDefault(ReadValue2) is bool && (ReadNumber(integer, 1), physical) is (ReadValue8 or ReadShortBits or ReadInt32Bits, 1) or (ReadInt64Bits, ReadValue2);
    }

    /// <summary>Requires a compact metadata structure.</summary>
    /// <param name="value">The value input.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static Dictionary<int, object> ReadStruct(object? value) => value as Dictionary<int, object> ?? throw new FormatException("Expected metadata structure.");

    /// <summary>Requires a metadata list at the requested field identifier.</summary>
    /// <param name="value">The value input.</param>
    /// <param name="key">The compact metadata field identifier.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static List<object> ReadList(Dictionary<int, object> value, int key) => value.GetValueOrDefault(key) as List<object> ?? throw new FormatException("Expected metadata list.");

    /// <summary>Requires a metadata integer at the requested field identifier.</summary>
    /// <param name="value">The value input.</param>
    /// <param name="key">The compact metadata field identifier.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static long ReadNumber(Dictionary<int, object> value, int key) => value.GetValueOrDefault(key) switch
    {
        int number => number,
        long number => number,
        _ => throw new FormatException("Expected metadata integer."),
    };

    /// <summary>Reads UTF8 text from a metadata field.</summary>
    /// <param name="value">The value input.</param>
    /// <param name="key">The compact metadata field identifier.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string ReadText(Dictionary<int, object> value, int key) => ReadTextValue(value.GetValueOrDefault(key));

    /// <summary>Decodes a metadata binary value as strict UTF8 text.</summary>
    /// <param name="value">The value input.</param>
    /// <returns>The processed result.</returns>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static string ReadTextValue(object? value)
    {
        if (value is not byte[] bytes)
        {
            throw new FormatException("Expected metadata text.");
        }

        try
        {
            return ReadUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException("Invalid metadata UTF8.", exception);
        }
    }

    /// <summary>Maps a physical type identifier to the page decoder type.</summary>
    /// <param name="physical">The physical type identifier.</param>
    /// <returns>The page decoder type name.</returns>
    /// <exception cref="FormatException">The physical type is unsupported.</exception>
    private static string ReadPhysicalType(long physical)
    {
        ReadOnlySpan<string> names = ["BOOLEAN", "INT32", "INT64", "INT96", "FLOAT", "DOUBLE", "BYTE_ARRAY", "FIXED_LEN_BYTE_ARRAY"];
        if (physical < 0 || physical >= names.Length)
        {
            throw new FormatException("Unsupported physical type.");
        }

        var name = names[(int)physical];
        return name;
    }

    /// <summary>Decodes text values while retaining nulls.</summary>
    /// <param name="values">The decoded physical values.</param>
    /// <param name="utf8">Whether values carry a UTF8 annotation.</param>
    private static void ReadConvertText(object?[] values, bool utf8)
    {
        if (utf8)
        {
            for (var row = 0; row < values.Length; row++)
            {
                if (values[row] is byte[] bytes)
                {
                    values[row] = ReadTextValue(bytes);
                }
            }
        }
    }
}
