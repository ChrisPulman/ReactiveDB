# ORC capabilities

This matrix records the adapter contract requested by
[TechnicalSpecification §19.10](../TechnicalSpecification.md#1910-format-adapters-and-lakehouse-catalogs).
The baseline is the reader at [6e7bb4db](https://github.com/ChrisPulman/ReactiveDB/tree/6e7bb4db/src/ReactiveDB.Orc). Changes linked below are
separate version boundaries and must not be assumed available in a package
that predates their integration.

| Capability | Current baseline | Additional version boundary |
| --- | --- | --- |
| Metadata | `OrcFile.ReadMetadata` reads schema and stripe descriptors | Unchanged |
| Row reads | `OrcFile.ReadAsync` streams dictionaries in physical row order | Unchanged |
| Projected batches | Not in this baseline | [#730](https://github.com/ChrisPulman/ReactiveDB/pull/730) adds `ReadBatchesAsync` with row counts, offsets and column memory |
| Projection | Root columns selected in caller order, including complex descendants | Unchanged |
| Row windows | Offset and limit skip whole stripes outside the requested window | Unchanged |
| Primitive values | Boolean, signed integers, float, double, text, binary and date | Unchanged |
| Decimal | Exact `OrcDecimal` coefficient and scale | Writer scope described below |
| Timestamp | `OrcTimestamp` retains seconds, nanoseconds, instant flag and local writer zone | Writer scope described below |
| Nested values | Struct, list, map and tagged union reads | Nested writing is outside the linked writer change |
| Compression reads | Uncompressed, zlib, Snappy, LZ4 and Zstandard | [#730](https://github.com/ChrisPulman/ReactiveDB/pull/730) adds raw LZO1X v0 decoding |
| Compression writes | No writer in the baseline | [#733](https://github.com/ChrisPulman/ReactiveDB/pull/733) adds uncompressed output only |
| Encodings | Direct and dictionary text, byte runs, presence and Boolean bit streams, integer RLEv1 and four RLEv2 modes | Writer emits DIRECT encodings without indexes |
| Predicate pruning | Not implemented | No new pruning claim |
| Schema evolution | No reader-schema reconciliation API | No change |
| Partition discovery | Not provided by the ORC adapter | Host or catalog supplies file selection |
| Encryption | Unsupported | No change |
| SQL registration | No ORC SQL table scan registration | No change |

## Version-specific additions

The [writer change #733](https://github.com/ChrisPulman/ReactiveDB/pull/733)
adds `OrcFile.WriteAsync` with explicit `OrcColumn` declarations and bounded
stripes. It targets uncompressed version 0.12 output with DIRECT encodings
and no indexes. It supports Boolean, signed integer, float, double, string,
binary, date, decimal and timestamp columns. It does not add nested writing,
compression selection, schema evolution or partitioned output.

Writer declarations are captured before enumeration. Rows and byte arrays
are consumed before advancing the producer. The destination can be
nonseekable and remains caller-owned. Invalid widths, incompatible CLR
values and invalid scalar values fail explicitly. Cancellation can leave
partial output, which is not a published complete file. Local timestamps
require the supported UTC writer-zone representation. Decimal values must
match their declared scale and precision.

The [LZO and projected-batch change #730](https://github.com/ChrisPulman/ReactiveDB/pull/730)
adds bounded raw LZO1X v0 decoding for compression kind 3. Each block has
independent history and requires its terminal marker. Malformed distances,
truncation, missing termination and trailing bytes are errors. This is not
a general LZO container reader or an LZO writer.

The same change adds `OrcFile.ReadBatchesAsync`. `OrcBatch.RowCount` and
`Offset` locate the rows, while `GetColumn` exposes column memory. This is
a projected columnar read API rather than a new schema-evolution or pruning
contract.

## Streaming and resource limits

Readers require seekable input and leave it open. Projection avoids unrelated
payload ranges, but selected columns are decoded for the full touched stripe,
including stripes partly covered by a row window. Index streams are skipped.
A projected scan cannot validate payloads it does not read.

Encoded stripes and combined expanded selected column streams are each
bounded at 64 MiB. `MaximumDecodedStripeBytes` can reduce the decoded limit.
The limit resets for each selected stripe and excludes indexes and metadata.
Readers also bound rows and values per column at 1,000,000, decoded column
positions per stripe at 16,000,000 and nesting at 64 levels. Retained caller
rows add to memory use.

The optional project targets .NET 10 and .NET 11 and declares Native AOT and
trimming compatibility. Zstandard decoding uses `ZstdSharp.Port`. Other
listed decoding paths are managed and do not require an external ORC runtime.
The embedded database does not acquire this dependency merely by using its
core API.

See [ORC interchange](OrcInterchange.md) for mappings, independent fixture
evidence, projection behavior and measured workloads. Benchmark results there
describe their stated environments and do not establish bounds for arbitrary
files or codecs.
