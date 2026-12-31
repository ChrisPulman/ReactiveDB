// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Inspects nested schema elements without reading pages.</summary>
public static partial class Parquet
{
    /// <summary>Reads preorder schema rows including the root, leaving the stream open.</summary>
    /// <param name="source">The readable seekable file.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The schema rows.</returns>
    /// <exception cref="ArgumentException">The source cannot be read or sought.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<IReadOnlyList<ParquetSchemaRow>> ReadSchemaAsync(Stream source, CancellationToken cancellationToken) =>
        ReadSchemaCoreAsync(source, null, null, cancellationToken);

    /// <summary>Reads schema rows after authenticating the Parquet footer with a host-provided key.</summary>
    /// <param name="source">The readable seekable file.</param>
    /// <param name="encryption">Encryption credentials and optional expected file identity.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The schema rows.</returns>
    public static Task<IReadOnlyList<ParquetSchemaRow>> ReadSchemaAsync(
        Stream source,
        ParquetEncryptionReadOptions encryption,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encryption);
        return ReadSchemaCoreAsync(source, encryption, null, cancellationToken);
    }

    /// <summary>Reads the schema from a validated footer.</summary>
    /// <param name="source">The readable seekable file.</param>
    /// <param name="encryption">Optional host-provided encryption credentials.</param>
    /// <param name="rawFutureLogical">Optional policy for future logical types on data scans.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The schema rows.</returns>
    /// <exception cref="ArgumentException">The source cannot be read or sought.</exception>
    internal static async Task<IReadOnlyList<ParquetSchemaRow>> ReadSchemaCoreAsync(
        Stream source,
        ParquetEncryptionReadOptions? encryption,
        bool? rawFutureLogical,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        var (metadata, _) = await ReadFooterAsync(source, cancellationToken, encryption).ConfigureAwait(false);
        _ = CountFileMetadataLeaves(metadata);
        var rows = new List<ParquetSchemaRow>();
        var index = 0;
        ReadSchemaRows(ReadList(metadata, ReadValue2), ref index, [], rows, rawFutureLogical, cancellationToken);
        return rows.AsReadOnly();
    }

    /// <summary>Visits the validated preorder tree.</summary>
    /// <param name="schema">The elements.</param>
    /// <param name="index">The position.</param>
    /// <param name="path">The parent path.</param>
    /// <param name="rows">The results.</param>
    /// <param name="rawFutureLogical">Optional policy for future logical types on data scans.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <exception cref="FormatException">The logical union is malformed.</exception>
    private static void ReadSchemaRows(List<object> schema, ref int index, string[] path, List<ParquetSchemaRow> rows, bool? rawFutureLogical, CancellationToken cancellationToken)
    {
        const int logicalField = 10;
        const int fieldIdField = 9;
        cancellationToken.ThrowIfCancellationRequested();
        var root = index == 0;
        var element = ReadStruct(schema[index]);
        index++;
        var name = ReadText(element, ReadValue4);
        var currentPath = root ? path : [.. path, name];
        var children = SchemaOptionalNumber(element, ReadValue5) ?? 0;
        int? logical = null;
        if (element.TryGetValue(logicalField, out var annotation))
        {
            var union = ReadStruct(annotation);
            if (union.Count != 1)
            {
                throw new FormatException("Expected one logical type annotation.");
            }

            foreach (var entry in union)
            {
                logical = entry.Key;
                _ = ReadStruct(entry.Value);
            }
        }

        var raw = ApplyFutureLogicalPolicy(element, logical, currentPath, rawFutureLogical);
        var (precision, scale) = SchemaDecimalParameters(element, logical);
        rows.Add(new(
            name,
            Array.AsReadOnly(currentPath),
            currentPath.Length,
            SchemaOptionalNumber(element, 1),
            SchemaOptionalNumber(element, ReadValue2),
            SchemaOptionalNumber(element, ReadValue3),
            children,
            precision,
            scale,
            SchemaOptionalNumber(element, ReadValue6),
            logical,
            SchemaOptionalNumber(element, fieldIdField))
        {
            VectorLength = logical == SchemaFiniteVector ? ReadNumber(ReadStruct(ReadStruct(element[ReadLogicalTypeField])[SchemaFiniteVector]), 1) : null,
            QueryChildCount = SchemaOptionalNumber(element, ReadValue5),
            QueryLogicalType = raw ? null : SchemaLogicalLabel(element),
        });
        for (long child = 0; child < children; child++)
        {
            ReadSchemaRows(schema, ref index, currentPath, rows, rawFutureLogical, cancellationToken);
        }
    }

    /// <summary>Reads an optional number.</summary>
    /// <param name="element">The element.</param>
    /// <param name="field">The field.</param>
    /// <returns>The optional value.</returns>
    private static long? SchemaOptionalNumber(Dictionary<int, object> element, int field) => element.ContainsKey(field) ? ReadNumber(element, field) : null;

    /// <summary>Resolves decimal annotation parameters.</summary>
    /// <param name="element">Schema metadata.</param>
    /// <param name="logical">Logical identifier.</param>
    /// <returns>Effective precision and scale.</returns>
    /// <exception cref="FormatException">Invalid decimal metadata.</exception>
    private static (long? Precision, long? Scale) SchemaDecimalParameters(Dictionary<int, object> element, int? logical)
    {
        var precision = SchemaOptionalNumber(element, ReadValue8);
        var scale = SchemaOptionalNumber(element, ReadValue7);
        var converted = SchemaOptionalNumber(element, ReadValue6);
        if (logical == ReadValue5)
        {
            var fields = ReadStruct(ReadStruct(element[10])[ReadValue5]);
            var modernPrecision = ReadNumber(fields, ReadValue2);
            var modernScale = ReadNumber(fields, 1);
            ReadDecimalMatchingParameter(element, ReadValue8, modernPrecision);
            ReadDecimalMatchingParameter(element, ReadValue7, modernScale);
            if (converted.HasValue && converted != ReadValue5)
            {
                throw new FormatException("Contradictory decimal metadata.");
            }

            precision = modernPrecision;
            scale = modernScale;
        }
        else if (converted != ReadValue5)
        {
            return (precision, scale);
        }
        else if (logical.HasValue)
        {
            throw new FormatException("Contradictory decimal annotation.");
        }

        SchemaValidateDecimal(element, precision, scale);

        return (precision, scale);
    }

    /// <summary>Validates effective decimal parameters.</summary>
    /// <param name="element">Schema metadata.</param>
    /// <param name="precision">Effective precision.</param>
    /// <param name="scale">Effective scale.</param>
    /// <exception cref="FormatException">The parameters are invalid.</exception>
    private static void SchemaValidateDecimal(Dictionary<int, object> element, long? precision, long? scale)
    {
        if (precision is not > 0 || scale is null or < 0 || scale > precision)
        {
            throw new FormatException("Invalid decimal precision or scale.");
        }

        var capacity = ReadDecimalCapacity(element, ReadNumber(element, 1));
        if (precision > capacity)
        {
            throw new FormatException("Decimal precision exceeds physical storage capacity.");
        }
    }
}
