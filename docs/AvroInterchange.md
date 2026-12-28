# Avro interchange

The optional `ReactiveDB.Avro` package provides managed, Native AOT compatible reading and writing of Apache Avro object container files. Import `ReactiveDB` to use `AvroFile`. Caller-owned streams remain open.

For repeated reads of the same seekable file, [build a block index](AvroIndex.md) with `AvroFile.ReadIndexAsync`. Indexing checks framing and skips encoded payloads. Block and record-range reads decode only intersecting blocks. Use an independent stream for each concurrent scan.

## Round trip

```csharp
using ReactiveDB;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Examples;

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

The root schema must be a record. Nested records, arrays, maps, enums, fixed and primitive types are supported. Records, enums and fixed types require valid names. Earlier versions accepted some unnamed definitions. Names are case-sensitive and must be unique within the container by fully qualified name. A definition becomes visible before its children are processed. Forward references fail during schema validation. A reference can use a fully qualified name or a short name resolved in the enclosing namespace. A dotted declaration overrides its namespace property. An explicit empty namespace resets inheritance. These rules follow the [Avro name specification](https://avro.apache.org/docs/1.12.0/specification/#names). Recursive schemas can refer back to a named record through a union, array or map.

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
namespace Examples;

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

## Union values

A union is an ordered, nonempty list of branches. Exactly two branches containing `null` retain the existing nullable representation: pass or receive the non-null branch's ordinary CLR value, or `null` for the null branch, regardless of branch order.

Every other union, including a singleton and a union with no null branch, uses `AvroUnion(int BranchIndex, object? Value)`. The index is zero-based in the writer schema. The writer requires this wrapper and checks that its payload matches the selected branch. The reader returns the wrapper with the same branch index and decoded value. A null branch in a general union still requires a wrapper whose payload is null.

For example, `Reading` is defined before its use as a union branch:

```json
{
  "type": "record", "name": "Envelope", "namespace": "example",
  "fields": [
    { "name": "seed", "type": { "type": "record", "name": "Reading",
      "fields": [{ "name": "value", "type": "long" }] } },
    { "name": "payload", "type": ["null", "long", "string", "Reading"] }
  ]
}
```

| `payload` branch | Writer value | Read value |
| --- | --- | --- |
| 0, `null` | `new AvroUnion(0, null)` | `AvroUnion` with index 0 and null value |
| 1, `long` | `new AvroUnion(1, 42L)` | `AvroUnion` with index 1 and a `long` value |
| 2, `string` | `new AvroUnion(2, "ready")` | `AvroUnion` with index 2 and a string value |
| 3, named `example.Reading` | `new AvroUnion(3, reading)` | `AvroUnion` with index 3 and a record dictionary |

This example builds a complete record for the named branch and passes it back to the caller.

```csharp
using ReactiveDB;
using System.Collections.Generic;

namespace Examples;

public static class UnionRecord
{
    public static IReadOnlyDictionary<string, object?> Create()
    {
        var reading = new Dictionary<string, object?> { ["value"] = 42L };
        return new Dictionary<string, object?>
        {
            ["seed"] = reading,
            ["payload"] = new AvroUnion(3, reading)
        };
    }
}
```

Union branches cannot directly contain another union. A branch cannot repeat an unnamed physical type, even through different logical annotations. Named record, enum and fixed branches are distinguished by their resolved names, so distinct named types may share a union, but a repeated reference to the same named type is invalid. Empty unions and unions exceeding the schema entry limit are invalid. These schema violations raise `InvalidDataException`.

Writing a general union without a wrapper, with an out-of-range index, or with a payload incompatible with the selected branch raises `InvalidDataException`. Invalid encoded branch indexes also raise `InvalidDataException` on read. The selected branch follows the usual physical or opt-in logical value rules, including exact CLR types and nested validation.

## Resolving a reader schema

`AvroFile.ReadResolvedAsync(source, readerSchema, cancellationToken)` reads the writer schema from the container and resolves its records against the supplied reader schema. An overload omits the token. It returns `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>` and leaves the caller's stream open. Values use the physical CLR representations described above, as with `ReadAsync`; this API does not apply the opt-in logical conversions of `ReadLogicalAsync`.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class AvroResolutionExample
{
    public static async Task ReadAsync(CancellationToken token)
    {
        const string writerSchema = """
            {"type":"record","name":"Reading","fields":[
              {"name":"id","type":"int"},
              {"name":"old_note","type":"string"}
            ]}
            """;
        const string readerSchema = """
            {"type":"record","name":"Reading","fields":[
              {"name":"id","type":"long"},
              {"name":"label","type":"string","default":"unknown"}
            ]}
            """;

        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, writerSchema, Records(), codec: AvroCodec.None, cancellationToken: token);
        stream.Position = 0;
        await foreach (var record in AvroFile.ReadResolvedAsync(stream, readerSchema, token))
        {
            Console.WriteLine($"{record["id"]}: {record["label"]}");
        }
    }

    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 7, ["old_note"] = "original" };
    }
}
```

The result contains `id` as a `long` and `label` as `"unknown"`. Writer-only fields are omitted from the result, and a reader-only field needs a valid reader default, even if its type is nullable. Matching fields can be reordered, and reader aliases can match writer field or named-type names. Nested records, arrays and maps resolve recursively. Named types match by unqualified name or by a reader alias qualified in the reader namespace. Fixed types also require matching sizes. If a writer enum symbol is absent from the reader enum, the reader enum's default is used when present; otherwise resolution fails.

Supported numeric promotions are `int` to `long`, `float` or `double`, `long` to `float` or `double`, and `float` to `double`. String and bytes can resolve to each other using UTF-8. Narrowing or otherwise incompatible types fail. For a reader union, the first compatible branch is selected. General unions use `AvroUnion` with the reader branch index; nullable pairs retain their unwrapped representation. A selected writer branch with no compatible reader branch fails even if another writer branch would have matched.

Invalid defaults, incompatible schemas or selected values raise `InvalidDataException`. Resolution and decoding occur during enumeration, so an error can follow earlier returned records. The writer still requires all writer fields and does not substitute writer defaults.

### Logical values with a reader schema

`AvroFile.ReadResolvedLogicalAsync(source, readerSchema, cancellationToken)` combines reader-schema resolution with logical conversion. An overload omits the token. It returns the same asynchronous record sequence and leaves the source stream open. Physical types resolve first, including supported promotions and reader defaults. The reader schema's recognized logical annotations then determine the CLR values, including within nested values and union payloads.

For example, this reader expects a record named `Reading`. Its `day` field resolves from a compatible physical `int` and is returned as `DateOnly`. If the writer has no `day` field, the reader's physical default of zero resolves to 1970-01-01.

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class AvroResolvedLogicalExample
{
    public static async Task PrintAsync(Stream input, CancellationToken token)
    {
        const string readerSchema = """
            {"type":"record","name":"Reading","fields":[
              {"name":"day","type":{"type":"int","logicalType":"date"},"default":0}
            ]}
            """;

        await foreach (var record in AvroFile.ReadResolvedLogicalAsync(input, readerSchema, token))
        {
            var day = (DateOnly)record["day"]!;
            Console.WriteLine(day);
        }
    }
}
```

Writer logical annotations do not choose the returned CLR type. A missing, unknown or invalid reader annotation falls back to its physical representation under the logical-type rules below. One compatibility check applies to **both** `ReadResolvedAsync` and `ReadResolvedLogicalAsync`: when writer and reader both have recognized decimal annotations, their precision and scale must match. Normal physical compatibility rules, including fixed name and size checks, also apply. Invalid logical payloads or values outside the reader logical type's supported range fail rather than being silently adjusted.

## Opt-in logical types

`ReadLogicalAsync` and `WriteLogicalAsync` convert recognized Avro logical
annotations to CLR values. Existing `ReadAsync` and `WriteAsync` remain in
physical mode, returning or accepting the primitive carriers in the table
above, including as union payloads. An unknown annotation, or one invalid for its physical type, falls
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

namespace Examples;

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

Uncompressed (`null`), `deflate`, `snappy` and `zstandard` blocks are supported. Other codecs are unsupported. Reader-schema resolution is available in physical and reader-logical modes. Generated record mapping, SQL file scanning and automatic table creation are not supported.

Encoded and decoded blocks are limited to 64 MiB. Zstandard decoding also limits the frame window to 64 MiB. Collections and records per block are limited to 1,000,000 entries. Schema JSON is limited to a depth of 64. On both reading and writing, record and collection values are limited to a depth of 64, with the root record at depth 1 and unions adding no depth. Reading buffers one bounded block and writing collects bounded blocks. A single large record can exceed the byte limit even with a small records-per-block setting.

Writer type mismatches, unsupported types and text that is not valid UTF-8 raise `InvalidDataException`. Unsupported codecs, malformed compressed blocks, invalid Snappy checksums and blocks exceeding the limits also fail. Truncated input may raise `EndOfStreamException` and invalid schema JSON may raise `JsonException`. Missing required arguments raise `ArgumentNullException`. Invalid block record counts raise `ArgumentOutOfRangeException`. A failed write may leave a partial container. Publish output only after successful completion.
