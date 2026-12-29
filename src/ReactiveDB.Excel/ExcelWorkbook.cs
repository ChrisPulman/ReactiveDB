// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Reads bounded XLSX packages without closing caller-owned streams.</summary>
public static partial class ExcelWorkbook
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

    /// <summary>Default name for single worksheet export.</summary>
    private const string DefaultSheet = "Sheet1";

    /// <summary>Characters prohibited in worksheet names.</summary>
    private static readonly SearchValues<char> Forbidden = SearchValues.Create(":\\/?*[]\r\n\t");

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
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadAsync(Stream stream, string? sheetName, CancellationToken cancellationToken) =>
        ReadValidatedAsync(stream, sheetName, false, cancellationToken);

    /// <summary>Reads the first worksheet. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <returns>Worksheet rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTypedAsync(Stream stream) => ReadTypedAsync(stream, null, CancellationToken.None);

    /// <summary>Reads the first worksheet with cancellation. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Worksheet rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTypedAsync(Stream stream, CancellationToken cancellationToken) => ReadTypedAsync(stream, null, cancellationToken);

    /// <summary>Reads a named worksheet. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <returns>Worksheet rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTypedAsync(Stream stream, string? sheetName) => ReadTypedAsync(stream, sheetName, CancellationToken.None);

    /// <summary>Reads worksheet rows with cancellation. Decodes styled serials and ISO dates.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Worksheet rows.</returns>
    /// <exception cref="ArgumentNullException">Stream is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTypedAsync(Stream stream, string? sheetName, CancellationToken cancellationToken) =>
        ReadValidatedAsync(stream, sheetName, true, cancellationToken);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <returns>The asynchronous export.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream stream, IAsyncEnumerable<object?[]> rows) =>
        WriteAsync(stream, rows, DefaultSheet, CancellationToken.None);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <param name="cancellationToken">Cancellation for enumeration and output.</param>
    /// <returns>The asynchronous export.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream stream, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken) =>
        WriteAsync(stream, rows, DefaultSheet, cancellationToken);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <returns>The asynchronous export.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream stream, IAsyncEnumerable<object?[]> rows, string sheetName) =>
        WriteAsync(stream, rows, sheetName, CancellationToken.None);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <param name="cancellationToken">Cancellation for enumeration and output.</param>
    /// <returns>The asynchronous export.</returns>
    /// <exception cref="ArgumentException">The workbook input is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream stream, IAsyncEnumerable<object?[]> rows, string sheetName, CancellationToken cancellationToken) =>
        WriteValidatedAsync(stream, rows, sheetName, false, cancellationToken);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure. Writes temporal values as styled serials.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <returns>The asynchronous export.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteTypedAsync(Stream stream, IAsyncEnumerable<object?[]> rows) =>
        WriteTypedAsync(stream, rows, DefaultSheet, CancellationToken.None);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure. Writes temporal values as styled serials.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <param name="cancellationToken">Cancellation for enumeration and output.</param>
    /// <returns>The asynchronous export.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteTypedAsync(Stream stream, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken) =>
        WriteTypedAsync(stream, rows, DefaultSheet, cancellationToken);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure. Writes temporal values as styled serials.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <returns>The asynchronous export.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteTypedAsync(Stream stream, IAsyncEnumerable<object?[]> rows, string sheetName) =>
        WriteTypedAsync(stream, rows, sheetName, CancellationToken.None);

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure. Writes temporal values as styled serials.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <param name="cancellationToken">Cancellation for enumeration and output.</param>
    /// <returns>The asynchronous export.</returns>
    /// <exception cref="ArgumentException">The workbook input is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteTypedAsync(Stream stream, IAsyncEnumerable<object?[]> rows, string sheetName, CancellationToken cancellationToken) =>
        WriteValidatedAsync(stream, rows, sheetName, true, cancellationToken);

    /// <summary>Retains finite floating-point values beyond decimal range or scientific precision.</summary>
    /// <param name="text">Numeric cell contents.</param>
    /// <returns>A decimal where possible or a finite double.</returns>
    /// <exception cref="InvalidDataException">The text is no number, or the number is not finite.</exception>
    internal static object Number(string text)
    {
        var exact = decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number);
        if (exact && !text.AsSpan().ContainsAny('e', 'E'))
        {
            return number;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
        {
            throw new InvalidDataException("Invalid or nonfinite worksheet number.");
        }

        // A decimal conversion must preserve the stored floating-point value exactly.
        return exact && BitConverter.DoubleToInt64Bits((double)number) == BitConverter.DoubleToInt64Bits(value) ? number : value;
    }

    /// <summary>Reads worksheet rows with cancellation.</summary>
    /// <param name="stream">Caller-owned XLSX stream.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Worksheet rows.</returns>
    /// <exception cref="ArgumentNullException">Stream is null.</exception>
    private static IAsyncEnumerable<object?[]> ReadValidatedAsync(Stream stream, string? sheetName, bool typed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return ReadCoreAsync(stream, sheetName, typed, cancellationToken);
    }

    /// <summary>Streams rows into a new single-sheet XLSX archive. Discard partial output on failure.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="rows">Physical worksheet rows.</param>
    /// <param name="sheetName">Worksheet name.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="cancellationToken">Cancellation for enumeration and output.</param>
    /// <returns>The asynchronous export.</returns>
    /// <exception cref="ArgumentException">The workbook input is invalid.</exception>
    private static Task WriteValidatedAsync(Stream stream, IAsyncEnumerable<object?[]> rows, string sheetName, bool typed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);
        ValidateDestination(stream);
        ValidateName(sheetName);
        return WriteCoreAsync(stream, [new ExcelWorksheet(sheetName, rows)], typed, cancellationToken);
    }

    /// <summary>Validates a caller-owned workbook destination.</summary>
    /// <param name="stream">Destination stream.</param>
    /// <exception cref="ArgumentException">The destination is not writable.</exception>
    private static void ValidateDestination(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("The destination must be writable.", nameof(stream));
        }
    }

    /// <summary>Validates a worksheet name.</summary>
    /// <param name="sheetName">Worksheet name.</param>
    /// <exception cref="ArgumentException">The worksheet name is invalid.</exception>
    private static void ValidateName(string sheetName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);
        if (sheetName.Length > 31 || sheetName[0] == '\'' || sheetName[^1] == '\'' || sheetName.AsSpan().ContainsAny(Forbidden))
        {
            throw new ArgumentException("Invalid worksheet name.", nameof(sheetName));
        }

        _ = XmlConvert.VerifyXmlChars(sheetName);
    }

    /// <summary>Writes workbook metadata and each worksheet sequentially.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="sheets">Validated worksheet sources.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="cancellationToken">Export cancellation.</param>
    /// <returns>The asynchronous export.</returns>
    /// <exception cref="ArgumentException">The workbook input is invalid.</exception>
    private static async Task WriteCoreAsync(Stream stream, ExcelWorksheet[] sheets, bool typed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        await ExcelParts.WriteAsync(archive, sheets, typed, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < sheets.Length; index++)
        {
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            var sheet = sheets[index];
            var rows = await WriteSheetAsync(archive, $"xl/worksheets/sheet{number}.xml", sheet, typed, cancellationToken).ConfigureAwait(false);
            if (sheet.Table is { } table)
            {
                await ExcelTableParts.WriteAsync(archive, number, table, rows, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Validates worksheet dimensions and structured row width.</summary>
    /// <param name="row">Current data row.</param>
    /// <param name="count">Physical row ordinal.</param>
    /// <param name="columns">Optional table header.</param>
    /// <exception cref="ArgumentException">The worksheet input is invalid.</exception>
    /// <exception cref="InvalidDataException">A row differs from the table width.</exception>
    private static void ValidateExportRow(object?[] row, int count, IReadOnlyList<string>? columns)
    {
        if (row is null || row.Length > MaximumColumns || count > MaximumRows)
        {
            throw new ArgumentException("Missing row or worksheet dimensions exceeded.", nameof(row));
        }

        if (columns is not null && row.Length != columns.Count)
        {
            throw new InvalidDataException("Row width differs from the declared table schema.");
        }
    }

    /// <summary>Emits column labels as bounded chunks of literal inline cells.</summary>
    /// <param name="writer">Worksheet destination.</param>
    /// <param name="buffer">Shared worksheet buffer.</param>
    /// <param name="columns">Validated column labels.</param>
    /// <param name="cancellationToken">Export cancellation.</param>
    /// <returns>The pending header write.</returns>
    private static async ValueTask WriteHeaderAsync(StreamWriter writer, StringBuilder buffer, IReadOnlyList<string> columns, CancellationToken cancellationToken)
    {
        const int chunkSize = 8192;
        _ = buffer.Append("<row>");
        for (var index = 0; index < columns.Count; index++)
        {
            ExcelCells.Append(buffer, columns[index], false);
            if (buffer.Length < chunkSize)
            {
                continue;
            }

            await writer.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            _ = buffer.Clear();
        }

        _ = buffer.Append("</row>");
    }

    /// <summary>Writes worksheet data in bounded chunks.</summary>
    /// <param name="archive">Destination archive.</param>
    /// <param name="path">Worksheet part path.</param>
    /// <param name="sheet">Source rows and optional table metadata.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="cancellationToken">Export cancellation.</param>
    /// <returns>The physical row count including any generated header.</returns>
    /// <exception cref="InvalidDataException">A row differs from the table width.</exception>
    /// <exception cref="ArgumentException">The worksheet input is invalid.</exception>
    private static async Task<int> WriteSheetAsync(ZipArchive archive, string path, ExcelWorksheet sheet, bool typed, CancellationToken cancellationToken)
    {
        const int chunkSize = 8192;
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        await using var output = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var writer = new StreamWriter(output, Encoding.UTF8, chunkSize, leaveOpen: true);
        var buffer = new StringBuilder(chunkSize);
        _ = buffer.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        var columns = sheet.Table?.Columns;
        var count = 0;
        if (columns is not null)
        {
            await WriteHeaderAsync(writer, buffer, columns, cancellationToken).ConfigureAwait(false);
            count++;
        }

        await using var cursor = sheet.Rows.GetAsyncEnumerator(cancellationToken);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = cursor.Current;
            count++;
            ValidateExportRow(row, count, columns);

            _ = buffer.Append("<row>");
            foreach (var cell in row)
            {
                ExcelCells.Append(buffer, cell, typed);
                if (buffer.Length < chunkSize)
                {
                    continue;
                }

                await writer.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
                _ = buffer.Clear();
            }

            _ = buffer.Append("</row>");
            if (buffer.Length < chunkSize)
            {
                continue;
            }

            await writer.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            _ = buffer.Clear();
        }

        _ = buffer.Append("</sheetData>");
        if (columns is not null)
        {
            _ = buffer.Append("""<tableParts count="1"><tablePart xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:id="rId1"/></tableParts>""");
        }

        _ = buffer.Append("</worksheet>");
        await writer.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return count;
    }

    /// <summary>Reads physical worksheet rows, preserving missing cells as null.</summary>
    /// <param name="stream">Readable, seekable XLSX stream, left open.</param>
    /// <param name="sheetName">Sheet name, or null for the first sheet.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="cancellationToken">Cancellation between XML operations.</param>
    /// <returns>Rows of strings, booleans, decimals, doubles or null values.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static async IAsyncEnumerable<object?[]> ReadCoreAsync(
        Stream stream,
        string? sheetName,
        bool typed,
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
        var target = ResolveWorksheet(archive, relation);
        var strings = await CellContextAsync(archive, workbook, typed, cancellationToken).ConfigureAwait(false);
        await foreach (var row in ReadRowsAsync(target, (strings, cancellationToken)).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Streams one worksheet using the archive's shared strings.</summary>
    /// <param name="entry">Resolved worksheet.</param>
    /// <param name="context">Shared strings and the combined cancellation token for this scan.</param>
    /// <returns>Physical rows in order.</returns>
    private static async IAsyncEnumerable<object?[]> ReadRowsAsync(ZipArchiveEntry entry, (ExcelCellContext Strings, CancellationToken Token) context)
    {
        var (strings, cancellationToken) = context;
        await using var input = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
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
    /// <param name="strings">Shared strings and temporal styles.</param>
    /// <returns>Cell values including sparse null slots.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static object?[] ReadRow(XElement row, ExcelCellContext strings)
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
            if (column < cells.Count || column == MaximumColumns)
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
        while (index < reference.Length && column <= MaximumColumns && reference[index] is >= 'A' and <= 'Z')
        {
            column = (column * AlphabetLength) + reference[index] - 'A' + 1;
            index++;
        }

        if (column is 0 or > MaximumColumns || !int.TryParse(reference.AsSpan(index), out var row) || row is < 1 or > MaximumRows)
        {
            throw new InvalidDataException("Invalid cell reference.");
        }

        return column - 1;
    }

    /// <summary>Decodes stored or cached cell data without evaluating formulas.</summary>
    /// <param name="cell">Cell XML.</param>
    /// <param name="strings">Shared strings and temporal styles.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">Workbook data is invalid.</exception>
    private static object? Value(XElement cell, ExcelCellContext strings)
    {
        var type = (string?)cell.Attribute("t");
        if (type == "inlineStr")
        {
            return Text(cell);
        }

        var text = cell.Element(cell.Name.Namespace + "v")?.Value;
        return ScalarCell(type, (string?)cell.Attribute("s"), text, strings);
    }

    /// <summary>Converts a scalar cell or cached formula result.</summary>
    /// <param name="type">Cell kind.</param>
    /// <param name="style">Optional style index.</param>
    /// <param name="text">Stored value.</param>
    /// <param name="strings">Shared strings and temporal styles.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The scalar encoding is invalid.</exception>
    private static object? ScalarCell(string? type, string? style, string? text, ExcelCellContext strings)
    {
        if (text is null)
        {
            return null;
        }

        return type switch
        {
            "s" => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && (uint)index < (uint)strings.Shared.Length
                ? strings.Shared[index]
                : throw new InvalidDataException("Invalid shared string index."),
            "b" => text switch { "1" => true, "0" => false, _ => throw new InvalidDataException("Invalid boolean cell.") },
            "str" or "e" => text,
            "d" => strings.Formats is null ? text : ExcelIso.Parse(text),
            _ => strings.Numeric(style, text),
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
        var text = new StringBuilder();
        foreach (var descendant in element.Descendants())
        {
            // Phonetic guides repeat the reading of the visible text.
            if (descendant.Name.LocalName == "t" && descendant.Parent!.Name.LocalName != "rPh")
            {
                _ = text.Append(descendant.Value);
            }
        }

        return ExcelText.Decode(text.ToString());
    }
}
