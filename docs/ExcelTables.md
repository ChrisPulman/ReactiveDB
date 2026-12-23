# Reading Excel tables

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

## Validation and limits

Table names must be nonblank and unique ignoring case across the workbook. Each table must declare an in-bounds A1 rectangle and one nonblank, case-insensitively unique column name for each column in that rectangle. If the table declares a column count, it must match the actual number of column declarations. Header and totals counts must each be zero or one and together fit within the rectangle.

Discovery checks table-part references and their relationships. Missing parts or relationships, duplicate or missing relationship identifiers, inconsistent declared counts, invalid table definitions and duplicate names raise `InvalidDataException`. A worksheet without table parts contributes no tables. Relationships must be internal table relationships. Relative table targets and package-root targets are supported, but external targets, paths escaping the package and targets containing backslashes, percent escapes, colons, queries or fragments are rejected.

Null stream or table-name arguments raise `ArgumentNullException`. A whitespace table name raises `ArgumentException`, and a requested table that does not exist raises `KeyNotFoundException`. Discovery and reading can also fail on malformed workbook XML, I/O errors or cancellation. As with other streaming readers, an error can occur after earlier data rows have been returned. Stage results before publishing when an import must be atomic.

The workbook reader's package limits apply, including 4,096 ZIP entries and 128 MiB total uncompressed package data. Worksheet addresses are bounded by 1,048,576 rows and 16,384 columns. Discovery scans worksheet XML and table metadata, so its cost depends on workbook size. See [Excel ranges](ExcelRanges.md) and [Excel interchange](ExcelInterchange.md) for address rules, cell conversions and other reader limits.
