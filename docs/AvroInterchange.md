# Avro interchange

The optional `ReactiveDB.Avro` package provides managed, Native AOT compatible reading and writing of Apache Avro object container files. Import `ReactiveDB` to use `AvroFile`. Caller-owned streams remain open.

## Round trip

```csharp
using ReactiveDB;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

public static class AvroExample
{
    public static async Task RoundTripAsync(CancellationToken token)
    {
        const string schema = """
            {"type":"record","name":"Reading","fields":[{"name":"id","type":"long"}]}
            """;
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, Records(), codec: AvroCodec.Snappy, cancellationToken: token);
        stream.Position = 0;
        await foreach (var record in AvroFile.ReadAsync(stream, token))
        {
            System.Console.WriteLine(record["id"]);
        }
    }

    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 1L };
    }
}
```

Pass a cancellation token to either API for cancellation of enumeration and I/O. `WriteAsync` defaults to uncompressed output and 1024 records per block. Choose `AvroCodec.None`, `AvroCodec.Deflate`, `AvroCodec.Snappy` or `AvroCodec.Zstandard` with the codec overload. To specify a block size, call `WriteAsync(destination, schema, records, codec, recordsPerBlock, cancellationToken)`. `recordsPerBlock` must be between 1 and 1,000,000. Existing Boolean `deflate` overloads remain available: `false` selects uncompressed output and `true` selects deflate.

The container metadata identifies the block codec as `null`, `deflate`, `snappy` or `zstandard`. Snappy blocks carry the Avro CRC-32 checksum of the uncompressed data, which is validated when reading. Zstandard uses the managed `ZstdSharp.Port` dependency.

## Schema and values

The root schema must be a record. Nested records, arrays, maps, enums, fixed and primitive types are supported. Records, enums and fixed types require valid names. Earlier versions accepted some unnamed definitions. Names are case-sensitive and must be unique within the container by fully qualified name. A definition becomes visible before its children are processed. Forward references fail during schema validation. A reference can use a fully qualified name or a short name resolved in the enclosing namespace. A dotted declaration overrides its namespace property. An explicit empty namespace resets inheritance. These rules follow the [Avro name specification](https://avro.apache.org/docs/1.12.0/specification/#names). Recursive schemas can refer back to a named record through a nullable union, array or map. Unions must contain exactly two branches, one of which is null.

This schema describes a device and its components. It reuses the named `Status` enum and refers recursively to `Device` through an array and a nullable union.

```json
{
  "type": "record",
  "name": "Device",
  "namespace": "example.inventory",
  "fields": [
    { "name": "id", "type": { "type": "fixed", "name": "DeviceId", "size": 4 } },
    { "name": "status", "type": { "type": "enum", "name": "Status", "symbols": ["ONLINE", "OFFLINE"] } },
    { "name": "previousStatus", "type": "example.inventory.Status" },
    { "name": "labels", "type": { "type": "map", "values": "string" } },
    { "name": "components", "type": { "type": "array", "items": "Device" } },
    { "name": "replacement", "type": ["null", "Device"] }
  ]
}
```

A corresponding value can be supplied to `WriteAsync` as an `IReadOnlyDictionary<string, object?>`.

```csharp
public static class DeviceRecord
{
    public static IReadOnlyDictionary<string, object?> Create() => new Dictionary<string, object?>
    {
        ["id"] = new byte[] { 0, 0, 0, 1 },
        ["status"] = "ONLINE",
        ["previousStatus"] = "OFFLINE",
        ["labels"] = new Dictionary<string, object?> { ["site"] = "north" },
        ["components"] = new List<object?>(),
        ["replacement"] = null
    };
}
```

| Avro type | CLR value |
| --- | --- |
| null | null |
| boolean | bool |
| int | int |
| long | long |
| float | float |
| double | double |
| bytes, fixed | byte[] |
| string, enum | string |
| record, map | IReadOnlyDictionary<string, object?> |
| array | IReadOnlyList<object?> |

Writer values must match CLR types exactly. Enum strings must be declared symbols and fixed values must have the declared byte length of 1 through 67,108,864 bytes. Every schema field must be present, including nullable fields. Supply null explicitly. Extra dictionary fields are not encoded. Numeric conversions and default substitution are not performed.

## Opt-in logical types

`ReadLogicalAsync` and `WriteLogicalAsync` convert recognized Avro logical
annotations to CLR values. Existing `ReadAsync` and `WriteAsync` remain in
physical mode, returning or accepting the primitive carriers in the table
above. An unknown annotation, or one invalid for its physical type, falls
back to that physical representation. The same rules apply recursively within
supported records and collections.

| Avro logical type | Physical type | Logical CLR value |
| --- | --- | --- |
| `date` | `int` | `DateOnly` |
| `time-millis` / `time-micros` | `int` / `long` | `TimeOnly` |
| `timestamp-millis` / `timestamp-micros` | `long` | `DateTime` with `Kind` UTC |
| `local-timestamp-millis` / `local-timestamp-micros` | `long` | `DateTime` with `Kind` Unspecified |
| `timestamp-nanos` / `local-timestamp-nanos` | `long` | `AvroNanoseconds`, containing the signed count |
| `uuid` | `string` / `fixed` of 16 bytes | `Guid` |
| `duration` | `fixed` of 12 bytes | `AvroDuration` (months, days, milliseconds) |
| `decimal` | `bytes` / `fixed` | `AvroDecimal` (unscaled integer and scale) |
| `big-decimal` | `bytes` | `AvroDecimal` (unscaled integer and scale) |

The logical writer takes an explicit codec and block size. This standalone
example writes and reads a date and an exact decimal:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

public static class AvroLogicalExample
{
    public static async Task RoundTripAsync(CancellationToken token)
    {
        const string schema = """
            {"type":"record","name":"Invoice","fields":[
              {"name":"day","type":{"type":"int","logicalType":"date"}},
              {"name":"amount","type":{"type":"bytes","logicalType":"decimal","precision":8,"scale":2}}
            ]}
            """;
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, schema, Records(), AvroCodec.None, 1024, token);
        stream.Position = 0;
        await foreach (var record in AvroFile.ReadLogicalAsync(stream, token))
        {
            Console.WriteLine($"{record["day"]}: {record["amount"]}");
        }
    }

    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?>
        {
            ["day"] = new DateOnly(2026, 1, 15),
            ["amount"] = new AvroDecimal(new BigInteger(12345), 2)
        };
    }
}
```

Calendar dates and millisecond or microsecond timestamps must fit the CLR
calendar. Times must be within one day. Writing a time or timestamp requires
the exact schema precision, and timestamp `DateTime.Kind` must match the
table. Neither operation truncates finer fractions. Nanosecond values use the
signed `long` wrapper instead of `DateTime`, so all encoded nanoseconds are
preserved. The schema distinguishes UTC and local nanosecond meanings.

UUID strings use the canonical hyphenated `D` form. Fixed UUIDs use network
byte order. Duration stores its three unsigned components in little-endian
order without converting months or days into a fixed length of time.
`AvroDecimal` represents `UnscaledValue × 10^-Scale`. Decimal annotations
require positive precision, scale from zero through precision, and a precision
that fits the fixed width when applicable. The writer requires the exact
declared scale and checks precision and fixed width. Big-decimal carries its
own scale, including negative scales. Both use signed big-endian two's
complement integer bytes.

Logical writes require the exact listed CLR types. Incompatible values,
non-nullable nulls, out-of-range values and precision loss raise
`InvalidDataException`. Malformed logical payloads also fail. Nullable unions
still accept explicit null. Raw mode is useful when callers need the original
integer, string or byte representation or need to handle another annotation.

## Logical reader benchmark

`AvroLogicalBenchmarks` reads the same 128 sensor records into dictionaries,
including schema binding, from a memory stream. Each record has an epoch
timestamp, date and UUID. On Windows x64 with .NET 10 Release, BenchmarkDotNet
in-process, three warmups and six 300 ms iterations, the physical API used
64.44 KB per container and averaged 38.76 microseconds. The logical API used
68.81 KB and averaged 46.21 microseconds. Decoding directly from the stream
removed 6 KB of intermediate allocations per container compared with the
first typed implementation. Timing varied between runs, so this comparison
establishes an allocation saving only.

## Schema benchmark

`AvroSchemaBenchmarks` reads and writes 2,048 rows with eight nested records
per row. The inline case declares eight distinct records with the same fields.
The named case declares the first type once and references it seven times.
Setup checks the decoded nested fields before timing.

| Schema | Write mean | Write allocation | Read mean | Read allocation |
| --- | ---: | ---: | ---: | ---: |
| Inline on `41c7c5f2` | 6.725 ms | 4.23 MB | 6.096 ms | 10.30 MB |
| Inline with compiled schemas | 1.484 ms | 1,010.90 KB | 1.703 ms | 6,041.25 KB |
| Named with compiled schemas | 1.477 ms | 998.50 KB | 1.620 ms | 6,035.70 KB |

These local Windows x64 .NET 10 in-process BenchmarkDotNet runs used three
warmups and six measured iterations. The earlier implementation could only
run the inline case. Each run includes schema processing for one container.
The measurements do not establish a speed difference between the two compiled
schema layouts.

## Limitations and errors

Uncompressed (`null`), `deflate`, `snappy` and `zstandard` blocks are supported. Other codecs and general unions are unsupported. There is no separate reader schema, schema evolution resolution, generated record mapping, SQL file scanning or automatic table creation.

Encoded and decoded blocks are limited to 64 MiB. Zstandard decoding also limits the frame window to 64 MiB. Collections and records per block are limited to 1,000,000 entries. Schema JSON is limited to a depth of 64. On both reading and writing, record and collection values are limited to a depth of 64, with the root record at depth 1 and unions adding no depth. Reading buffers one bounded block and writing collects bounded blocks. A single large record can exceed the byte limit even with a small records-per-block setting.

Writer type mismatches and unsupported types raise `InvalidDataException`. Unsupported codecs, malformed compressed blocks, invalid Snappy checksums and blocks exceeding the limits also fail. Truncated input may raise `EndOfStreamException` and invalid schema JSON may raise `JsonException`. Missing required arguments raise `ArgumentNullException`. Invalid block record counts raise `ArgumentOutOfRangeException`. A failed write may leave a partial container. Publish output only after successful completion.
