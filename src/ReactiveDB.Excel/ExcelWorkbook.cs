// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Reads bounded XLSX packages without closing caller-owned streams.</summary>
public static class ExcelWorkbook
{
    /// <summary>Maximum package entry count.</summary>
    private const int MaximumEntries = 4_096;

    /// <summary>Maximum worksheet columns.</summary>
    private const int MaximumColumns = 16_384;

    /// <summary>Maximum worksheet rows.</summary>
    private const int MaximumRows = 1_048_576;

    /// <summary>Letters in a column reference digit.</summary>
    private const int AlphabetLength = 26;

    /// <summary>Maximum uncompressed bytes in a package.</summary>
    private const long MaximumBytes = 128 * 1024 * 1024;

    /// <summary>Reads the first worksheet.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <returns>Worksheet rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadAsync(Stream stream) => ReadAsync(stream, null, CancellationToken.None);

    /// <summary>Reads the first worksheet with cancellation.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Worksheet rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadAsync(Stream stream, CancellationToken cancellationToken) => ReadAsync(stream, null, cancellationToken);

    /// <summary>Reads a named worksheet.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <returns>Worksheet rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadAsync(Stream stream, string? sheetName) => ReadAsync(stream, sheetName, CancellationToken.None);

    /// <summary>Reads worksheet rows with cancellation.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Worksheet rows.</returns>
    /// <exception cref="ArgumentNullException">Stream is null.</exception>
    public static IAsyncEnumerable<object?[]> ReadAsync(Stream stream, string? sheetName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return ReadCoreAsync(stream, sheetName, cancellationToken);
    }

    /// <summary>Reads physical worksheet rows, preserving missing cells as null.</summary>
    /// <param name="stream">Readable, seekable XLSX stream, left open.</param>
    /// <param name="sheetName">Sheet name, or null for the first sheet.</param>
    /// <param name="cancellationToken">Cancellation between XML operations.</param>
    /// <returns>Rows of strings, booleans, decimals or null values.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static async IAsyncEnumerable<object?[]> ReadCoreAsync(
        Stream stream,
        string? sheetName,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        ValidatePackage(archive);
        var workbook = await LoadAsync(Entry(archive, "xl/workbook.xml"), cancellationToken).ConfigureAwait(false);
        var sheet = FindElement(workbook.Descendants(), "sheet", "name", sheetName)
            ?? throw new InvalidDataException("The requested worksheet does not exist.");
        var id = FindAttribute(sheet, "id");
        var relations = await LoadAsync(Entry(archive, "xl/_rels/workbook.xml.rels"), cancellationToken).ConfigureAwait(false);
        var relation = FindElement(relations.Descendants(), "Relationship", "Id", id)
            ?? throw new InvalidDataException("Worksheet relationship is missing.");
        if ((string?)relation.Attribute("TargetMode") == "External")
        {
            throw new InvalidDataException("External worksheets are unsupported.");
        }

        var target = ResolveTarget((string?)relation.Attribute("Target") ?? string.Empty);
        var strings = await SharedStringsAsync(archive, cancellationToken).ConfigureAwait(false);
        await using var input = await Entry(archive, target).OpenAsync(cancellationToken).ConfigureAwait(false);
        using var reader = CreateReader(input);
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "row")
            {
                continue;
            }

            using var subtree = reader.ReadSubtree();
            var row = await XElement.LoadAsync(subtree, LoadOptions.None, cancellationToken).ConfigureAwait(false);
            yield return ReadRow(row, strings);
        }
    }

    /// <summary>Rejects oversized or ambiguous ZIP packages.</summary>
    /// <param name="archive">Input archive.</param>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static void ValidatePackage(ZipArchive archive)
    {
        long bytes = 0;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            bytes = checked(bytes + entry.Length);
            if (bytes > MaximumBytes || archive.Entries.Count > MaximumEntries || !names.Add(entry.FullName))
            {
                throw new InvalidDataException("XLSX package exceeds limits or contains duplicate parts.");
            }
        }
    }

    /// <summary>Resolves a package-relative worksheet target.</summary>
    /// <param name="target">Relationship target.</param>
    /// <returns>Canonical ZIP part name.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static string ResolveTarget(string target)
    {
        var path = target.StartsWith('/') ? target[1..] : $"xl/{target}";
        if (path.Contains("..", StringComparison.Ordinal) || path.Contains(':') || path.Contains('\\'))
        {
            throw new InvalidDataException("Invalid worksheet relationship target.");
        }

        return path;
    }

    /// <summary>Finds a required package part.</summary>
    /// <param name="archive">Package.</param>
    /// <param name="name">Part name.</param>
    /// <returns>Required entry.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static ZipArchiveEntry Entry(ZipArchive archive, string name) => archive.GetEntry(name)
        ?? throw new InvalidDataException($"Missing XLSX part: {name}.");

    /// <summary>Creates a bounded reader with external entities disabled.</summary>
    /// <param name="stream">Part stream.</param>
    /// <returns>XML reader.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static XmlReader CreateReader(Stream stream) => XmlReader.Create(stream, new XmlReaderSettings
    {
        Async = true,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = MaximumBytes,
        MaxCharactersFromEntities = 1,
    });

    /// <summary>Loads a bounded metadata part.</summary>
    /// <param name="entry">Part.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Parsed XML.</returns>
    private static async Task<XElement> LoadAsync(ZipArchiveEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var stream = await entry.OpenAsync(token).ConfigureAwait(false);
        using var reader = CreateReader(stream);
        return await XElement.LoadAsync(reader, LoadOptions.None, token).ConfigureAwait(false);
    }

    /// <summary>Reads the optional shared string table.</summary>
    /// <param name="archive">Package.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Shared strings.</returns>
    private static async Task<string[]> SharedStringsAsync(ZipArchive archive, CancellationToken token)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return [];
        }

        var document = await LoadAsync(entry, token).ConfigureAwait(false);
        var result = new List<string>();
        foreach (var element in document.Elements())
        {
            if (element.Name.LocalName == "si")
            {
                result.Add(Text(element));
            }
        }

        return [.. result];
    }

    /// <summary>Decodes one sparse physical row.</summary>
    /// <param name="row">Row XML.</param>
    /// <param name="strings">Shared strings.</param>
    /// <returns>Cell values including sparse null slots.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static object?[] ReadRow(XElement row, string[] strings)
    {
        var cells = new List<object?>();
        foreach (var cell in row.Elements())
        {
            if (cell.Name.LocalName != "c")
            {
                continue;
            }

            var reference = (string?)cell.Attribute("r");
            var column = reference is null ? cells.Count : Column(reference);
            if (column < cells.Count || column >= MaximumColumns)
            {
                throw new InvalidDataException("Invalid worksheet cell order or column.");
            }

            while (cells.Count < column)
            {
                cells.Add(null);
            }

            cells.Add(Value(cell, strings));
        }

        return [.. cells];
    }

    /// <summary>Parses a cell column reference.</summary>
    /// <param name="reference">A1 reference.</param>
    /// <returns>Zero-based column.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static int Column(string reference)
    {
        var column = 0;
        var index = 0;
        while (index < reference.Length && reference[index] is >= 'A' and <= 'Z')
        {
            column = checked((column * AlphabetLength) + reference[index] - 'A' + 1);
            index++;
        }

        if (column == 0 || !int.TryParse(reference.AsSpan(index), out var row) || row is < 1 or > MaximumRows)
        {
            throw new InvalidDataException("Invalid cell reference.");
        }

        return column - 1;
    }

    /// <summary>Decodes stored or cached cell data without evaluating formulas.</summary>
    /// <param name="cell">Cell XML.</param>
    /// <param name="strings">Shared strings.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static object? Value(XElement cell, string[] strings)
    {
        var type = (string?)cell.Attribute("t");
        if (type == "inlineStr")
        {
            return Text(cell);
        }

        var text = FindElement(cell.Elements(), "v", null, null)?.Value;
        if (text is null)
        {
            return null;
        }

        return type switch
        {
            "s" => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && (uint)index < (uint)strings.Length
                ? strings[index]
                : throw new InvalidDataException("Invalid shared string index."),
            "b" => text switch { "1" => true, "0" => false, _ => throw new InvalidDataException("Invalid boolean cell.") },
            "str" or "e" or "d" => text,
            _ => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Finds a matching XML element without query allocations.</summary>
    /// <param name="elements">Candidates.</param>
    /// <param name="name">Element name.</param>
    /// <param name="attribute">Optional attribute name.</param>
    /// <param name="value">Optional required value.</param>
    /// <returns>First matching element.</returns>
    private static XElement? FindElement(IEnumerable<XElement> elements, string name, string? attribute, string? value)
    {
        foreach (var element in elements)
        {
            if (element.Name.LocalName == name && (value is null || attribute is null || (string?)element.Attribute(attribute) == value))
            {
                return element;
            }
        }

        return null;
    }

    /// <summary>Finds an attribute by local name.</summary>
    /// <param name="element">Element.</param>
    /// <param name="name">Local name.</param>
    /// <returns>Attribute value.</returns>
    private static string? FindAttribute(XElement element, string name)
    {
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Name.LocalName == name)
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>Concatenates rich text runs.</summary>
    /// <param name="element">Container.</param>
    /// <returns>Combined text.</returns>
    private static string Text(XElement element)
    {
        var text = new System.Text.StringBuilder();
        foreach (var descendant in element.Descendants())
        {
            if (descendant.Name.LocalName == "t")
            {
                _ = text.Append(descendant.Value);
            }
        }

        return text.ToString();
    }
}
