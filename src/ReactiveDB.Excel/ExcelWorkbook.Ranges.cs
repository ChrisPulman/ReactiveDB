// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Projects worksheet rectangles using physical spreadsheet coordinates.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeAsync(Stream stream, string range) =>
        ReadRangeAsync(stream, range, null, CancellationToken.None);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <param name="cancellationToken">Cancellation during the scan.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeAsync(Stream stream, string range, CancellationToken cancellationToken) =>
        ReadRangeAsync(stream, range, null, cancellationToken);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <param name="sheetName">Exact sheet name or null for the first sheet.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeAsync(Stream stream, string range, string? sheetName) =>
        ReadRangeAsync(stream, range, sheetName, CancellationToken.None);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <param name="sheetName">Exact sheet name or null for the first sheet.</param>
    /// <param name="cancellationToken">Cancellation during the scan.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    /// <exception cref="ArgumentException">The stream or rectangle is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeAsync(Stream stream, string range, string? sheetName, CancellationToken cancellationToken) =>
        ReadRangeValidatedAsync(stream, range, sheetName, false, cancellationToken);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeTypedAsync(Stream stream, string range) =>
        ReadRangeTypedAsync(stream, range, null, CancellationToken.None);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <param name="cancellationToken">Cancellation during the scan.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeTypedAsync(Stream stream, string range, CancellationToken cancellationToken) =>
        ReadRangeTypedAsync(stream, range, null, cancellationToken);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <param name="sheetName">Exact sheet name or null for the first sheet.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeTypedAsync(Stream stream, string range, string? sheetName) =>
        ReadRangeTypedAsync(stream, range, sheetName, CancellationToken.None);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <param name="sheetName">Exact sheet name or null for the first sheet.</param>
    /// <param name="cancellationToken">Cancellation during the scan.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    /// <exception cref="ArgumentException">The stream or rectangle is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadRangeTypedAsync(Stream stream, string range, string? sheetName, CancellationToken cancellationToken) =>
        ReadRangeValidatedAsync(stream, range, sheetName, true, cancellationToken);

    /// <summary>Reads a single cell or inclusive A1 rectangle, padding missing coordinates with nulls.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="range">Cell or rectangle such as B3 or B3:D12.</param>
    /// <param name="sheetName">Exact sheet name or null for the first sheet.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="cancellationToken">Cancellation during the scan.</param>
    /// <returns>One fixed-width array per requested row.</returns>
    /// <exception cref="ArgumentException">The stream or rectangle is invalid.</exception>
    private static IAsyncEnumerable<object?[]> ReadRangeValidatedAsync(Stream stream, string range, string? sheetName, bool typed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return ScanRangeAsync(stream, ExcelRectangle.Parse(range), sheetName, typed, cancellationToken);
    }

    /// <summary>Streams selected rows and emits blanks for gaps without expanding the worksheet.</summary>
    /// <param name="stream">XLSX source.</param>
    /// <param name="range">Validated bounds.</param>
    /// <param name="sheetName">Worksheet name or null.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="token">Combined cancellation token.</param>
    /// <returns>Projected rows.</returns>
    private static async IAsyncEnumerable<object?[]> ScanRangeAsync(
        Stream stream,
        ExcelRectangle range,
        string? sheetName,
        bool typed,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        ValidatePackage(archive);
        var workbook = await LoadAsync(Entry(archive, "xl/workbook.xml"), token).ConfigureAwait(false);
        var entry = await RangeEntryAsync(archive, workbook, sheetName, token).ConfigureAwait(false);
        var strings = await CellContextAsync(archive, workbook, typed, token).ConfigureAwait(false);
        await using var input = await entry.OpenAsync(token).ConfigureAwait(false);
        using var reader = CreateReader(input);
        var next = range.Start.Row;
        var width = range.End.Column - range.Start.Column + 1;
        var physical = 0;
        var inData = false;
        while (next <= range.End.Row && await reader.ReadAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (!IsDataRow(reader, ref inData))
            {
                continue;
            }

            physical = RowNumber(reader.GetAttribute("r"), physical);
            if (physical > range.End.Row)
            {
                break;
            }

            if (physical < next)
            {
                continue;
            }

            while (next < physical)
            {
                token.ThrowIfCancellationRequested();
                yield return new object?[width];
                next++;
            }

            token.ThrowIfCancellationRequested();
            var cells = new object?[width];
            using (var row = reader.ReadSubtree())
            {
                await ProjectAsync(row, cells, new(range.Start.Column, physical), strings, token).ConfigureAwait(false);
            }

            yield return cells;
            next++;
        }

        while (next <= range.End.Row)
        {
            token.ThrowIfCancellationRequested();
            yield return new object?[width];
            next++;
        }
    }

    /// <summary>Ignores extension nodes and row-like elements outside the worksheet data.</summary>
    /// <param name="reader">Worksheet XML cursor.</param>
    /// <param name="inData">Whether the active worksheet section contains cells.</param>
    /// <returns>Whether the cursor is on a direct row child of sheetData.</returns>
    private static bool IsDataRow(XmlReader reader, ref bool inData)
    {
        const int rowDepth = 2;
        if (reader.Depth == 1)
        {
            inData = reader.LocalName == "sheetData";
        }

        return inData && reader.Depth == rowDepth && reader.NodeType == XmlNodeType.Element && reader.LocalName == "row";
    }

    /// <summary>Resolves just the requested worksheet inside the current archive.</summary>
    /// <param name="archive">Validated package.</param>
    /// <param name="workbook">Loaded workbook metadata.</param>
    /// <param name="sheetName">Worksheet name or null.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Selected worksheet entry.</returns>
    /// <exception cref="InvalidDataException">The worksheet relationship is missing or external.</exception>
    private static async Task<ZipArchiveEntry> RangeEntryAsync(ZipArchive archive, XElement workbook, string? sheetName, CancellationToken token)
    {
        var sheet = FindElement(workbook.Descendants(), "sheet", "name", sheetName)
            ?? throw new InvalidDataException("The requested worksheet does not exist.");
        var id = FindAttribute(sheet, "id") ?? throw new InvalidDataException("Missing worksheet identifier.");
        var relations = await LoadAsync(Entry(archive, "xl/_rels/workbook.xml.rels"), token).ConfigureAwait(false);
        var relation = FindElement(relations.Descendants(), "Relationship", "Id", id)
            ?? throw new InvalidDataException("Missing worksheet relationship.");
        if ((string?)relation.Attribute("TargetMode") == "External")
        {
            throw new InvalidDataException("External worksheets are unsupported.");
        }

        return Entry(archive, ResolveTarget((string?)relation.Attribute("Target") ?? string.Empty));
    }

    /// <summary>Checks explicit coordinates or infers the next physical row.</summary>
    /// <param name="text">Optional row attribute.</param>
    /// <param name="previous">Previous physical row.</param>
    /// <returns>One-based row number.</returns>
    /// <exception cref="InvalidDataException">The row is invalid or out of order.</exception>
    private static int RowNumber(string? text, int previous)
    {
        if (text is null)
        {
            return previous + 1;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= previous || number > MaximumRows)
        {
            throw new InvalidDataException("Invalid worksheet row coordinate.");
        }

        return number;
    }

    /// <summary>Decodes values only in the selected columns of one row.</summary>
    /// <param name="reader">Row subtree.</param>
    /// <param name="cells">Result slots.</param>
    /// <param name="start">First selected coordinate in the row.</param>
    /// <param name="strings">Shared string table.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Completion after the row has been consumed.</returns>
    private static async Task ProjectAsync(XmlReader reader, object?[] cells, ExcelAddress start, ExcelCellContext strings, CancellationToken token)
    {
        var previous = 0;
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (reader.Depth != 1 || reader.NodeType != XmlNodeType.Element || reader.LocalName != "c")
            {
                continue;
            }

            previous = RangeColumn(reader.GetAttribute("r"), start.Row, previous);
            var index = previous - start.Column;
            if ((uint)index >= (uint)cells.Length)
            {
                continue;
            }

            using var cell = reader.ReadSubtree();
            var element = await XElement.LoadAsync(cell, LoadOptions.None, token).ConfigureAwait(false);
            cells[index] = Value(element, strings);
        }
    }

    /// <summary>Checks cell ordering and ownership.</summary>
    /// <param name="reference">Optional A1 address.</param>
    /// <param name="row">Owning row.</param>
    /// <param name="previous">Last column seen.</param>
    /// <returns>One-based column.</returns>
    /// <exception cref="InvalidDataException">The cell is invalid or out of order.</exception>
    private static int RangeColumn(string? reference, int row, int previous)
    {
        if (reference is null)
        {
            return previous < MaximumColumns ? previous + 1 : throw new InvalidDataException("Too many columns.");
        }

        if (!ExcelAddress.TryParse(reference, out var address) || address.Row != row || address.Column <= previous)
        {
            throw new InvalidDataException("Invalid worksheet cell coordinate.");
        }

        return address.Column;
    }
}
