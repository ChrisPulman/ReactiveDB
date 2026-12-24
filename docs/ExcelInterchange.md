# Excel interchange

`ReactiveDB.Excel` provides `ReactiveDB.ExcelWorkbook` for XLSX row interchange. Streams remain owned by the caller and are left open.

## Reading

`ExcelWorkbook.ReadAsync` returns `IAsyncEnumerable<object?[]>`. Supply a readable XLSX stream. Omit the worksheet name or pass `null` to read the first sheet. Supply a name to select a sheet by its exact name. Cancellation is available with either choice.

```csharp
using ReactiveDB;

public static class ReadReport
{
    public static async Task ReadAsync(CancellationToken cancellationToken)
    {
        await using var input = File.OpenRead("report.xlsx");
        await foreach (var row in ExcelWorkbook.ReadAsync(input, "Report", cancellationToken))
        {
            Console.WriteLine(string.Join(", ", row));
        }
    }
}
```

The other forms are `ReadAsync(input)`, `ReadAsync(input, cancellationToken)` and `ReadAsync(input, "Report")`.

The legacy reader yields physical worksheet rows and preserves missing cell positions within a row as `null`. It does not synthesize missing worksheet rows. Cell values are strings, booleans, decimals, doubles or `null`. Shared strings and inline strings are supported. Formula cells expose their stored cached values without evaluating formulas. Date formatting does not convert numeric serial values to CLR date types in this API. Use the typed APIs below to interpret temporal cells.

The reader rejects duplicate ZIP parts, more than 4,096 package entries and more than 128 MiB of total uncompressed package data. External worksheet relationships and XML DTDs are unsupported. These reader bounds also apply when reading a large workbook produced by the writer. A forward-only input is supported, but ZIP reading buffers the workbook when the stream cannot seek. A seekable stream avoids that buffering.

## Multiple worksheets

`WriteSheetsAsync` writes an ordered list of `ExcelWorksheet` records, each pairing a sheet name with an `IAsyncEnumerable<object?[]>` row source. It accepts 1 through 4,092 plain worksheets. For [structured tables](ExcelTables.md), each table consumes two additional package entries. Names must follow the sheet-name rules below and be unique under ordinal case-insensitive comparison. The writer validates and snapshots the worksheet definitions before writing, then consumes each row source in order. It does not buffer every row.

`ReadSheetNamesAsync` returns the names in workbook order without reading worksheet contents. `ReadAllAsync` returns `IAsyncEnumerable<ExcelSheetRow>`, where each row has a `SheetName` and a `Values` array. It yields physical rows in workbook order and supports shared strings. Empty sheets appear in name discovery but produce no rows. Both APIs validate the complete workbook sheet metadata and relationships before discovery completes or the first row is yielded. Invalid metadata can therefore fail an all-sheet read even if an earlier worksheet is valid.

```csharp
using ReactiveDB;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

public static class MultiSheetReport
{
    public static async Task RoundTripAsync(CancellationToken token)
    {
        ExcelWorksheet[] sheets =
        [
            new("North", Rows("North", 12)),
            new("South", Rows("South", 8))
        ];

        await using (var output = File.Create("regions.xlsx"))
        {
            await ExcelWorkbook.WriteSheetsAsync(output, sheets, token);
        }

        await using var input = File.OpenRead("regions.xlsx");
        var names = await ExcelWorkbook.ReadSheetNamesAsync(input, token);
        Console.WriteLine(string.Join(", ", names));
        input.Position = 0;
        await foreach (var row in ExcelWorkbook.ReadAllAsync(input, token))
        {
            Console.WriteLine($"{row.SheetName}: {string.Join(", ", row.Values)}");
        }
    }

    private static async IAsyncEnumerable<object?[]> Rows(string region, int count)
    {
        yield return new object?[] { "Region", "Count" };
        await Task.Yield();
        yield return new object?[] { region, count };
    }
}
```

The input and output streams remain caller-owned, including on cancellation or failure. Rewind a seekable input before another operation, as in the example. For a forward-only input, reopen it for each discovery or read operation.

## Writing

Await `ExcelWorkbook.WriteAsync(Stream stream, IAsyncEnumerable<object?[]> rows, string sheetName, CancellationToken cancellationToken)` to create a workbook containing one worksheet. The writer consumes rows incrementally and writes inline strings without building a shared string table or buffering the entire worksheet.

```csharp
using ReactiveDB;

public static class WriteReport
{
    public static async Task WriteAsync(CancellationToken cancellationToken)
    {
        static async IAsyncEnumerable<object?[]> Rows()
        {
            yield return new object?[] { "Name", "Amount", "Active", "Date" };
            await Task.Yield();
            yield return new object?[] { "Sample", 12.50m, true, new DateOnly(2026, 12, 15) };
            yield return new object?[] { "=SUM(B2)", null, false, null };
        }

        await using var output = File.Create("report.xlsx");
        await ExcelWorkbook.WriteAsync(output, Rows(), "Report", cancellationToken);
    }
}
```

Use a fresh writable destination stream. The following overloads omit either or both final arguments. Omitting the sheet name selects `Sheet1`. Omitting cancellation uses `CancellationToken.None`.

```csharp
using ReactiveDB;

public static class ExportOptions
{
    public static Task ExportAsync(Stream output, IAsyncEnumerable<object?[]> rows, string? name, CancellationToken token)
    {
        if (name is null)
        {
            return token.CanBeCanceled
                ? ExcelWorkbook.WriteAsync(output, rows, token)
                : ExcelWorkbook.WriteAsync(output, rows);
        }

        return token.CanBeCanceled
            ? ExcelWorkbook.WriteAsync(output, rows, name, token)
            : ExcelWorkbook.WriteAsync(output, rows, name);
    }
}
```

Each call creates a separate workbook and needs its own destination. To read back a completed workbook from a seekable stream, reset its position to zero before calling `ReadAsync`.

| Legacy input value | Written representation |
| --- | --- |
| `null` | Blank cell |
| `string` | Inline string with whitespace preserved |
| `bool` | Boolean cell |
| `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` | Invariant numeric cell |
| `decimal`, finite `float`, finite `double` | Invariant numeric cell |
| `DateOnly`, `TimeOnly`, `DateTime`, `DateTimeOffset` | Invariant ISO round-trip `O` text |

Strings beginning with `=`, `+`, `-` or `@` remain literal text. The writer does not create formulas. Date and time values remain strings when read back. The reader prefers `decimal` and uses `double` for values beyond the decimal range or when decimal rounding would change the floating-point value of scientific notation. Excel itself may round large integers when opening numeric cells.

## Typed date and time values

The opt-in `ReadTypedAsync`, `ReadAllTypedAsync` and `ReadRangeTypedAsync` methods mirror the corresponding `ReadAsync`, `ReadAllAsync` and `ReadRangeAsync` overloads and selection rules. They interpret recognized date, clock, timestamp and elapsed-duration number formats using the workbook's styles and date system. These become `DateOnly`, `TimeOnly`, an unspecified-kind `DateTime` and `TimeSpan`, respectively. Ordinary numeric formats remain numeric. A date-only format uses the integer date portion of a serial, and numeric temporal results are rounded to the nearest millisecond.

Typed reading also handles ISO date cells (`t="d"`): a date becomes `DateOnly`, a date-time without an offset becomes an unspecified-kind `DateTime`, and an explicit `Z` or offset becomes `DateTimeOffset`. Formula cells still expose cached values rather than evaluating formulas. Style interpretation supports recognized built-in and custom formats; not every possible Excel format is a temporal format.

`WriteTypedAsync` and `WriteSheetsTypedAsync` mirror the single- and multi-sheet writer overloads. They write `DateOnly`, `TimeOnly`, unspecified-kind `DateTime` and nonnegative `TimeSpan` as numeric Excel cells with appropriate date, time, timestamp and elapsed-time styles. Values are rounded to the nearest millisecond. Other supported values follow the existing cell rules. The legacy readers and writers retain their existing behavior.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

public static class TypedExcelExample
{
    public static async Task RoundTripAsync(CancellationToken token)
    {
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteTypedAsync(stream, Rows(), "Report", token);
        stream.Position = 0;
        await foreach (var row in ExcelWorkbook.ReadTypedAsync(stream, "Report", token))
        {
            Console.WriteLine(string.Join(" | ", row));
        }
    }

    private static async IAsyncEnumerable<object?[]> Rows()
    {
        yield return new object?[] { "Date", "Time", "Timestamp", "Elapsed" };
        await Task.Yield();
        yield return new object?[]
        {
            new DateOnly(2026, 1, 15), new TimeOnly(9, 30),
            new DateTime(2026, 1, 15, 9, 30, 0, DateTimeKind.Unspecified),
            TimeSpan.FromHours(27)
        };
    }
}
```

Typed writing rejects `DateTimeOffset`, UTC or local `DateTime`, dates before 1900-01-01 and negative durations with `ArgumentException`. Without tables, typed multi-sheet output supports 1 through 4,091 worksheets, because its styles occupy an additional package entry. The existing non-typed multi-sheet limit remains 4,092.

Typed scans look for `xl/styles.xml` and use the cell's `s` index into `cellXfs`. The reader recognizes built-in date and time formats 14–22 and 45–47. For custom formats it examines the first section, ignoring quoted and escaped literals. Bracketed hour, minute and second fields indicate elapsed time. The reader does not evaluate conditional sections or apply inherited row and column formatting. Unrecognized format IDs retain numeric values.

Typed reading supports the [1900 and 1904 workbook date systems](https://support.microsoft.com/en-us/office/date-systems-in-excel-e7fe7167-48a9-4b96-bb53-5612a800b487). It rejects impossible serials, including the fictitious day 60 in the 1900 system, negative values and clock values at or above one day. Malformed style indexes or format IDs, duplicate custom format IDs, an invalid `date1904` value and invalid ISO date cells raise `InvalidDataException`. If the styles part is missing, only style index zero is valid. As with other streaming reads, a failure can occur after earlier rows have been returned.

## Limits and failures

A worksheet supports at most 1,048,576 rows and 16,384 columns per row. Sheet names must be unique ignoring case. The worksheet count plus twice the number of tables cannot exceed 4,092 for plain output or 4,091 for typed output. Generated headers count toward the row limit. Sheet names must contain a non-whitespace character and 1 through 31 UTF-16 code units, must contain valid XML characters, must exclude tabs, line breaks and `[]:*?/\` and must not begin or end with an apostrophe. Cell text must contain valid XML characters and no more than 32,767 UTF-16 code units. Unsupported CLR values, invalid text, non-finite floating-point values and exceeded limits are rejected.

Cancellation, source enumeration failures and output failures can occur after bytes have been written. Discard the partial output after any exception or cancellation. Successful completion of the awaited write is required before publishing or reading the workbook. The writer does not roll back destination bytes.

## Measuring export

Run `dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter '*ExcelExportBenchmarks*' --inProcess --warmupCount 3 --iterationCount 6`. Setup checks the decoded values of all 4,096 rows. The benchmark writes five columns of prepared telemetry to a fresh memory stream and includes ZIP compression and finalization. A Windows x64 .NET 10 run averaged 1.031 ms and allocated 226.63 KB per workbook. Disk and network latency are outside this measurement.

## Reading a structured table

Use `ReadTablesAsync` to discover tables by their workbook display names. Stream data rows with `ReadTableAsync` or `ReadTableTypedAsync`. These methods use the table's declared bounds and exclude header and totals rows. See [structured table discovery and streaming](ExcelTables.md) for examples, validation and limitations.

## Reading a rectangle

See [Excel ranges](ExcelRanges.md) for address syntax, projection limits and missing rows.

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

public static class ExcelRangeExample
{
    public static async Task PrintAsync(CancellationToken token)
    {
        await using var input = File.OpenRead("report.xlsx");
        await foreach (var row in ExcelWorkbook.ReadRangeAsync(input, "$B$2:D4", "Report", token))
        {
            Console.WriteLine(string.Join(" | ", row));
        }
    }
}
```
