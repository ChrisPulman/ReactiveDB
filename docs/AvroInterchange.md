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
