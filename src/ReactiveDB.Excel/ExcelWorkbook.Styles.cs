// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Reads temporal workbook metadata once per scan.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Loads optional style metadata alongside shared text.</summary>
    /// <param name="archive">Workbook package.</param>
    /// <param name="workbook">Loaded workbook metadata.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Reusable cell decoding context.</returns>
    /// <exception cref="InvalidDataException">The workbook contains invalid temporal metadata or values.</exception>
    private static async Task<ExcelCellContext> CellContextAsync(ZipArchive archive, XElement workbook, bool typed, CancellationToken token)
    {
        var shared = await SharedStringsAsync(archive, token).ConfigureAwait(false);
        if (!typed)
        {
            return new(shared, null, false);
        }

        var properties = FindElement(workbook.Elements(), "workbookPr", null, null);
        var date1904 = ((string?)properties?.Attribute("date1904")) switch
        {
            null or "0" or "false" => false,
            "1" or "true" => true,
            _ => throw new InvalidDataException("Invalid workbook date system."),
        };
        var formats = archive.GetEntry("xl/styles.xml") is { } entry
            ? ReadFormats(await LoadAsync(entry, token).ConfigureAwait(false), token)
            : [ExcelTemporalKind.Number];
        return new(shared, formats, date1904);
    }

    /// <summary>Maps cell style indexes to temporal categories.</summary>
    /// <param name="styles">Style sheet root.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Indexed number formats.</returns>
    /// <exception cref="InvalidDataException">The workbook contains invalid temporal metadata or values.</exception>
    private static ExcelTemporalKind[] ReadFormats(XElement styles, CancellationToken token)
    {
        var ns = styles.Name.Namespace;
        var custom = new Dictionary<int, ExcelTemporalKind>();
        foreach (var format in styles.Elements(ns + "numFmts").Elements(ns + "numFmt"))
        {
            token.ThrowIfCancellationRequested();
            var id = ExcelCellContext.Identifier((string?)format.Attribute("numFmtId"));
            var code = (string?)format.Attribute("formatCode") ?? throw new InvalidDataException("Missing number format code.");
            if (!custom.TryAdd(id, ExcelNumberFormat.Custom(code)))
            {
                throw new InvalidDataException("Duplicate number format identifier.");
            }
        }

        var result = new List<ExcelTemporalKind>();
        foreach (var style in styles.Elements(ns + "cellXfs").Elements(ns + "xf"))
        {
            token.ThrowIfCancellationRequested();
            var id = ExcelCellContext.Identifier((string?)style.Attribute("numFmtId") ?? "0");
            result.Add(custom.TryGetValue(id, out var kind) ? kind : ExcelNumberFormat.BuiltIn(id));
        }

        return result.Count == 0 ? [ExcelTemporalKind.Number] : [.. result];
    }
}
