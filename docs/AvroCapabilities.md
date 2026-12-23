# Avro capabilities

The [technical specification](../TechnicalSpecification.md#1910-format-adapters-and-lakehouse-catalogs) calls for a capability matrix for each adapter. The baseline here is the physical and opt-in logical API at [6e7bb4db](https://github.com/ChrisPulman/ReactiveDB/tree/6e7bb4db/src/ReactiveDB.Avro). See [PR #735](https://github.com/ChrisPulman/ReactiveDB/pull/735) for reader-schema resolution. Check that your package includes that change before relying on it.

## Execution and containers

| Capability | Reader | Writer | Evidence and boundary |
| --- | --- | --- | --- |
| Object container files | `ReadAsync` | `WriteAsync` | Record-root schemas and container metadata. [Wire tests](../tests/ReactiveDB.Tests/AvroWireTests.cs) independently check payloads, block counts and synchronization markers. |
| Uncompressed blocks | Yes | Default codec | The metadata name is `null`. Missing codec metadata is treated as uncompressed. |
| Raw DEFLATE | Yes | `AvroCodec.Deflate` | Existing Boolean deflate overloads remain supported. |
| Snappy | Yes | `AvroCodec.Snappy` | Raw compressed block followed by big-endian CRC32 of decoded bytes. Validation occurs before exposing records. [Codec guard tests](../tests/ReactiveDB.Tests/AvroCodecGuardTests.cs). |
| Zstandard | Yes | `AvroCodec.Zstandard` | Managed decoder with a bounded window. [Expansion tests](../tests/ReactiveDB.Tests/AvroCodecExpansionTests.cs). |
| Unsupported codec identifiers | Explicit rejection | Only declared enum values | No codec inference from filenames. [Codec encoder tests](../tests/ReactiveDB.Tests/AvroCodecEncoderTests.cs). |
| Forward-only streams | Supported | Supported | Caller streams remain open. [Streaming tests](../tests/ReactiveDB.Tests/AvroCodecStreamingTests.cs) exercise compressed blocks on fragmented asynchronous input and nonseekable output. |
| Cancellation | During reads and enumeration | During producer enumeration and writes | Cancellation does not transfer ownership of caller streams. Partial output is not a committed container and should be discarded by the caller. |

The default writer block contains up to 1024 records. Explicit `recordsPerBlock` accepts 1 through 1,000,000. Encoded and decoded block sizes and the Zstandard window are each bounded to 64 MiB. A block is buffered for decoding or encoding, so streaming does not mean constant memory independent of block size. Schema and collection handling also enforce entry and nesting bounds. See [writer limits](../tests/ReactiveDB.Tests/AvroWriterLimitTests.cs), [recursive limits](../tests/ReactiveDB.Tests/AvroRecursiveLimitTests.cs) and the [implementation constants](../src/ReactiveDB.Avro/AvroFile.cs).

## Physical schemas and values

| Capability | Supported representation | Evidence and boundary |
| --- | --- | --- |
| Primitive values | Exact `bool`, `int`, `long`, `float`, `double`, `string` and `byte[]` carriers, plus null | No implicit writer numeric conversion. [Primitive writer tests](../tests/ReactiveDB.Tests/AvroPrimitiveWriterTests.cs). |
| Named records | Field dictionaries | Every writer field is required, including nullable fields supplied explicitly as null. Extra dictionary fields are not encoded. [Nested writer tests](../tests/ReactiveDB.Tests/AvroNestedWriterTests.cs). |
| Arrays and maps | Lists and string-keyed field dictionaries | Nested physical values use the same type checks. [Map tests](../tests/ReactiveDB.Tests/AvroMapTests.cs). |
| Enums and fixed | Declared enum symbol strings and exact-width byte arrays | Named definitions and references are validated. [Named wire tests](../tests/ReactiveDB.Tests/AvroNamedWireTests.cs). |
| Namespaces and recursion | Case-sensitive fully qualified names and backward references | Definitions are visible while their children are parsed. Forward references are rejected. [Namespace tests](../tests/ReactiveDB.Tests/AvroNamespaceTests.cs) and [recursive tests](../tests/ReactiveDB.Tests/AvroRecursiveTests.cs). |
| Nullable pairs | Raw value or null when exactly two branches include null | Branch order does not change this compatibility representation. [Union compatibility tests](../tests/ReactiveDB.Tests/AvroUnionCompatibilityTests.cs). |
| General unions | Explicit `AvroUnion` with zero-based branch index | Includes singleton unions and explicit null branches. Empty unions, nested union branches and repeated unnamed types are rejected. [Union schema tests](../tests/ReactiveDB.Tests/AvroUnionSchemaTests.cs). |
| Wide union branch indexes | Multi-byte Avro indexes | More than 64 named branches are supported within schema limits. [Wide union tests](../tests/ReactiveDB.Tests/AvroUnionWideTests.cs). |
| Malformed values and framing | Explicit failure | Invalid indexes, truncated data and incompatible writer carriers are not silently reinterpreted. [Union read errors](../tests/ReactiveDB.Tests/AvroUnionReadErrorsTests.cs) and [writer errors](../tests/ReactiveDB.Tests/AvroUnionWriteErrorsTests.cs). |

## Logical values

`ReadLogicalAsync` and `WriteLogicalAsync` opt into logical conversion. Physical APIs retain the physical carriers even when annotations are present. Logical conversion applies recursively inside supported containers and union branches. Unknown annotations and invalid annotation definitions fall back to physical values. A recognized valid annotation with malformed payload data fails instead of falling back. [Annotation tests](../tests/ReactiveDB.Tests/AvroLogicalAnnotationTests.cs) cover that distinction.

| Annotation | Logical carrier | Constraints and evidence |
| --- | --- | --- |
| Date | `DateOnly` | Day count must fit the CLR calendar. [Date tests](../tests/ReactiveDB.Tests/AvroLogicalDateTests.cs). |
| Millisecond and microsecond time | `TimeOnly` | Within one day and exact declared precision on writes. [Time tests](../tests/ReactiveDB.Tests/AvroLogicalTimeTests.cs). |
| Millisecond and microsecond timestamp | `DateTime` | UTC for timestamp and Unspecified for local timestamp. No truncation of finer fractions. [Timestamp tests](../tests/ReactiveDB.Tests/AvroLogicalTimestampTests.cs). |
| Nanosecond timestamp and local timestamp | `AvroNanoseconds` | Preserves the complete signed `long` count without narrowing to calendar ticks. [Nanosecond tests](../tests/ReactiveDB.Tests/AvroLogicalNanosTests.cs). |
| UUID | `Guid` | Canonical string form or fixed 16-byte network order. [UUID tests](../tests/ReactiveDB.Tests/AvroLogicalUuidTests.cs). |
| Duration | `AvroDuration` | Three unsigned components in fixed 12-byte little-endian storage. Months are not converted into days. [Duration tests](../tests/ReactiveDB.Tests/AvroLogicalDurationTests.cs). |
| Decimal | `AvroDecimal` | Positive precision, legal scale and fixed-width capacity checks. Exact declared scale on writes. [Decimal tests](../tests/ReactiveDB.Tests/AvroLogicalDecimalTests.cs). |
| Big-decimal | `AvroDecimal` | Carries its own scale, including negative scales. [Big-decimal tests](../tests/ReactiveDB.Tests/AvroLogicalBigDecimalTests.cs). |

## Evolution, discovery and dependencies

| Area | Baseline capability | Separate work or boundary |
| --- | --- | --- |
| Writer schema | Read from container metadata and used for physical or logical decoding | Supplying a reader schema is separate from decoding the embedded writer schema. |
| Reader-schema evolution | Separate evidence in PR #735 | Reader aliases, promotions, field selection, defaults and recursive resolution must be assessed against that change and the package version containing it. They are not implied by the baseline round trips. |
| Writer defaults | No automatic substitution in ordinary writes | Every declared field must be supplied. Reader defaults are a distinct resolution feature. |
| Partition discovery | Not performed by the standalone stream adapter | A host or lakehouse reader chooses and opens files. Container decoding does not establish table snapshot semantics or delete support. |
| Extension registration | Direct optional-package APIs | `AvroFile` execution does not require SQL `INSTALL` or `LOAD`. |
| External dependencies | Managed `ZstdSharp.Port` runtime dependency | The [project](../src/ReactiveDB.Avro/ReactiveDB.Avro.csproj) declares Native AOT and trimming compatibility and does not reference the core engine project. Native AOT compatibility is a deployment property, not a promise of arbitrary reflection-based CLR serialization. |

See [Avro interchange](AvroInterchange.md) for signatures, value examples and overload details. This matrix does not claim standalone raw-datum framing, arbitrary CLR object serialization, container encryption or table-format write support.
