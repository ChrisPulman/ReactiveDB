// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Column-oriented export of decoded record batch windows.</summary>
public static partial class ArrowIpc
{
    /// <summary>Writes the visible rows of a managed batch as an IPC stream using its logical column types.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">The batch or output is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteStreamAsync(ArrowManagedBatch batch, Stream destination, CancellationToken cancellationToken) =>
        ExportAsync(batch, destination, false, null, cancellationToken);

    /// <summary>Writes the visible rows of a managed batch as an IPC file using its logical column types.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">The batch or output is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteFileAsync(ArrowManagedBatch batch, Stream destination, CancellationToken cancellationToken) =>
        ExportAsync(batch, destination, true, null, cancellationToken);

    /// <summary>Writes the visible rows of a managed batch as a Zstandard-compressed IPC stream.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">The batch or output is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteZstdStreamAsync(ArrowManagedBatch batch, Stream destination, CancellationToken cancellationToken) =>
        ExportAsync(batch, destination, false, ZstdCodec, cancellationToken);

    /// <summary>Writes the visible rows of a managed batch as a Zstandard-compressed IPC file.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">The batch or output is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteZstdFileAsync(ArrowManagedBatch batch, Stream destination, CancellationToken cancellationToken) =>
        ExportAsync(batch, destination, true, ZstdCodec, cancellationToken);

    /// <summary>Resolves the original logical schema before writing.</summary>
    /// <param name="batch">Source window.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="file">Whether to include file framing.</param>
    /// <param name="compress">Whether to compress record batches.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <param name="encoding">Optional dictionary policy.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentNullException">Null input or output.</exception>
    /// <exception cref="ArgumentException">Read-only output.</exception>
    private static ValueTask<long> ExportAsync(ArrowManagedBatch batch, Stream destination, bool file, byte? compress, CancellationToken cancellationToken, ArrowDictionaryEncoding? encoding = null)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("Stream must be writable.", nameof(destination));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new WriteOutput(ExportColumns(batch), destination, cancellationToken, PlainExportFields(batch.Fields), encoding).Export(batch, file, compress);
    }

    /// <summary>Resolves dictionary selections before ordinary managed exports.</summary>
    /// <param name="fields">Decoded logical fields.</param>
    /// <returns>Equivalent fields with plain physical storage.</returns>
    private static ArrowIpcField[] PlainExportFields(ArrowIpcField[] fields)
    {
        var result = new ArrowIpcField[fields.Length];
        for (var index = 0; index < fields.Length; index++)
        {
            var field = fields[index] with { DictionaryId = null };
            if (field.Nested is { } nested)
            {
                field = field with { Nested = new(nested.Kind, nested.Size, PlainExportFields(nested.Children)) { KeysSorted = nested.KeysSorted, UnionTypeIds = nested.UnionTypeIds } };
            }

            result[index] = field;
        }

        return result;
    }

    /// <summary>Resolves decoded logical types for both export paths.</summary>
    /// <param name="batch">Decoded source.</param>
    /// <returns>Ordered column names and types.</returns>
    private static KeyValuePair<string, Type>[] ExportColumns(ArrowManagedBatch batch)
    {
        var columns = new KeyValuePair<string, Type>[batch.ColumnCount];
        for (var index = 0; index < columns.Length; index++)
        {
            var field = batch.Fields[index];
            columns[index] = new(field.Name, ExportType(field));
        }

        return columns;
    }

    /// <summary>Resolves the CLR representation of a logical field.</summary>
    /// <param name="field">Field descriptor.</param>
    /// <returns>Managed value type.</returns>
    private static Type ExportType(in ArrowIpcField field) => field switch
    {
        { Nested: { Kind: RunEndType } runs } => ExportType(runs.Children[RunValueColumn]),
        { Nested.Kind: MapType } => typeof(KeyValuePair<object, object?>[]),
        { Nested.Kind: UnionType } => typeof(ArrowUnionValue),
        { Nested.Kind: StructType } => typeof(Dictionary<string, object?>),
        { Nested: not null } => typeof(object[]),
        { IsNullType: true } => typeof(DBNull),
        { DecimalType: not null } => typeof(ArrowDecimalValue),
        { IntervalUnit: 0 } => typeof(ArrowYearMonthInterval),
        { IntervalUnit: 1 } => typeof(ArrowDayTimeInterval),
        { IntervalUnit: MonthDayNanosecondUnit } => typeof(ArrowMonthDayNanosecondInterval),
        { TemporalKind: DateType } => typeof(DateOnly),
        { TemporalKind: TimeType } => typeof(TimeOnly),
        { TemporalKind: TimestampType } when string.IsNullOrEmpty(field.TimeZone) => typeof(DateTime),
        { TemporalKind: TimestampType } => typeof(DateTimeOffset),
        { TemporalKind: DurationType } => typeof(TimeSpan),
        _ => ExportTypes.Mapping[(field.ByteWidth, field.Signed, field.Floating)],
    };

    /// <summary>Builds the inverse of the writer type table only for managed exports.</summary>
    private static class ExportTypes
    {
        /// <summary>CLR types by width, signedness and floating-point representation.</summary>
        internal static readonly Dictionary<(int Width, bool Signed, bool Floating), Type> Mapping = CreateMapping();

        /// <summary>Builds the lookup once for all supported logical types.</summary>
        /// <returns>Column type lookup.</returns>
        private static Dictionary<(int Width, bool Signed, bool Floating), Type> CreateMapping()
        {
            var result = new Dictionary<(int Width, bool Signed, bool Floating), Type>(WriteTypes.Count);
            foreach (var (type, descriptor) in WriteTypes)
            {
                if (descriptor.Kind is DateType or TimeType or TimestampType or DurationType or DecimalType or IntervalType or NullType)
                {
                    continue;
                }

                result.Add((descriptor.Width, descriptor.Signed, descriptor.Kind == FloatingPointType), type);
            }

            return result;
        }
    }

    /// <summary>Writes directly from managed column windows.</summary>
    private sealed partial class WriteOutput
    {
        /// <summary>Encodes the selected rows in bounded chunks, including an empty batch for an empty window.</summary>
        /// <param name="source">Managed window.</param>
        /// <param name="file">Include IPC file framing.</param>
        /// <param name="compress">Compress record batches.</param>
        /// <returns>Written row count.</returns>
        internal async ValueTask<long> Export(ArrowManagedBatch source, bool file, byte? compress)
        {
            if (file)
            {
                _blocks = [];
                await Emit(FileMagicBytes);
            }

            var schema = WriteSchema(columns, descriptors, compress, _dictionaries);
            await Emit(WriteMessage(SchemaHeader, schema, 0));
            using var encoder = compress == ZstdCodec ? new ZstdSharp.Compressor() : null;
            await using var packed = compress.HasValue ? new MemoryStream() : null;
            var start = 0;
            do
            {
                var count = Math.Min(WriteBatchRows, source.Length - start);
                await using var body = new MemoryStream();
                var nodes = new long[_nodeCount * PairWords];
                var node = 0;
                var buffers = new List<long>();
                for (var index = 0; index < columns.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    AppendNode(index, source.Window(index, start, count), body, buffers, nodes, ref node);
                }

                await WriteRecord(count, body, nodes, buffers, encoder, packed);
                start += count;
            }
            while (start < source.Length);

            await Emit(EndMarker);
            if (file)
            {
                await Footer(schema);
            }

            return start;
        }
    }
}
