// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Reads and writes XLSX workbooks.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Reads worksheet names in workbook order without loading worksheet contents.</summary>
    /// <param name="stream">Readable XLSX stream, left open.</param>
    /// <returns>Worksheet names in workbook order.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="InvalidDataException">The package or its worksheet metadata is invalid.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<IReadOnlyList<string>> ReadSheetNamesAsync(Stream stream) =>
        ReadSheetNamesAsync(stream, CancellationToken.None);

    /// <summary>Reads worksheet names in workbook order without loading worksheet contents.</summary>
    /// <param name="stream">Readable XLSX stream, left open.</param>
    /// <param name="cancellationToken">Cancellation between metadata operations.</param>
    /// <returns>Worksheet names in workbook order.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="InvalidDataException">The package or its worksheet metadata is invalid.</exception>
    public static async Task<IReadOnlyList<string>> ReadSheetNamesAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        ValidatePackage(archive);
        var workbook = await LoadAsync(Entry(archive, "xl/workbook.xml"), cancellationToken).ConfigureAwait(false);
        var sheets = await ResolveSheetsAsync(archive, workbook, cancellationToken).ConfigureAwait(false);
        var names = new List<string>(sheets.Count);
        foreach (var sheet in sheets)
        {
            names.Add(sheet.Name);
        }

        return names.AsReadOnly();
    }

    /// <summary>Loads and resolves worksheet metadata once for a package.</summary>
    /// <param name="archive">Validated package.</param>
    /// <param name="workbook">Loaded workbook metadata.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Names and worksheet entries in workbook order.</returns>
    /// <exception cref="InvalidDataException">A worksheet or relationship is invalid.</exception>
    private static async Task<List<(string Name, ZipArchiveEntry Entry)>> ResolveSheetsAsync(ZipArchive archive, XElement workbook, CancellationToken token)
    {
        var relations = await LoadAsync(Entry(archive, "xl/_rels/workbook.xml.rels"), token).ConfigureAwait(false);
        var indexed = IndexRelationships(relations, token);
        return ResolveSheets(archive, workbook, indexed, token);
    }

    /// <summary>Indexes relationships while rejecting missing or duplicate identifiers.</summary>
    /// <param name="relations">Relationship document.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Relationships keyed by identifier.</returns>
    /// <exception cref="InvalidDataException">A relationship identifier is missing or duplicated.</exception>
    private static Dictionary<string, XElement> IndexRelationships(XElement relations, CancellationToken token)
    {
        var result = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var relation in relations.Elements())
        {
            token.ThrowIfCancellationRequested();
            if (relation.Name != relations.Name.Namespace + "Relationship")
            {
                continue;
            }

            var id = (string?)relation.Attribute("Id");
            if (string.IsNullOrWhiteSpace(id) || !result.TryAdd(id, relation))
            {
                throw new InvalidDataException("Worksheet relationship identifier is missing or duplicated.");
            }
        }

        return result;
    }

    /// <summary>Resolves each worksheet and validates its unique name and relationship.</summary>
    /// <param name="archive">Validated package.</param>
    /// <param name="workbook">Workbook document.</param>
    /// <param name="relations">Indexed package relationships.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Resolved sheets in workbook order.</returns>
    /// <exception cref="InvalidDataException">Worksheet metadata is invalid.</exception>
    private static List<(string Name, ZipArchiveEntry Entry)> ResolveSheets(ZipArchive archive, XElement workbook, Dictionary<string, XElement> relations, CancellationToken token)
    {
        var sheets = new List<(string Name, ZipArchiveEntry Entry)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<ZipArchiveEntry>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sheet in workbook.Descendants())
        {
            token.ThrowIfCancellationRequested();
            if (sheet.Name.LocalName != "sheet")
            {
                continue;
            }

            var name = (string?)sheet.Attribute("name");
            if (string.IsNullOrWhiteSpace(name) || !names.Add(name))
            {
                throw new InvalidDataException("Worksheet name is missing or duplicated.");
            }

            var id = SheetRelationshipId(sheet);
            if (!identifiers.Add(id) || !relations.TryGetValue(id, out var relation))
            {
                throw new InvalidDataException("Worksheet relationship is missing or duplicated.");
            }

            var target = ResolveWorksheet(archive, relation);
            if (!targets.Add(target))
            {
                throw new InvalidDataException("Multiple worksheets reference the same package part.");
            }

            sheets.Add((name, target));
        }

        return sheets;
    }

    /// <summary>Gets a unique worksheet relationship identifier, accepting either XML namespace form.</summary>
    /// <param name="sheet">Workbook sheet element.</param>
    /// <returns>Relationship identifier.</returns>
    /// <exception cref="InvalidDataException">The identifier is missing or ambiguous.</exception>
    private static string SheetRelationshipId(XElement sheet)
    {
        string? id = null;
        foreach (var attribute in sheet.Attributes())
        {
            if (attribute.Name.LocalName != "id")
            {
                continue;
            }

            if (id is not null)
            {
                throw new InvalidDataException("Worksheet relationship identifier is ambiguous.");
            }

            id = attribute.Value;
        }

        return !string.IsNullOrWhiteSpace(id) ? id : throw new InvalidDataException("Worksheet relationship identifier is missing.");
    }

    /// <summary>Validates a worksheet relationship and finds its package entry.</summary>
    /// <param name="archive">Validated package.</param>
    /// <param name="relation">Relationship element.</param>
    /// <returns>Worksheet entry.</returns>
    /// <exception cref="InvalidDataException">The worksheet target is unsupported or missing.</exception>
    private static ZipArchiveEntry ResolveWorksheet(ZipArchive archive, XElement relation)
    {
        var mode = (string?)relation.Attribute("TargetMode");
        if (mode is not null && !mode.Equals("Internal", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("External worksheets are unsupported.");
        }

        var type = (string?)relation.Attribute(nameof(Type));
        if (type is not null && type is not "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"
            and not "http://purl.oclc.org/ooxml/officeDocument/relationships/worksheet")
        {
            throw new InvalidDataException("Relationship does not target a worksheet.");
        }

        var target = (string?)relation.Attribute("Target");
        if (string.IsNullOrWhiteSpace(target) || target.Contains("//", StringComparison.Ordinal) || target.AsSpan().ContainsAny('?', '#'))
        {
            throw new InvalidDataException("Invalid worksheet relationship target.");
        }

        return Entry(archive, ResolveTarget(target));
    }
}
