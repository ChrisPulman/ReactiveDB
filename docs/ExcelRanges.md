# Reading an Excel range

`ExcelWorkbook.ReadRangeAsync` reads a rectangular A1 range from a worksheet and returns `IAsyncEnumerable<object?[]>`. Install `ReactiveDB.Excel` and import `ReactiveDB`. Pass a readable, seekable XLSX stream, a range, an optional worksheet name and a cancellation token. A null or omitted sheet name selects the first sheet. A supplied name selects that sheet as in `ReadAsync`.

See the [streaming example](ExcelInterchange.md#reading-a-rectangle).

Other overloads accept `(stream, range)`, `(stream, range, sheetName)` or `(stream, range, cancellationToken)`. The stream stays open when enumeration completes, is disposed early, fails or is canceled. Rewind it before starting another read. See [Excel interchange](ExcelInterchange.md) for sheet selection, supported cell values and package limits.

## Range syntax

A range is one cell such as `A1`, or two inclusive endpoints such as `B2:D4`. Column letters are ASCII and case-insensitive. An optional `$` may precede either the column or row component, so `$B2`, `b$2` and `$B$2` all identify the same cell. Rows start at 1 and the maximum cell is `XFD1048576`.

Whitespace, sheet prefixes, zero or leading-zero row numbers, missing components, out-of-bounds addresses and reversed endpoints are invalid. For example, `A0`, `A01`, `D4:B2` and `Report!A1` are not accepted. A null stream or range raises `ArgumentNullException`. An invalid range raises `ArgumentException`.

## Rows, cost and failures

The reader yields one array for every row in the requested inclusive rectangle, including missing worksheet rows. Each array has exactly the requested width. Missing cells and missing rows appear as nulls in their corresponding positions. A single-cell range therefore yields one array containing one value, even if that cell is absent. Existing cell conversions are the same as in `ReadAsync`.

Physical row coordinates use the row's `r` attribute, or the previous row number plus one when it is absent. Rows must increase strictly within Excel's row bounds. A cell without a reference follows the previous cell in its row, starting at column A. Explicit cell references must increase and match their owning row. Malformed coordinates raise `InvalidDataException` when encountered.

The worksheet is scanned to locate the requested rows, and cell payloads outside the selected range are not decoded. Reading stops after the last selected row, so later malformed rows are not examined. There is no total-cell limit for a rectangle that the caller requests. A rectangle that the workbook declares, as a table or a defined name, is limited to 16,777,216 cells. Output is produced one fixed-width row at a time, but a wide range allocates a wide array for each row and a tall range can require substantial time and output. Existing workbook package limits still apply. Workbook metadata and the shared string table are read before the first result.

Enumeration can fail after earlier rows have been delivered because of malformed selected content, invalid examined coordinates, I/O failure or cancellation. Stage results before publishing them if an application requires an all-or-nothing import.

## Measuring range reads

Run `dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter '*ExcelRangeBenchmarks*' --inProcess --warmupCount 5 --iterationCount 8 --iterationTime 500`. Setup verifies each checksum for C17:E32 on a dense, 4,096-row worksheet with 16 numeric columns.

| Reader | Mean | Allocated |
| --- | ---: | ---: |
| Read every physical row | 46.20 ms | 27,402 KiB |
| Read complete rows through row 32 | 446 µs | 525 KiB |
| Project C17:E32 | 290 µs | 383 KiB |

These local Windows x64 .NET 10 measurements exclude disk I/O. The early stop is valid for this dense fixture. On sparse sheets the physical row count can differ from the row coordinate. Reading a rectangle near the end still requires scanning the preceding XML.
