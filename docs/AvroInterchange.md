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
        await AvroFile.WriteAsync(stream, schema, Records(), deflate: true, cancellationToken: token);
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

Pass a cancellation token to either API for cancellation of enumeration and I/O. `WriteAsync` defaults to uncompressed output and 1024 records per block. Set `deflate: true` for deflate compression. To specify a block size, call `WriteAsync(destination, schema, records, deflate, recordsPerBlock, cancellationToken)`. `recordsPerBlock` must be between 1 and 1,000,000.

## Schema and values

The root schema must be a record. Nested records, arrays, maps, enums, fixed and primitive types are supported. Unions must contain exactly two branches, one of which is null.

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

## Limitations and errors

Only uncompressed (`null`) and `deflate` codecs are supported. Named references, recursive schemas and general unions are unsupported. There is no separate reader schema, schema evolution resolution, generated record mapping, SQL file scanning or automatic table creation.

Encoded and decoded blocks are limited to 64 MiB. Collections and records per block are limited to 1,000,000 entries. Nesting is bounded to 64 levels. Reading buffers one bounded block and writing collects bounded blocks. A single large record can exceed the byte limit even with a small records-per-block setting.

Writer type mismatches and unsupported types raise `InvalidDataException`. Truncated input may raise `EndOfStreamException` and invalid schema JSON may raise `JsonException`. Missing required arguments raise `ArgumentNullException`. Invalid block record counts raise `ArgumentOutOfRangeException`. A failed write may leave a partial container. Publish output only after successful completion.
