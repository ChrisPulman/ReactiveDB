# Excel interchange

`ReactiveDB.Excel` provides `ReactiveDB.ExcelWorkbook` for XLSX row interchange. Streams remain owned by the caller and are left open.

## Reading

`ExcelWorkbook.ReadAsync` returns `IAsyncEnumerable<object?[]>`. Supply a readable, seekable XLSX stream. Omit the worksheet name or pass `null` to read the first sheet. Supply a name to select a sheet by its exact name. Cancellation is available with either choice.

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

The reader yields physical worksheet rows and preserves missing cell positions within a row as `null`. It does not synthesize missing worksheet rows. Cell values are strings, booleans, decimals, doubles or `null`. Shared strings and inline strings are supported. Formula cells expose their stored cached values without evaluating formulas. Date formatting does not convert numeric serial values to CLR date types.

The reader rejects duplicate ZIP parts, more than 4,096 package entries and more than 128 MiB of total uncompressed package data. External worksheet relationships and XML DTDs are unsupported. These reader bounds also apply when reading a large workbook produced by the writer.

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

| Input value | Written representation |
| --- | --- |
| `null` | Blank cell |
| `string` | Inline string with whitespace preserved |
| `bool` | Boolean cell |
| `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` | Invariant numeric cell |
| `decimal`, finite `float`, finite `double` | Invariant numeric cell |
| `DateOnly`, `TimeOnly`, `DateTime`, `DateTimeOffset` | Invariant ISO round-trip `O` text |

Strings beginning with `=`, `+`, `-` or `@` remain literal text. The writer does not create formulas. Date and time values remain strings when read back. The reader prefers `decimal` and uses `double` for values beyond the decimal range or when decimal rounding would change the floating-point value of scientific notation. Excel itself may round large integers when opening numeric cells.

## Limits and failures

A worksheet supports at most 1,048,576 rows and 16,384 columns per row. Sheet names must contain a non-whitespace character and 1 through 31 UTF-16 code units, must contain valid XML characters, must exclude tabs, line breaks and `[]:*?/\` and must not begin or end with an apostrophe. Cell text must contain valid XML characters and no more than 32,767 UTF-16 code units. Unsupported CLR values, invalid text, non-finite floating-point values and exceeded limits are rejected.

Cancellation, source enumeration failures and output failures can occur after bytes have been written. Discard the partial output after any exception or cancellation. Successful completion of the awaited write is required before publishing or reading the workbook. The writer does not roll back destination bytes.

## Measuring export

Run `dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter '*ExcelExportBenchmarks*' --inProcess --warmupCount 3 --iterationCount 6`. Setup checks the decoded values of all 4,096 rows. The benchmark writes five columns of prepared telemetry to a fresh memory stream and includes ZIP compression and finalization. A Windows x64 .NET 10 run averaged 1.031 ms and allocated 226.63 KB per workbook. Disk and network latency are outside this measurement.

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
