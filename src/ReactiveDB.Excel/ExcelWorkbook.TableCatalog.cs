// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Resolves structured table parts without following external targets.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Collects the worksheet entry for each validated display name.</summary>
    /// <param name="archive">Validated input.</param>
    /// <param name="workbook">Workbook metadata.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Tables paired with their worksheets.</returns>
    /// <exception cref="InvalidDataException">Duplicate name or part.</exception>
    private static async Task<List<(ExcelTable Table, ZipArchiveEntry Sheet)>> TableCatalogAsync(ZipArchive archive, XElement workbook, CancellationToken token)
    {
        var sheets = await ResolveSheetsAsync(archive, workbook, token).ConfigureAwait(false);
        var result = new List<(ExcelTable, ZipArchiveEntry)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<ZipArchiveEntry>();
        foreach (var (name, sheet) in sheets)
        {
            var references = await TableReferencesAsync(sheet, token).ConfigureAwait(false);
            if (references.Count == 0)
            {
                continue;
            }

            var links = Entry(archive, ExcelTablePath.Relationships(sheet.FullName));
            var relationships = IndexRelationships(await LoadAsync(links, token).ConfigureAwait(false), token);
            foreach (var id in references)
            {
                var target = TableEntry(archive, sheet.FullName, relationships, id);
                if (!targets.Add(target))
                {
                    throw new InvalidDataException("The same Excel table part was referenced more than once.");
                }

                var table = ExcelTableDefinition.Parse(await LoadAsync(target, token).ConfigureAwait(false), name);
                if (!names.Add(table.Name))
                {
                    throw new InvalidDataException("Duplicate Excel table display name.");
                }

                result.Add((table, sheet));
            }
        }

        return result;
    }

    /// <summary>Validates an internal table relationship.</summary>
    /// <param name="archive">Validated input.</param>
    /// <param name="sheet">Source worksheet path.</param>
    /// <param name="relationships">Worksheet links.</param>
    /// <param name="id">Table relationship identifier.</param>
    /// <returns>Table part.</returns>
    /// <exception cref="InvalidDataException">Missing or unsupported relationship.</exception>
    private static ZipArchiveEntry TableEntry(ZipArchive archive, string sheet, Dictionary<string, XElement> relationships, string id)
    {
        if (!relationships.TryGetValue(id, out var relationship))
        {
            throw new InvalidDataException("Missing Excel table relationship.");
        }

        var mode = (string?)relationship.Attribute("TargetMode");
        if (mode is not null && !mode.Equals("Internal", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("External Excel tables are unsupported.");
        }

        if ((string?)relationship.Attribute(nameof(Type)) is not "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table"
            and not "http://purl.oclc.org/ooxml/officeDocument/relationships/table")
        {
            throw new InvalidDataException("Invalid Excel table relationship type.");
        }

        var target = (string?)relationship.Attribute("Target") ?? throw new InvalidDataException("Missing table relationship target.");
        return Entry(archive, ExcelTablePath.Resolve(sheet, target));
    }

    /// <summary>Scans worksheet markup for direct table declarations without constructing a worksheet tree.</summary>
    /// <param name="sheet">Worksheet part.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Relationship identifiers in declaration order.</returns>
    /// <exception cref="InvalidDataException">Duplicate table collection.</exception>
    private static async Task<List<string>> TableReferencesAsync(ZipArchiveEntry sheet, CancellationToken token)
    {
        await using var input = await sheet.OpenAsync(token).ConfigureAwait(false);
        using var reader = CreateReader(input);
        _ = await reader.MoveToContentAsync().ConfigureAwait(false);
        var worksheetNamespace = reader.NamespaceURI;
        List<string>? references = null;
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (reader.Depth != 1 || reader.NodeType != XmlNodeType.Element || reader.LocalName != "tableParts" || reader.NamespaceURI != worksheetNamespace)
            {
                continue;
            }

            if (references is not null)
            {
                throw new InvalidDataException("Duplicate tableParts element.");
            }

            using var subtree = reader.ReadSubtree();
            var collection = await XElement.LoadAsync(subtree, LoadOptions.None, token).ConfigureAwait(false);
            references = TableIdentifiers(collection);
        }

        return references ?? [];
    }

    /// <summary>Validates the declarations belonging to this table collection.</summary>
    /// <param name="collection">Worksheet table collection.</param>
    /// <returns>Declared identifiers.</returns>
    /// <exception cref="InvalidDataException">Missing or duplicate identifier.</exception>
    private static List<string> TableIdentifiers(XElement collection)
    {
        var result = new List<string>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in collection.Elements(collection.Name.Namespace + "tablePart"))
        {
            var relationshipId = SheetRelationshipId(part);
            if (part.Attribute("id") is null
                && part.Attribute("{http://schemas.openxmlformats.org/officeDocument/2006/relationships}id") is null
                && part.Attribute("{http://purl.oclc.org/ooxml/officeDocument/relationships}id") is null)
            {
                throw new InvalidDataException("Unsupported table relationship namespace.");
            }

            if (!identifiers.Add(relationshipId))
            {
                throw new InvalidDataException("Duplicate table part identifier.");
            }

            result.Add(relationshipId);
        }

        ExcelTableDefinition.CheckCount((string?)collection.Attribute("count"), result.Count);
        return result;
    }
}
