# Reading and writing Excel tables

`ReactiveDB.Excel` discovers and reads structured XLSX tables through `ExcelWorkbook`. Import `ReactiveDB` and provide a readable workbook stream. The stream remains caller-owned and open after discovery or reading, including on failure or cancellation.

`ReadTablesAsync(stream[, cancellationToken])` returns a `Task<IReadOnlyList<ExcelTable>>`. Each `ExcelTable` has `Name`, `SheetName`, `Reference`, `Columns`, `HeaderRowCount` and `TotalsRowCount`. `Name` is the table's required display name. `Reference` is its A1 rectangle, and `Columns` lists the declared column names in order. Discovery scans worksheet XML for table references without materializing cell values. It follows referenced table parts and ignores orphan table parts.

Use `ReadTableAsync(stream, tableName[, cancellationToken])` for an `IAsyncEnumerable<object?[]>` of data rows. `ReadTableTypedAsync` has the same arguments and selection but applies the typed cell conversions described in [Excel interchange](ExcelInterchange.md#typed-date-and-time-values). Both exclude the table header and totals rows. An absent header count defaults to one and an absent totals count to zero. Each count may be zero or one, and a table may have no data rows. Table lookup is case-insensitive across the workbook. Each data-row coordinate yields an array with the table width. Missing cells and missing worksheet rows appear as nulls.

The following example discovers tables and then reads one by display name. The input is seekable and rewound between operations.

    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using ReactiveDB;

    public static class ExcelTableExample
    {
        public static async Task PrintAsync(CancellationToken cancellationToken)
        {
            await using var input = File.OpenRead("sensors.xlsx");
            var tables = await ExcelWorkbook.ReadTablesAsync(input, cancellationToken);
            foreach (ExcelTable table in tables)
            {
                Console.WriteLine($"{table.Name} on {table.SheetName}: {table.Reference}");
                Console.WriteLine(string.Join(", ", table.Columns));
            }

            input.Position = 0;
            await foreach (var row in ExcelWorkbook.ReadTableTypedAsync(input, "Sensors", cancellationToken))
            {
                Console.WriteLine(string.Join(" | ", row));
            }
        }
    }

The example expects a table named `Sensors`. Use `ReadTableAsync` in the loop for the legacy cell conversions. Rewind a seekable input before a subsequent operation. A forward-only source can be read using ZIP buffering, but it must be reopened for another operation.

## Exporting a structured table

Set `ExcelWorksheet.Table` to an `ExcelTableOptions` containing the table name and ordered column names, then call `ExcelWorkbook.WriteSheetsAsync`. Use `WriteSheetsTypedAsync` for typed date and time output. Both writers accept a mixture of ordinary worksheets and table worksheets. There is no separate table-writing method.

The writer generates the header row from the supplied column names. Supply data rows only, with exactly one value per column. The table includes an auto-filter and uses `TableStyleMedium2`. It has no totals row. An empty data stream still produces a header-only table, such as `A1:B1` for two columns.

    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using ReactiveDB;

    public static class ExcelTableExportExample
    {
        public static async Task WriteAsync(Stream output, CancellationToken token)
        {
            var sheet = new ExcelWorksheet("Data", Rows())
            {
                Table = new ExcelTableOptions("Sensors", new[] { "Id", "Value" })
            };
            await ExcelWorkbook.WriteSheetsAsync(output, new[] { sheet }, token);
        }

        private static async IAsyncEnumerable<object?[]> Rows()
        {
            await Task.CompletedTask;
            yield return new object?[] { 1M, 10M };
            yield return new object?[] { 2M, 20M };
        }
    }

The output stream remains caller-owned. Use a fresh writable output and dispose it when your application is finished. Header text uses the workbook's normal text encoding, including preservation of characters requiring Excel text escapes.

Export table names must be 1–255 characters, start with a letter or underscore, and contain only letters, digits, underscores or periods afterward. Names must be unique across the workbook ignoring case. Valid A1 addresses and R1C1-style reference names are reserved, including `R`, `C`, `RC`, `R1C1`, `R1C` and `RC1`. Column names must be nonblank, valid XML text, no longer than 255 characters, and unique ignoring case within the table. A table requires 1–16,384 columns.

The writer validates and snapshots table names and column definitions before writing output. Invalid definitions raise `ArgumentException` or an argument exception subtype, including `ArgumentNullException` for required null arguments. A package requiring more than 4,096 ZIP parts raises `ArgumentOutOfRangeException`; each table adds two parts, so table worksheets reduce the available sheet count compared with plain worksheets. Data rows with the wrong width raise `InvalidDataException` when encountered during export.

Metadata is prepared once, while data rows are consumed from their asynchronous streams. Export cost depends on cell count, text sizes, ZIP compression and the extra table parts. Pass cancellation to the writer; source enumeration and writing can fail or be cancelled after bytes have already been emitted. Write to a temporary destination and publish only after successful completion when partial output must not become visible. Cancellation does not rewind or repair an incomplete workbook.

## Read validation and limits

Table names must be nonblank and unique ignoring case across the workbook. Each table must declare an in-bounds A1 rectangle and one nonblank, case-insensitively unique column name for each column in that rectangle. If the table declares a column count, it must match the actual number of column declarations. Header and totals counts must each be zero or one and together fit within the rectangle.

Discovery checks table-part references and their relationships. Missing parts or relationships, duplicate or missing relationship identifiers, inconsistent declared counts, invalid table definitions and duplicate names raise `InvalidDataException`. A worksheet without table parts contributes no tables. Relationships must be internal table relationships. Relative table targets and package-root targets are supported, but external targets, paths escaping the package and targets containing backslashes, percent escapes, colons, queries or fragments are rejected.

Null stream or table-name arguments raise `ArgumentNullException`. A whitespace table name raises `ArgumentException`, and a requested table that does not exist raises `KeyNotFoundException`. Discovery and reading can also fail on malformed workbook XML, I/O errors or cancellation. As with other streaming readers, an error can occur after earlier data rows have been returned. Stage results before publishing when an import must be atomic.

The workbook reader's package limits apply, including 4,096 ZIP entries and 128 MiB total uncompressed package data. Worksheet addresses are bounded by 1,048,576 rows and 16,384 columns. A table or defined name with more than 16,777,216 cells raises `InvalidDataException` when its rows are read, and so do invalid numbers in cells. Discovery scans worksheet XML and table metadata, so its cost depends on workbook size. See [Excel ranges](ExcelRanges.md) and [Excel interchange](ExcelInterchange.md) for address rules, cell conversions and other reader limits.
