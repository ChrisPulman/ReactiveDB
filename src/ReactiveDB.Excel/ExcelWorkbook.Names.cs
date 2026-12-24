// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Reads defined names from XLSX workbook metadata.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Reads defined names in workbook order without closing the source.</summary>
    /// <param name="stream">Readable XLSX stream.</param>
    /// <returns>Workbook and worksheet scoped defined names.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="InvalidDataException">Workbook metadata is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<IReadOnlyList<ExcelDefinedName>> ReadDefinedNamesAsync(Stream stream) =>
        ReadDefinedNamesAsync(stream, CancellationToken.None);

    /// <summary>Reads defined names in workbook order without closing the source.</summary>
    /// <param name="stream">Readable XLSX stream.</param>
    /// <param name="cancellationToken">Cancellation during metadata reading.</param>
    /// <returns>Workbook and worksheet scoped defined names.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="InvalidDataException">Workbook metadata is invalid.</exception>
    public static async Task<IReadOnlyList<ExcelDefinedName>> ReadDefinedNamesAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        ValidatePackage(archive);
        var workbook = await LoadAsync(Entry(archive, "xl/workbook.xml"), cancellationToken).ConfigureAwait(false);
        var relationships = await LoadAsync(Entry(archive, "xl/_rels/workbook.xml.rels"), cancellationToken).ConfigureAwait(false);
        return DefinedNames(archive, workbook, relationships, cancellationToken);
    }

    /// <summary>Validates workbook sheets and direct defined-name declarations.</summary>
    /// <param name="archive">Validated workbook package.</param>
    /// <param name="workbook">Parsed workbook metadata.</param>
    /// <param name="relationships">Parsed workbook relationships.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Validated defined names.</returns>
    /// <exception cref="InvalidDataException">A defined name or worksheet is invalid.</exception>
    private static ReadOnlyCollection<ExcelDefinedName> DefinedNames(ZipArchive archive, XElement workbook, XElement relationships, CancellationToken token)
    {
        if (workbook.Name.LocalName != "workbook")
        {
            throw new InvalidDataException("Invalid workbook metadata root.");
        }

        var indexed = IndexRelationships(relationships, token);
        var sheets = ResolveSheets(archive, workbook, indexed, token);
        var result = new List<ExcelDefinedName>();
        var seen = new HashSet<string>?[sheets.Count + 1];
        var ns = workbook.Name.Namespace;
        foreach (var container in workbook.Elements(ns + "definedNames"))
        {
            foreach (var element in container.Elements(ns + "definedName"))
            {
                token.ThrowIfCancellationRequested();
                result.Add(DefinedName(element, sheets, seen));
            }
        }

        token.ThrowIfCancellationRequested();
        return result.AsReadOnly();
    }

    /// <summary>Validates one defined name and records its scoped identity.</summary>
    /// <param name="element">Defined-name declaration.</param>
    /// <param name="sheets">Worksheets in workbook order.</param>
    /// <param name="seen">Names already encountered by scope.</param>
    /// <returns>The validated defined name.</returns>
    /// <exception cref="InvalidDataException">The declaration is invalid or duplicated.</exception>
    private static ExcelDefinedName DefinedName(XElement element, List<(string Name, ZipArchiveEntry Entry)> sheets, HashSet<string>?[] seen)
    {
        var name = (string?)element.Attribute("name");
        var expression = element.Value;
        if (element.HasElements || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(expression))
        {
            throw new InvalidDataException("Defined name or expression is invalid.");
        }

        var scopeIndex = DefinedNameScope(element, sheets.Count);
#if NET11_0_OR_GREATER
        var names = seen[scopeIndex + 1] ??= [with(StringComparer.OrdinalIgnoreCase)];
#else
        var names = seen[scopeIndex + 1] ??= new(StringComparer.OrdinalIgnoreCase);
#endif
        if (!names.Add(name))
        {
            throw new InvalidDataException("Defined name is duplicated in its scope.");
        }

        var scope = scopeIndex < 0 ? null : sheets[scopeIndex].Name;
        return new(name, expression, scope, DefinedNameHidden(element));
    }

    /// <summary>Resolves an optional zero-based worksheet scope.</summary>
    /// <param name="element">Defined-name declaration.</param>
    /// <param name="sheetCount">Number of workbook sheets.</param>
    /// <returns>The worksheet index or negative one for workbook scope.</returns>
    /// <exception cref="InvalidDataException">The scope index is invalid.</exception>
    private static int DefinedNameScope(XElement element, int sheetCount)
    {
        var value = (string?)element.Attribute("localSheetId");
        if (value is null)
        {
            return -1;
        }

        if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index >= (uint)sheetCount)
        {
            throw new InvalidDataException("Defined name has an invalid worksheet scope.");
        }

        return (int)index;
    }

    /// <summary>Reads the optional hidden flag.</summary>
    /// <param name="element">Defined-name declaration.</param>
    /// <returns>Whether the name is hidden.</returns>
    /// <exception cref="InvalidDataException">The hidden flag is invalid.</exception>
    private static bool DefinedNameHidden(XElement element) => (string?)element.Attribute("hidden") switch
    {
        null or "0" or "false" => false,
        "1" or "true" => true,
        _ => throw new InvalidDataException("Defined name has an invalid hidden flag."),
    };
}
