# Arrow decimals, intervals and null columns

Arrow IPC row and [managed batch](ArrowManagedBatch.md) readers preserve decimal coefficients and scales, interval components and null values. The stream and file APIs use the same scalar representations.

## Decimal values and schema

`ArrowDecimalValue(BigInteger Coefficient, int Scale)` represents `Coefficient × 10^(-Scale)` without conversion through floating point. `ArrowDecimalValue.FromDecimal(decimal)` converts a CLR decimal exactly. Use `typeof(ArrowDecimalValue)` in the row schema and supply a matching entry in the decimal type dictionary to `WriteStreamAsync(rows, schema, decimalTypes, destination, cancellationToken)` or `WriteFileAsync(rows, schema, decimalTypes, destination, cancellationToken)`.

`ArrowDecimalType(int precision, int scale, int bitWidth = 128)` specifies the column's Arrow decimal metadata. Supported bit widths and maximum precisions are:

| Bit width | Maximum precision |
| --- | --- |
| 32 | 9 |
| 64 | 18 |
| 128 | 38 |
| 256 | 76 |

Precision must be positive and within the selected width's limit. Scale can be any signed `int`, including a negative scale. The writer accepts only exact representations at the column's scale and within its precision and signed storage width; it does not round. A value with a different scale must be exactly rescalable. For example, coefficient `123`, scale `2` represents `1.23`, while coefficient `123`, scale `-2` represents `12300`.

On a managed batch, `GetDecimalType(int column)` exposes the decimal metadata so callers can inspect precision, scale and bit width. Read decimal cells as `ArrowDecimalValue` to retain values beyond CLR decimal's range.

## Intervals and null-only fields

Use each interval's exact CLR type in the row schema:

| CLR value | Arrow interval unit |
| --- | --- |
| `ArrowYearMonthInterval(int Months)` | Year-month |
| `ArrowDayTimeInterval(int Days, int Milliseconds)` | Day-time |
| `ArrowMonthDayNanosecondInterval(int Months, int Days, long Nanoseconds)` | Month-day-nanosecond |

These types retain the separate signed components; they do not convert calendar months into a fixed duration. Nullable cells in these and decimal columns are returned as `null`.

Use `typeof(DBNull)` for an Arrow Null column. Its input cells must be `null` or absent from the row. `DBNull.Value` and all other non-null values are rejected. Missing cells in other supported columns also represent nulls.

## Write and read a mixed stream

The following is a complete C# program for a console project referencing ReactiveDB. It writes a decimal, each interval unit and a null-only field, then reads the stream as rows. The second row demonstrates explicit nulls and an omitted null-only cell.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var token = CancellationToken.None;
var schema = new Dictionary<string, Type>
{
    ["amount"] = typeof(ArrowDecimalValue),
    ["months"] = typeof(ArrowYearMonthInterval),
    ["daysAndTime"] = typeof(ArrowDayTimeInterval),
    ["calendarTime"] = typeof(ArrowMonthDayNanosecondInterval),
    ["empty"] = typeof(DBNull),
};
var decimalTypes = new Dictionary<string, ArrowDecimalType>
{
    ["amount"] = new ArrowDecimalType(precision: 38, scale: 2),
};

using var stream = new MemoryStream();
long written = await ArrowIpc.WriteStreamAsync(
    Rows(), schema, decimalTypes, stream, token);
Console.WriteLine($"Wrote {written} rows");

stream.Position = 0;
await foreach (var row in ArrowIpc.ReadStreamAsync(stream, token))
{
    if (row["amount"] is ArrowDecimalValue amount)
    {
        Console.WriteLine($"Amount coefficient={amount.Coefficient}, scale={amount.Scale}");
    }

    Console.WriteLine($"Months: {row["months"]}; day-time: {row["daysAndTime"]}");
    Console.WriteLine($"Calendar interval: {row["calendarTime"]}; empty: {row["empty"] is null}");
}

static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
{
    await Task.CompletedTask;
    yield return new Dictionary<string, object?>
    {
        ["amount"] = new ArrowDecimalValue(new BigInteger(12345), 2),
        ["months"] = new ArrowYearMonthInterval(14),
        ["daysAndTime"] = new ArrowDayTimeInterval(2, 1500),
        ["calendarTime"] = new ArrowMonthDayNanosecondInterval(1, 3, 500),
        ["empty"] = null,
    };
    yield return new Dictionary<string, object?>
    {
        ["amount"] = null,
        ["months"] = null,
        ["daysAndTime"] = null,
        ["calendarTime"] = null,
    };
}
```

For IPC files, replace the write call with `WriteFileAsync` using the same arguments and read with `ReadFileAsync`. Both writers leave the destination open. Reset a seekable stream's position before reading it; cancellation or invalid input can leave partial output.
