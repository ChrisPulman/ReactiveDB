// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Resolves container schemas against physical reader schemas.</summary>
public static partial class AvroFile
{
    /// <summary>Reads records in reader field order, applying reader aliases, defaults and promotions.</summary>
    /// <param name="source">Caller-owned object container stream.</param>
    /// <param name="readerSchema">JSON record schema describing the desired physical values.</param>
    /// <returns>Resolved records in file order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadResolvedAsync(Stream source, string readerSchema) =>
        ReadResolvedAsync(source, readerSchema, CancellationToken.None);

    /// <summary>Streams resolved physical records without closing the source.</summary>
    /// <param name="source">Caller-owned object container stream.</param>
    /// <param name="readerSchema">JSON record schema describing the desired physical values.</param>
    /// <param name="cancellationToken">Cancellation for reading and decoding.</param>
    /// <returns>Resolved records in file order.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="InvalidDataException">Schemas or values cannot be resolved.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadResolvedAsync(
        Stream source,
        string readerSchema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(readerSchema);
        return ReadCoreAsync(source, false, readerSchema, false, cancellationToken);
    }

    /// <summary>Resolves physical records and applies the reader logical annotations.</summary>
    /// <param name="source">Caller-owned object container stream.</param>
    /// <param name="readerSchema">JSON reader record schema.</param>
    /// <returns>Logically converted records in file order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadResolvedLogicalAsync(Stream source, string readerSchema) =>
        ReadResolvedLogicalAsync(source, readerSchema, CancellationToken.None);

    /// <summary>Applies reader logical annotations after schema resolution, including to reader defaults.</summary>
    /// <param name="source">Caller-owned object container stream.</param>
    /// <param name="readerSchema">JSON reader record schema.</param>
    /// <param name="cancellationToken">Cancellation for reading and decoding.</param>
    /// <returns>Logically converted records in file order.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="InvalidDataException">Schemas or logical values are incompatible.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadResolvedLogicalAsync(
        Stream source,
        string readerSchema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(readerSchema);
        return ReadCoreAsync(source, true, readerSchema, false, cancellationToken);
    }

    /// <summary>Binds an independent reader graph, retaining metadata for deferred union resolution.</summary>
    /// <param name="writer">Physical writer schema.</param>
    /// <param name="schema">Requested schema.</param>
    /// <param name="logical">Whether to convert reader logical types.</param>
    /// <returns>Root record decoder.</returns>
    /// <exception cref="InvalidDataException">The reader must describe a record.</exception>
    private static Node ResolveSchema(Node writer, string schema, bool logical)
    {
        CheckSize(schema.Length);
        CheckSize(Utf8.GetByteCount(schema));
        using var document = JsonDocument.Parse(schema, new JsonDocumentOptions { MaxDepth = MaximumDepth });
        var reader = new Binder(logical, true).Bind(document.RootElement.Clone(), string.Empty);
        return reader.Kind == RecordKind
            ? new Resolver().Bind(writer, reader, 0)
            : throw new InvalidDataException("An Avro reader requires a record schema.");
    }

    /// <summary>Expands compact nullable pairs into their wire order.</summary>
    /// <param name="schema">Requested schema.</param>
    /// <returns>Wire-ordered branches.</returns>
    private static Node[] UnionBranches(Node schema)
    {
        if (schema.Branches is { } branches)
        {
            return branches;
        }

        var empty = new Node("null") { Reader = Decoders["null"] };
        return schema.NullIndex == 0 ? [empty, schema.Element!] : [schema.Element!, empty];
    }

    /// <summary>Compiles a projection once per schema pair, including recursive references.</summary>
    private sealed partial class Resolver
    {
        /// <summary>Record placeholders break cycles before their field plans are compiled.</summary>
        private readonly Dictionary<(Node Writer, Node Reader), Node> _records = [];

        /// <summary>Combines matching physical nodes into a decoder.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <param name="depth">Current nesting depth.</param>
        /// <returns>Physical decoder.</returns>
        internal Node Bind(Node writer, Node reader, int depth)
        {
            if (writer.Kind == UnionKind)
            {
                return WriterUnion(writer, reader);
            }

            if (reader.Kind == UnionKind)
            {
                return ReaderUnion(writer, reader, depth);
            }

            if (writer.Kind != reader.Kind)
            {
                return Promotion(writer, reader) ?? throw Mismatch();
            }

            if (!CompatibleDecimals(writer, reader))
            {
                throw Mismatch();
            }

            return writer.Kind switch
            {
                "array" or "map" => new(writer.Kind) { Element = Bind(writer.Element!, reader.Element!, Enter(depth)) },
                RecordKind => BindRecord(writer, reader, depth),
                "enum" => BindEnum(writer, reader),
                "fixed" => Named(writer, reader) && writer.Size == reader.Size ? reader : throw Mismatch(),
                _ => reader,
            };
        }

        /// <summary>Signals that the selected schema pair is incompatible.</summary>
        /// <returns>A resolution error.</returns>
        private static InvalidDataException Mismatch() => new("Incompatible Avro writer and reader schemas.");

        /// <summary>Defers binding until each writer branch occurs on the wire.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <returns>Lazy writer branch decoder.</returns>
        private Node WriterUnion(Node writer, Node reader)
        {
            var branches = UnionBranches(writer);
            var plans = new Node?[branches.Length];
            return new(UnionKind)
            {
                Resolve = (source, depth, token) =>
                {
                    var index = Long(source, token);
                    if (index < 0 || index >= branches.Length)
                    {
                        throw new InvalidDataException("Invalid Avro union branch.");
                    }

                    var plan = plans[index] ??= Bind(branches[index], reader, 0);
                    return Value(source, plan, depth, token);
                },
            };
        }

        /// <summary>Selects the first compatible branch and restores the reader representation.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <param name="depth">Current nesting depth.</param>
        /// <returns>Reader branch decoder.</returns>
        private Node ReaderUnion(Node writer, Node reader, int depth)
        {
            var branches = UnionBranches(reader);
            for (var index = 0; index < branches.Length; index++)
            {
                if (!Matches(writer, branches[index]))
                {
                    continue;
                }

                var plan = Bind(writer, branches[index], depth);
                var tag = index;
                return reader.NullIndex >= 0 ? plan : new(UnionKind) { Resolve = (source, level, token) => new AvroUnion(tag, Value(source, plan, level, token)) };
            }

            throw Mismatch();
        }
    }
}
