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
    public static async Task<IReadOnlyList<ParquetSchemaRow>> ReadSchemaAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        var (metadata, _) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        _ = CountFileMetadataLeaves(metadata);
        var rows = new List<ParquetSchemaRow>();
        var index = 0;
        ReadSchemaRows(ReadList(metadata, ReadValue2), ref index, [], rows, cancellationToken);
        return rows.AsReadOnly();
    }

    /// <summary>Visits the validated preorder tree.</summary>
    /// <param name="schema">The elements.</param>
    /// <param name="index">The position.</param>
    /// <param name="path">The parent path.</param>
    /// <param name="rows">The results.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <exception cref="FormatException">The logical union is malformed.</exception>
    private static void ReadSchemaRows(List<object> schema, ref int index, string[] path, List<ParquetSchemaRow> rows, CancellationToken cancellationToken)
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

        rows.Add(new(
            name,
            Array.AsReadOnly(currentPath),
            currentPath.Length,
            SchemaOptionalNumber(element, 1),
            SchemaOptionalNumber(element, ReadValue2),
            SchemaOptionalNumber(element, ReadValue3),
            children,
            SchemaOptionalNumber(element, ReadValue8),
            SchemaOptionalNumber(element, ReadValue7),
            SchemaOptionalNumber(element, ReadValue6),
            logical,
            SchemaOptionalNumber(element, fieldIdField))
        {
            VectorLength = logical == SchemaFiniteVector ? ReadNumber(ReadStruct(ReadStruct(element[ReadLogicalTypeField])[SchemaFiniteVector]), 1) : null,
            QueryChildCount = SchemaOptionalNumber(element, ReadValue5),
            QueryLogicalType = SchemaLogicalLabel(element),
        });
        for (long child = 0; child < children; child++)
        {
            ReadSchemaRows(schema, ref index, currentPath, rows, cancellationToken);
        }
    }

    /// <summary>Reads an optional number.</summary>
    /// <param name="element">The element.</param>
    /// <param name="field">The field.</param>
    /// <returns>The optional value.</returns>
    private static long? SchemaOptionalNumber(Dictionary<int, object> element, int field) => element.ContainsKey(field) ? ReadNumber(element, field) : null;
}
