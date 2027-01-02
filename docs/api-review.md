# Public API contracts

R13 covers **276 named exports per target** across the 15 shipping libraries.
The [inventory](#exported-type-inventory) identifies each type by assembly and CLR
name, including generic arity and nested types. It groups overloads, combines
property accessors and includes public and protected declarations, operators,
constructors, enum constants and generated record methods. Compiler extension
markers, clone helpers and enum backing fields have no independent C# contract.
Inherited members follow their declaring type. Record equality, hashing, copying,
formatting and deconstruction are shallow. Array fields retain reference equality.

After a Release solution build, run `dotnet run --file scripts/VerifyApiReview.cs`
from the repository root. The Ubuntu quick job compares the inventory against
**each** target independently. Missing, duplicate and stale rows fail. The check
does not discover a changed overload if the member name stays the same.
[CheckApi](api-compatibility.md) separately compares package signatures.

## NuGet baseline and results

The [package comparison](api-compatibility.md#compare-every-shipping-package)
now requires all 15 SHA-256-pinned NuGet.org packages at `0.1.0-alpha.2`.
Retain the comparison output and candidate hashes for both frameworks before acceptance.

The historical comparison used the author-signed [GitHub release asset](https://github.com/ChrisPulman/ReactiveDB/releases/tag/v0.1.0-alpha.1)
for the core and NuGet.org for the other 14 packages. All 15 nuspecs identify
commit `e2ba77553d26f0ef0dbebae0baf7ff8e910a38ef`. The hashes below identify
the archives used for the reverse comparison. At that time the download script
enforced only the core hash.

On 2026-12-30, ApiCompat 11.0.101 compared all 15 packages at `0.1.0-alpha.1`
against the local Release build on Windows x64. Neither framework had a
removed or incompatible member.

| Assembly | net10.0 | net11.0 | Baseline SHA-256 |
| --- | --- | --- | --- |
| ReactiveDB | Pass | Pass | `C3636B5FB4E70F269568B4A53127F930366D7E86009AC8EC057EB464718D7DBF` |
| ReactiveDB.Avro | Pass | Pass | `56FAF8BA13EBDA084BC79252F80FE3BDB10A17A5D81D177A04C9118A4EA4E924` |
| ReactiveDB.Browser | Pass | Pass | `F9A21A57EEA07F08DFD7E9C0257217C862D4BB6922144657C889141293AD5BB4` |
| ReactiveDB.DeltaLake | Pass | Pass | `24CFF995C66F5284C8AB79754DE2D7C937F6B1B43803AE7A450BE0060496EE78` |
| ReactiveDB.Excel | Pass | Pass | `00C5D3C5DCFFB12E052AF4118030F6D41D9A76EB6FFB85E3B27AE2169A032C0C` |
| ReactiveDB.Http | Pass | Pass | `4697AF1AF4151E53842892508874B443D17E3C6D07124B1358C792C4E9B0A85D` |
| ReactiveDB.Iceberg | Pass | Pass | `BABBE01D5FD028D0513870D4BCA10AF2179B087C6AF6FDE471CC2A8C488DB8C1` |
| ReactiveDB.MySql | Pass | Pass | `0B591FF268ED845DB94B509CA7DB17739BBA5B7E4C700F5C8A971E2D564DF0C7` |
| ReactiveDB.Orc | Pass | Pass | `214E92EC25BFC0E6DB7AD7D14592D73F35D186443C435EFEA76BEFA18A486F41` |
| ReactiveDB.Paged | Pass | Pass | `CA4F708217060C057FB73A787CD67AFB50D2ED970307A10A8970F86A42D32026` |
| ReactiveDB.PostgreSql | Pass | Pass | `B1CADA01A1572713DCEE50B11067F88D75CD85A34E6C87E86B238A65FBEE6B90` |
| ReactiveDB.Relational | Pass | Pass | `DDB6305D893EA977E40A076FB488FF4DCDACC4CCFDFDC6674A4D96C1A19D452F` |
| ReactiveDB.Sqlite | Pass | Pass | `1854E1DB9360AF74ABBB2EDA13EA3BDF05405F7CF53A4A872B3BE3D9AFC43373` |
| ReactiveDB.SqlServer | Pass | Pass | `9DE8FE9F61533DADDD591588A0FD21169E558AD21543176DA1F3535C7FBD0C45` |
| ReactiveDB.Sync | Pass | Pass | `E72CBDFAA474AAB276FAA99808FED23182E66A953322A9FE1EF01F8889970AE1` |

A reverse comparison identified the same additions on both frameworks.

- **ReactiveDB** adds `MemoryBudget` and the read/write `MemoryBudget` properties on `Database` and `DatabaseFile`.
- **Browser** adds `BrowserCheckpoint` with its image and revision,
  `BrowserCheckpointConflictException`, and `IVersionedBrowserCheckpointStore`.
  `IndexedDbCheckpointStore` implements that interface with `ReadVersionedAsync`
  and `WriteVersionedAsync`. `BrowserDatabase` adds `ReloadAsync(CancellationToken)`.
- **Paged** adds `PagedDatabase.OpenAsync(string, int, long, MemoryBudget, CancellationToken)`.
- No API differences were reported for the other twelve optional packages.

## Host acceptance

**HOST-01 passed on Windows x64.** Published `samples/PlatformEngine` with
Native AOT on each framework. Both native executables passed 4/4 TUnit tests,
as did both managed runs. `HostedShapeTests.GeneratedCustomRow_SurvivesCheckpoint`
registers the same `host_readings` schema and source-generated
`PlatformJsonContext.Default.HostedReadingArray` on both. It subscribes before
inserting, checks the changed version and typed row, queries Unicode text and a
decimal by SQL, checkpoints, closes and verifies both views after reopen.
Each target round-trips its own file. This does not test cross-version upgrades.

**HOST-06 partially verified on Windows.** In `tests/ReactiveDB.UI.Tests`,
45 `FileAssociationTests` and one `RunningInstanceTests` case passed per
framework. Isolated fixtures check association installation, a single handover
and removal with simulated platform services. Transport preserves spaces,
quotes and Unicode and separates profiles. The handover starts with a parsed
path, so these tests do not prove that the real shell parses the registered
command correctly. No install/open/remove cycle through an actual isolated
desktop profile was run. The macOS removal path reports unsupported. Keep
HOST-06 open until a real profile round-trip verifies the exact received path
and request count, including removal.

## Conventions

- **Ownership.** A stream, reader, writer, callback or executor supplied by the
  caller is borrowed unless otherwise stated. The caller closes it after the
  operation or enumeration finishes. A sequence owns the enumerators it opens
  and releases them on failure, completion or disposal. The caller must dispose
  an abandoned enumerator or signal subscription.
- **Concurrency.** Immutable containers do not deep-copy rows, values, callbacks,
  or callback closures. Keep keys and shared values stable. Separate enumerations
  have separate iterator state, but may still share a non-replayable source,
  delegates or an external stream. Do not advance one enumerator or share one
  stream concurrently. Delegate, comparer and I/O failures propagate to the
  caller; the library does not make these dependencies thread-safe.
- **Errors and nulls.** Required reference arguments are non-null. Explicit
  argument guards generally throw `ArgumentNullException`; invalid values may
  throw `ArgumentException` or `ArgumentOutOfRangeException`. Iterator work,
  including input validation performed during iteration, can fail on
  `MoveNextAsync`; async methods report errors when awaited. Cancellation
  propagates as `OperationCanceledException`, but a previously published commit
  is not rolled back. SQL row dictionaries use `object?` for SQL `NULL`; an
  absent column is not interchangeable with a present null value.
- **Serialization.** Generic typed persistence and JSON Lines require
  `JsonTypeInfo` supplied by the caller. For trimming and Native AOT, generate it
  with `JsonSerializerContext` for the actual row type (array metadata for typed
  tables) and all custom types or converters it uses. ReactiveDB passes the
  supplied metadata to `JsonSerializer` and does not discover those types by
  reflection. SQL-managed persistence and untyped interchange use built-in
  encoders and parsers, not caller JSON metadata.

## Databases, transactions and execution

| API | Ownership, concurrency, nullability and failures |
| --- | --- |
| `Database`: constructor, `Current`, `WatchAsync`, `WriteAsync`, `ExecuteSqlAsync`, `ExecuteReturningAsync` | No disposal. Reads obtain an atomically published catalog; watchers yield the initial and latest visible version and can skip intermediate versions. The write callback is invoked once, not replayed after conflict. Exceptions, cancellation before publication and a competing commit abort the staged write; external callback side effects are not rolled back. Returning rows are materialized. |
| `DatabaseFile`: `OpenAsync`, `FileExtension`, `Current`, `WatchAsync`, `WriteAsync`, `ExecuteSqlAsync`, `ExecuteReturningAsync`, `CheckpointAsync`, `CheckpointPagedAsync`, `CheckpointFormat3Async`, `DisposeAsync` | `OpenAsync` acquires an exclusive sidecar lease. The caller must `await using` it; disposal releases file ownership, shuts down extension services and wakes watchers. Repeated disposal is safe. `Current` remains readable and a watch completes on close; writes and checkpoint operations reject a closed file. Opening can fail for invalid input, an unavailable lease, corrupt storage or I/O. Concurrent writers can conflict; checkpointing preserves journal segments for later commits. The three checkpoint methods select distinct formats. A successful write or checkpoint is a durable acknowledgement under the [durability contract](durability.md). |
| `DatabaseTransaction`: `Basis`, `Create`, `Open`, `Drop`, `QuerySql`, `ExecuteSqlAsync`, `ExecuteReturningAsync`, `NextValue`, `CurrentValue` | Use sequentially within the write callback. `Basis` is the preceding snapshot; query binding sees the transaction's staged state at call time. Await writes before returning. Staged handles cannot alter already published versions. Duplicate creates, referenced drops or a sequence with no current value can throw `InvalidOperationException`. Missing names throw `KeyNotFoundException`; incompatible typed opens throw `InvalidCastException`. Null names and definitions are rejected. |
| `DatabaseSnapshot`: `Version`, `Names`, `SequenceNames`, `Open`, `QuerySql` | No disposal. A snapshot pins the committed catalog; `Open` returns a detached table sharing immutable indexes. Missing names and mismatched type arguments throw `KeyNotFoundException` and `InvalidCastException`, respectively. SQL binding can fail at call time; sources and evaluators can still fail while enumerating. A file snapshot does not take or prolong the file lease. |
| `Table<TKey,TRow>` and `Table<TKey,TRow>.Snapshot`: constructor, `Current`, `Version`, `Rows`, `ReadAsync`, `WatchAsync`, `InsertAsync`, `InsertFromAsync`, `UpsertAsync`, `UpdateAsync`, `DeleteAsync` | The table atomically publishes immutable indexes. A read pins a version at call time; watchers can skip versions. No table disposal. `InsertFromAsync` buffers a finite sequence before publishing. Input collections must stay stable; selectors and predicates must tolerate retries. Duplicate insert or conflicting update keys fail with `InvalidOperationException`. The primary key is non-null and rows are not deep-copied. |
| `DatabaseSchema`: constructor, `Register`; `TableDefinition<TKey,TRow>`: constructor, `Name`, `WithColumn`, `WithKeyColumn`, `WithRowFactory` | Immutable builders; methods return new configurations and retain delegates/metadata by reference. `Register` binds typed recovery and persistence to caller-supplied array metadata without creating a table. Invalid names, duplicate/conflicting definitions and SQL writes without a required row factory are distinct errors. Column selectors may return SQL null; the row factory receives nullable cells. |
| `ISqlExecutor.ExecuteSqlAsync`, `ISqlReturningExecutor.ExecuteReturningAsync`, `SqlBatchExtensions.ExecuteBatchAsync` | Required SQL text is non-null. A malformed or unsupported single statement can throw `FormatException`; batching validates framing and stages the statements in sequence for atomic publication. Returning requires a valid projection or a sequence query. Ownership/thread safety follow the concrete executor; the interfaces do not grant parallel use. |
| `SqlWriteQueue`: constructor, `ExecuteSqlAsync`, `DisposeAsync` | Multi-producer bounded admission, one executing command at a time; the executor is borrowed. Disposal stops admission and drains accepted work without disposing the executor. A valid enqueue after close fails with `ObjectDisposedException`. Pending cancellation can prevent execution; running cancellation is delivered to the executor. Capacity must be positive. Do not call back into the same queue from an executing command. |
| `SqlParameters.Prepare`, `SqlParameterTemplate.Bind` and `BindNamed`, `BoundSqlParameters.Query` and `ExecuteAsync` | Templates and bindings are reusable, with binding state scoped to each execution/enumeration. Binds take a private set of scalar values; the caller can pass SQL null explicitly. Invalid placeholders, missing or surplus bindings, and unsupported values fail rather than being interpolated. The transaction/executor retains its own concurrency and lifetime restrictions. |

## Storage and interchange

| API | Ownership, concurrency, nullability and failures |
| --- | --- |
| `TableStorage.SaveAsync` and `LoadAsync` | Own their file handles. Save snapshots a table and stages replacement; load returns an independent table. Both require caller-provided row-array metadata. Bad JSON can throw `JsonException`; filesystem and conversion errors propagate. |
| `DatabaseBackup.WriteAsync` and `WriteToStreamAsync`, `DatabaseRestore.RestoreAsync`, `DatabaseIntegrity.CheckAsync`, `DatabaseCheckpointPages.ReadAsync` | Backup captures a supplied commit. Path APIs own handles they open; the stream overload, restore input and page reader leave the caller's streams open. Stream output may contain partial bytes on failure and is not atomic; restore stages and validates before publishing to a new destination. Integrity checking returns a snapshot, not an open handle. Bad framing/checksums raise `InvalidDataException`; a page read additionally requires readable, seekable input and a valid page index. Typed recovery uses the registered codecs. |
| `Csv` and `CsvDictionaries`: `ReadAsync`, `WriteAsync`; `CsvOptions`: constructor, `Default`, `Delimiter`, `Quote` | Readers/writers stay open; iteration advances the reader. A null cell differs from a quoted empty field. Options are immutable and reject invalid delimiter/quote combinations. Invalid CSV or headers fail while reading; writes consume rows and may leave partial output on error. |
| `JsonLines.ReadAsync` and `WriteAsync` | Borrow stream and source. Reads enforce the positive byte limit and can return null when the type metadata permits it; invalid or oversized records can raise `JsonException`. Writes use caller metadata and reject indented serialization. Output already written is not rolled back. |
| [Arrow scalar types](ArrowScalars.md) | The decimal writer overloads require a matching `ArrowDecimalType` per `ArrowDecimalValue` column. No implicit rounding occurs. `ArrowDayTimeInterval`, `ArrowMonthDayNanosecondInterval` and `ArrowYearMonthInterval` preserve signed components. A `typeof(DBNull)` column accepts only nulls. |
| [Arrow byte views](ArrowByteViews.md) | `ArrowNestedType.BinaryView()` declares `byte[]` values and `Utf8View()` declares `string` values. Views support nested values, dictionary values, managed batch slices and flat leased exports. Values up to 12 bytes are inline. Writes use one external payload buffer and reads accept multiple. A 256 MiB logical byte limit applies across all byte-view columns per record batch. |
| [Arrow run-end encoding](ArrowRuns.md) | `ArrowNestedType.RunEndEncoded(value, runEndBitWidth)` accepts signed 16-, 32- or 64-bit run ends. Consecutive equal values, including nulls, are coalesced into runs. |
| `ArrowIpc.ReadStreamAsync`, `ReadFileAsync`, `WriteStreamAsync`, `WriteFileAsync` | Borrows the stream and leaves it open. `ReadFileAsync` needs a seekable stream and moves its position. Writes can leave partial output and reject values that do not match the schema. Reads borrow readable input, consumed by enumeration. Rows map nullable cells to managed values. Malformed or unsupported IPC data can fail during enumeration. No JSON metadata is required. |
| [Arrow nested IPC](ArrowNested.md) | `WriteNestedStreamAsync` and `WriteNestedFileAsync` take `(rows, schema, destination, cancellationToken)` with `IReadOnlyDictionary<string, ArrowNestedType>` schemas. Compression overloads put `ArrowIpcCompression` before the destination. Lists, including `ListView(element)` and `LargeListView(element)`, map to `object?[]`; structs map to `Dictionary<string, object?>`. `Map(key, value)` maps to `KeyValuePair<object, object?>[]`, preserving entry order and duplicate keys; keys must be non-null and values may be null. See [Arrow maps](ArrowMaps.md). List-view input ranges may overlap. The cell budget charges physical child slots and visible slots, including repeated appearances. Schemas support up to 32 levels and 65,536 nodes. Nested dictionary encoding is unsupported. |
| [Arrow dictionary writing](ArrowDictionaryWriting.md) | `WriteDictionaryStreamAsync` and `WriteDictionaryFileAsync` opt in to dictionary encoding. Row overloads take `rows, schema, encoding, destination, token`, with `decimalTypes` before `encoding` for decimal schemas. Managed batch overloads take `batch, encoding, destination, token`. `ArrowDictionaryEncoding(columns, maxEntriesPerColumn, compression)` accepts a per-column limit from 1 through 16777216 and optional LZ4 or Zstandard compression. Writers emit signed 8, 16 or 32-bit indices, null indices and delta additions. |
| [Arrow IPC compression](ArrowCompression.md) | Stream and file reads automatically decode Zstandard and LZ4 buffers, including dictionary batches. `WriteZstdStreamAsync`, `WriteZstdFileAsync`, `WriteLz4StreamAsync` and `WriteLz4FileAsync` provide row, decimal schema and `ArrowManagedBatch` overloads. LZ4 reads accept linked and independent frames with optional checksums and content size. External dictionary IDs are unsupported. LZ4 writers use independent 4 MiB blocks, a content checksum and a raw buffer with a `-1` prefix when compression is not beneficial. The optional fourth `maxDecodedBytes` argument to `ArrowReadLimits` bounds decoded bytes in compressed batches and defaults to `long.MaxValue`. A 256 MiB decoded limit also applies to each compressed batch. |
| `Parquet.ReadAsync`, `QueryParquetAsync`, `QuerySchemaAsync`, `QueryKeyValueMetadataAsync`, `ReadBloomFiltersAsync`, `ProbeBloomFiltersAsync`, `ReadColumnMetadataAsync`, `ReadFileMetadataAsync`, `ReadKeyValueMetadataAsync`, `ReadSchemaAsync` | Caller owns the seekable reader and stream position; use a distinct stream per overlapping read. Metadata and results do not own file handles. Missing statistics, Bloom filters and key-value values are nullable. Unsupported encodings or invalid contents can fail even after the first row or metadata section. |
| `Parquet.WriteAsync` (four overloads), `WriteFieldsAsync` (two overloads), `ParquetField`, `ParquetTimeUnit`, `ExportAsync`, `ParquetExportExtensions.ExportParquetAsync`, `ParquetCompression` | Stream writes leave the destination open and can leave partial output. Path export stages a complete file before replacement and owns its file handles. Column values may be null; schema, rows and destination are required. Invalid schema, values or options fail rather than coercing unsupported types. Compression enumerates supported output codecs. |
| `ParquetBloomFilter`: constructor, `FromBytes`, `ToBytes`, `Add`, `MightContain` | Owns its filter bytes; construction from bytes and export copy their arrays. Input bytes are borrowed during hashing. `Add` mutates the filter, so callers must synchronize it with readers and other writers. Invalid filter sizes and null arrays are rejected. A positive probe is probabilistic. |
| `ParquetColumnMetadata`, `ParquetColumnStatistics`, `ParquetFileMetadata`, `ParquetSchemaRow` | Metadata fields and record-generated members have no disposal. Absent statistics, bounds, annotations or author metadata are represented as nullable values. Public record construction does not promise to deep-copy caller-supplied lists; callers must retain stable values when sharing records. |
| `CsvQueryExtensions.QueryCsvAsync` and `QueryCsvAutoAsync`; `JsonAutoQueryExtensions.QueryJsonAutoAsync`; `JsonLinesQueryExtensions.QueryJsonLinesAsync` and `QueryJsonObjectsAsync`; `BlobReadQueryExtensions.QueryBlobReadAsync`; `ParquetQueryExtensions.QueryParquetAsync`; `ParquetSchemaQueryExtensions.QuerySchemaAsync`; `ParquetKeyValueMetadataQueryExtensions.QueryKeyValueMetadataAsync`; `ParquetBloomQueryExtensions.QueryBloomProbeAsync` | Query against caller-owned input. Keep it open for the entire query; replay and concurrency depend on the input. Nullable cells come from SQL and the input format. Binding and configuration failures can occur at creation; format, stream and evaluation failures can occur while advancing. |

## Typed sequences and values

| API | Ownership, concurrency, nullability and failures |
| --- | --- |
| `AnalyticsExtensions.AggregateBy`, `ScanBy`, `RowNumberBy`, `ApproxCountDistinctAsync`, `ApproxQuantileAsync`, `ReservoirQuantileAsync`, `ApproxTopKAsync`; `GroupingExtensions.AggregateBySets` | Borrow source and callbacks. Aggregate/scan state is per execution and grouping sets copy the selector list at construction. A null grouping-set selector means grand total. Quantile and top-k treat absent observations as documented nullable results; fraction, sample count and `k` must be within their supported bounds. |
| `IntegerJoinExtensions.JoinIntegersAsync`, `IntegerJoinKind`, `IntegerJoinMatch` | Index the finite right stream once, probe borrowed left batches and emit owned batches of global logical offsets. Null keys never match. Repeated selections and duplicate keys retain order. Reject missing streams, unknown kinds and nonpositive batch sizes before enumeration. Cancellation covers both streams and duplicate output. |
| `JoinExtensions.InnerHashJoin`, `OuterHashJoin`, `SemiJoin`, `AntiJoin`; `LateralJoinExtensions.LateralJoin`; `OrderedJoinExtensions.PositionalJoin` and `AsOfJoin`; `AsOfMatch` | Borrow streams, selectors, comparers and projections. Hash/as-of joins can buffer one side; positional joins advance both streams without buffering them. Null keys do not join in hash joins. Unmatched projections are optional where nullable; positional joins require all three. Unknown as-of directions and null required callbacks fail. |
| `MultisetExtensions.ExceptAll` and `IntersectAll`; `OffsetExtensions.Lag` and `Lead`; `PivotExtensions.Pivot`; `UnnestExtensions.Unnest`; `UnpivotExtensions.Unpivot`; `SqlExtensions.QuerySql` | Borrow source and delegates. Optional comparers fall back to defaults. Offsets must be nonnegative and may emit the caller's default; unnest ignores null/empty nested lists and reports one-based positions. Unpivot validates and copies column bindings. SQL output allows null values and can fail during binding or enumeration. |
| `TableIngestionExtensions.IngestAsync`, `IngestionProgress` | Enumerating commits one chunk at a time; stopping or failing does not undo earlier chunks. Supply a positive chunk size and a callback that isolates rows when a producer reuses objects. The progress record and its generated members carry only counts. |
| `IntegerSetBatch`, `Count`, `ColumnCount`, indexer and `IntegerSetBatchExtensions.SetBatchesAsync` | The constructor copies the nonempty list of column descriptors. Their backing buffers are borrowed. Columns can select different physical positions but must have equal logical counts. [Composite set operations](IntegerBatchSets.md) require consistent column counts across both inputs and compare complete logical rows, including null positions. |
| `IntegerSetExtensions.DistinctBatchesAsync`, `IntegerSetBatchExtensions.DistinctBatchesAsync`, `IntegerSetBatchExtensions.DistinctByBatchesAsync` | [Streaming distinct](IntegerBatchSets.md) keeps the first row per key. Selected zero-based ordinals are copied at the call. An empty list or negative ordinal fails immediately. An ordinal beyond the input width fails when the first batch arrives, even if that batch has no rows. Memory grows with distinct key count. |
| `IntegerSetOperation`, `IntegerSetExtensions.SetBatchesAsync` | [Integer sets](IntegerBatchSets.md) compare nulls as equal and preserve encounter order. Selection indices can repeat. Each enumeration owns its key state. Returned batches own their storage and have at most 2,048 lanes. Non-unions index the right input first. |
| `IntegerBatch`, `IntegerBatchReduction`, `IntegerBatchReductionExtensions`, `NullableIntegerBatchReductionExtensions` and `BatchedBetweenExtensions.WhereBetween` | Batch values, validity masks and selections borrow memory, which must stay stable during use. `default(IntegerBatch)` is an empty batch. Constructor validates masks and selection indices. Reduction overloads compute an exact `Int128` sum and optional extrema; an empty or all-null reduction has absent extrema. Filtering retains lane/selection semantics. |
| `ReactiveStreamsExtensions`: `ObserveQuery`, `ToSignal`, `InsertInto`, `ForEachSignal`, `ExecuteSqlSignal`, `ExecuteReturningSignal`; `QueryObservation` | Cold subscriptions; each starts its own read or write. Dispose the subscription to stop observation, not the database. Watch-based observation can coalesce versions. `ForEachSignal` awaits callbacks sequentially. Null required inputs fail at construction; write execution errors are reported to subscribers. Write-signal SQL is passed through to the executor for parsing. Observation rows use immutable maps with nullable cells. |
| `Blob`: `Bytes`, equality, hash and formatting; `Interval`, `ExactDecimal`, `NanosecondTimestamp`, `TimeWithOffset`, `SpatialEnvelope`: constructors, properties, operators, comparisons and conversions | Managed values with no handles. `Blob.Bytes` is a read-only span over the value's backing bytes. Interval ordering uses a normalized magnitude; record equality still compares fields. Nanosecond timestamps distinguish UTC-adjusted and local counts and expose fallible conversions. Time-with-offset validates ranges; `Parse` throws on bad text while `TryParse` accepts null and reports failure. Spatial envelopes require finite ordered bounds. |
| `SpatialEnvelopeIndex<TKey>`: constructor, `Count`, `Search`; `SqlLogicalType`: `Parse`, descriptor properties, equality and formatting; `SqlEnumDomain`: constructor, descriptor properties, `CreateValue`, `Range`; `SqlEnumValue`: `Domain`, `Code`, `Label` | No disposal. Spatial construction consumes the source once and captures entries; keep reference keys stable. SQL descriptors own read-only shape/label collections. Invalid SQL type declarations throw `FormatException`; enum domains reject invalid or duplicate labels and cannot range across incompatible domains. Nullable descriptor fields represent inapplicable parameters. |

### Value and metadata members

| Members | Specific contract |
| --- | --- |
| `BitString.Parse`, `FromBytes`, `ToByteArray`, `ToString`, `ByteCount`, `Length`, indexer | [Packed sequences](bit-sequence-functions.md) copy incoming and outgoing bytes. The index starts at zero on the left. Parsing rejects nonbinary digits. Byte input requires minimal storage and zero low padding. |
| `BitString.CountOnes`, `IndexOf`, `SetBit`, `PadLeft`, equality, hashing and ordering | Immutable values support concurrent reads. Search returns a zero-based offset or −1. Updates preserve the source. Invalid indices and shrinking pads throw. Shorter prefixes sort first and equality includes length. |
| `Interval.Months`, `Days`, `Microseconds`, `CompareTo` | Calendar components remain separate. Comparison is not a substitute for component-wise equality. |
| `ExactDecimal.Coefficient`, `Scale`, `Precision`, `MaximumPrecision`, `Parse`, `TryParse`, `ToString`, `FromDecimal`, `ToDecimal` and explicit `decimal` conversions | The constructor rejects a scale outside 0 to 38 or a coefficient of 39 or more digits. Parsing never rounds; `Parse` throws on bad text while `TryParse` accepts null and reports failure. Conversion to `decimal` throws `OverflowException` unless the value fits exactly. Record equality compares coefficient and scale. |
| `NanosecondTimestamp.NanosecondsSinceUnixEpoch`, `IsAdjustedToUtc`, `FromDateTimeOffset`, `FromLocalDateTime`, `FromEpochMicroseconds`, `FromJulianDay`, `ToEpochMicroseconds`, `ToJulianDay`, `TryGetDateTimeOffset`, `TryGetLocalDateTime` | Offset input becomes a UTC instant; local date/time is not shifted. Conversion to microseconds floors fractional parts. Invalid time-of-day or arithmetic overflow can fail; the `TryGet…` members report when the kind, range or precision cannot be represented. |
| `TimeWithOffset.LocalMicroseconds`, `OffsetSeconds`, `ComparisonKey`, `ComparisonKeyVersion`, `CompareTo`, `ToString` | Comparison uses the versioned key, not lexicographic text or offset alone. `IComparable` rejects an object of a different type. |
| `SpatialEnvelope.MinX`, `MinY`, `MaxX`, `MaxY`, `Intersects` | Bounds are stored in the supplied coordinate system; intersection includes boundary contact. |
| `IntegerBatch.Values`, `Validity`, `Selection`, `Count`; `IntegerBatchReduction.Sum`, `Count`, `Minimum`, `Maximum` | Absent validity means all lanes are valid; absent selection means sequential lanes. A selection can repeat physical lanes. Batch count is logical length; reduction count is non-null lanes. |
| `SqlLogicalType.Name`, `BaseName`, `Children`, `FieldNames`, `Precision`, `Scale`, `ArrayLength`, `TemporalUnit` | Canonical `Name` determines equality, hash and formatting. `Children` and `FieldNames` describe nested shape without transfer of mutable storage. Precision, scale, array length and temporal unit are null when not present. |
| `SqlEnumDomain.Catalog`, `Schema`, `Name`, `Labels`, `SqlEnumValue.Domain`, `Code`, `Label` | Names identify the domain; labels retain declaration order. An enum value refers to one immutable domain and the ordinal code within it. |
| `ParquetFileMetadata.Version`, `RowCount`, `RowGroupCount`, `CreatedBy`, `ColumnCount`; `ParquetSchemaRow.Path`, `Name`, `Depth`, `Repetition`, `PhysicalType`, `ConvertedType`, `LogicalType`, `TypeLength`, `Scale`, `Precision`, `FieldId`, `ChildCount` | Describe the on-disk footer and schema. The nullable fields describe optional annotations and attributes, not failed parsing. |
| `ParquetColumnMetadata.RowGroupIndex`, `Path`, `ColumnId`, `Codec`, `Encodings`, `NumValues`, `CompressedSize`, `UncompressedSize`, `DataPageOffset`, `DictionaryPageOffset`, `Minimum`, `Maximum`, `MinimumValue`, `MaximumValue`, `Statistics`; `ParquetColumnStatistics.MinValue`, `MaxValue`, `LegacyMin`, `LegacyMax`, `NullCount`, `DistinctCount`, `IsMinValueExact`, `IsMaxValueExact` | Column metadata describes one chunk, including optional offsets and decoded bounds. Statistics expose nullable raw encoded bounds, counts and exactness flags separately from decoded values. Missing statistics must not be interpreted as a zero count. |
| `IngestionProgress.ChunkNumber`, `Count`, `Total`; `QueryObservation.Version`, `Rows` | Report a committed chunk or an observed catalog version. Values, record equality, deconstruction and formatting carry no disposal or I/O obligations. |
| `AsOfMatch.AtOrBefore`, `Before`, `AtOrAfter`, `After`; `ParquetCompression.Uncompressed`, `Snappy`, `Gzip`, `Brotli`, `Lz4Raw`, `Zstandard` | As-of directions select inclusive or strict inequalities. Parquet codecs select an output representation without changing row values. |
| `IntegerBatchReductionExtensions.ReduceIntegersAsync`, `NullableIntegerBatchReductionExtensions.ReduceIntegersAsync` | Both accept finite asynchronous sources. A scalar non-nullable source contributes every item; nullable scalars and batches skip nulls. |
| `IoTIngestion<TKey,TRow>` | One shared bounded writer serializes concurrent producers into atomic batches. Cancellation controls admission only. Duplicate keys and conflicts fail the batch without replay. Dispose asynchronously before the underlying database. |
| `LocalTableCacheExtensions.WithLocalCache`, `LocalTableCache<TKey,TRow>` | Read the current or an explicit snapshot. Cache publication and eviction are synchronized. Materialized arrays retain row references. Streaming observes enumeration cancellation. Clear releases retained arrays without invalidating results already returned. No disposal obligation. |
| `Variant.Create`, `Value`, `Type`, equality, hashing and rendering | The factory recursively detaches mutable containers. A nested null has category `VARIANT_NULL`. Object keys must be strings. Invalid keys or excessive nesting throw `FormatException`. The immutable tree can be shared. |

## Additional core contracts

A released type can also have new overloads. The following decisions apply to
every member family in the inventory alongside the conventions above. Synchronous
values and options have no independent cancellation or disposal. Treat a default
struct, unvalidated record or cast enum as untrusted input until the consuming
operation validates it. A non-nullable annotation alone provides no runtime guard.

### Sessions, capabilities and lifetimes

| Surface | Review and caller obligations |
| --- | --- |
| `WriteWithRetryAsync`, `DatabaseWriteAttempt`, `DatabaseWriteConflictException`, `DatabaseWriteRetryOptions` | Opting in permits callback replay after conflicts. Identify each attempt by its database, attempt ID, number and base version. The conflict carries the latest version. Limit attempts to 1–1024 and make side effects replay-safe. Timeout is cooperative across attempts. |
| `DatabaseConnection`, `SqlScriptResult`, `SqlLiveDatabase` | Use a connection for session-local attachments, live table bindings, transaction state and ordered script results. Serialize related commands. A script can fail after earlier statements have run. Keep the supplied database alive and asynchronously dispose the connection to release its attachments. The live mapping validates names and table functions. Results associate materialized rows with a statement ordinal. |
| `DatabaseConnectionPool`, `PooledDatabaseConnection` | The pool supports competing borrowers under one principal. Rent can time out, be canceled or fail on closure. Size must be positive. Use one lease per logical session. Finish watches and readers before returning it with `DisposeAsync`. Dispose the pool separately. Keep the database or file alive throughout. |
| `DatabaseSqlSession`, `RestrictedSqlSession` | Principal-bound execution and watch use the owning database. A restricted reader instead borrows a snapshot and grants named sources explicitly. Configure grants before reading. Authorization, format and source failures can surface during enumeration. Neither wrapper transfers ownership of the database. |
| `SqlDiagnostic.Get`, `SqlDiagnosticCategory`, `DatabaseSnapshot.SetLogDirectory` | The original exception remains catchable. A null diagnostic means no attached detail. Code/category identify failures, hint is optional, offsets are UTF-16, line/column/statement are one-based. The host chooses the log path. Setting it changes shared session configuration even though the catalog is a snapshot. Configure before concurrent use. |
| `SqlShellEnvironment` | Hosts check permitted names and explicitly enable a copied, flow-local snapshot. Null names now fail at entry. Missing permission fails closed. Dispose nested scopes in reverse order. A null variable value is distinct from a disallowed name. |
| `ExternalResourceRegistry`, `ExternalResourceHandle` | A handle is an opaque host generation, constructed only by its registry. Registration and removal serialize access. Provider callbacks must not block on another registry operation. Create, register and deregister now reject missing or blank identifiers. A failed binding of an owned resource enters pending cleanup. Deregister only removes a name. Destruction requires no live bindings and explicit approval. Retry with the same operation ID after failure. |
| `DatabaseFile.PendingJournal`, `DatabaseJournalStatus` | A value copy taken from memory. It counts commits that no checkpoint contains and excludes segments that format 3 keeps for recovery. A concurrent commit or checkpoint can change it right after the read. Use it to decide when to checkpoint, not to prove durability. |
| `DatabaseFileOptions`, `IDatabaseKeyProvider`, `DatabaseKeyRing`, `DatabaseEncryptionStatus`, `DatabaseKeyException` | The host owns the optional provider and disposes its ring. A missing provider selects plaintext for creation. A missing or wrong key can prevent open. Copy into the supplied buffer within the call. The synchronized ring rejects duplicate IDs and removal of its current key. Ring rotation and file wrapping/data key rotation are separate operations. Read revision, generation and pending state before retrying. See [storage](EncryptedStorage.md). |
| `DatabaseLinkTls`, `DatabaseLinkServer`, `DatabaseLinkClient` | Dispose authenticated streams returned by TLS. Connect transfers transport ownership to the client. Server overloads distinguish host-owned authenticated streams from owned raw transports. Register and authorize fixed operation names. Validate origins for WebSockets. `ConnectWebSocketAsync` with a client certificate and optional private roots requires `wss` and mutual authentication, and throws `PlatformNotSupportedException` in browsers. `ServeReactiveWebSocketAsync` serves a WebSocket of an authenticated principal with the callbacks of a custom host. Authentication, cancellation, I/O and remote refusal can terminate a call. A dropped response, a cancellation after submission or an invalid answer leaves a command outcome uncertain, and the message says so. |
| `DatabaseLinkSubscriptionManager`, `DatabaseLinkUpdate`, `ReconnectingDatabaseLink`, `DatabaseLinkConnectionState` | Share a manager only within one authorization scope. The operation name selects a single producer. Disposing the last watcher stops it. Updates copy required UTF-8 bytes on construction and expose a read-only view. Keep the reconnecting client alive for subscriptions, observe state transitions, then dispose asynchronously. Query watches resume at the latest snapshot. Commands are never automatically replayed. |

### Host extension points

- `ApplicationScalarExtension`, `ApplicationAggregateExtension` and
  `ApplicationTableExtension` expose registration constructors because a host
  supplies versioned definitions. Keep execution and dispatch internals private.
  `ApplicationScalarFunction` and `ApplicationAggregateFunction` factories validate SQL names, argument and return types.
  Match `ScalarNullHandling` to the callback's ability to accept nulls and
  `ScalarVolatility` to its actual stability. An `ApplicationScalarCallback`
  may see nullable cells. Allocate independent aggregate state per group.
  Do not rely on serialization of host callbacks. Callback failures propagate.
- `ApplicationTableFunction` copies the argument types and ordered
  `ApplicationTableColumn` schema, rejects duplicate names and negative estimates,
  and retains the `ApplicationTableReader`. Its cancellable enumerator must
  respect `MaximumBatchSize`. Projection, comparisons and limit in
  `ApplicationTableScan` are advisory. Only the engine builds a scan or an
  `ApplicationTableFilter`. Readers inspect the ordinal, operator and typed
  non-null value. They cannot replace a hint in place.
- `ApplicationExtension` and its `ApplicationExtensionActivator` add a lifecycle
  to the same definitions. The `ApplicationExtensionManifest` is immutable:
  `Register` and `WithPolicy` return a new manifest. `ExtensionHostPolicy`
  grants file roots, endpoints and secrets by name. Without a policy the scoped
  services of `ExtensionActivationContext` refuse every request. The policy
  limits the services, not the code of the extension. Failures use
  `ExtensionException` with an `ExtensionErrorCode` and `ExtensionPhase`, and
  never repeat the message of a callback. Release resources with
  `Database.ReleaseExtensionsAsync`. See [extensions](application-extensions.md).
- `ApplicationTableBinder` returns an `ApplicationTableBinding` with the columns
  of one call. `ApplicationTablePartitions.CreateReader` runs an
  `ApplicationTablePartitionedScan`. Each `ApplicationTablePartition` is used by
  one worker at a time and disposed once. Derived types release their state
  even after an early stop.
- `ExtensionObject` holds a versioned payload that the database file keeps for an
  extension. Its owner interprets the bytes. `ExtensionSketch<TState>` merges
  only states with an equal `ExtensionSketchDescriptor`. See
  [objects](extension-objects.md) and [sketches](extension-sketches.md).
- `ExtensionCodec` supplies the common schema identity. Derive from
  `ExtensionCodec<T>` to implement parse, format, encode, decode and optional
  ordering. Register via `DatabaseSchema.RegisterCodec`. Preserve decoding of
  earlier payload versions. `ExtensionValue` retains the application value,
  which must remain stable. `ExtensionCodecUnavailableException` distinguishes
  missing and incompatible bindings with nullable version details. Explicit
  delegates, concrete codecs and generated metadata keep these paths statically
  reachable. Hosts must root any additional types used by their own code.

### Scans, interchange and numeric operations

| Surface | Review and caller obligations |
| --- | --- |
| `FileQueryExtensions`, `FileQueryOptions`, `SqlFileReader`, `SqlFileReaderContext`, `SqlManagedRecords`, `SqlFileTable` | The host grants a file root and registers readers. A reader owns streams it opens. Only `Open(null)` selects the input. Resolve and table-resource open now reject null or blank references before URI checks. Escapes and remote children fail. Keep table arrays stable, allow null type entries and cells, and honor cancellation through decoding. The managed factory snapshots declarations and checks layout. |
| `ISqlRemoteFileAccess`, `ISqlRemoteFile` | The host supplies access policy and publication limits. Dispose individual streams. Failures may occur after opening, during reads or after submitting publication. Keep the policy alive and do not assume cancellation reverses publication. |
| `CsvReject`, `CsvRejectReason`, `CsvQueryExtensions`, `JsonAutoQueryExtensions`, `JsonLinesQueryExtensions`, `BlobReadQueryExtensions`, `CompressedQueryExtensions` | Auto-detection samples input. Explicit modes keep declared schema. CSV quote, escape and null marker affect parsing. Rejection callbacks identify record, field and reason. Preserve nullable cells. `QueryCompression` selects the input codec. Decompression and conversion failures may occur after earlier rows. Keep callbacks and streams alive until enumeration ends. |
| `ArrowNestedType`, `ArrowDictionaryEncoding`, `ArrowIpcCompression`, `ArrowReadLimits`, `ArrowManagedBatch`, `ArrowExportBatch`, `ArrowIngestionExtensions` | Schema factories describe nested layout. Match field widths, dictionary bounds and compression to the writer. Readers bound compressed and decoded data, rows and cells. Managed slices share columns. Getters validate coordinates and preserve nulls. Use a separate retained lease for each consumer of exported pooled memory and release every lease. Never read after disposal. |
| `ParquetField`, `ParquetTimeUnit`, `ParquetReadLimits`, `ParquetWriteOptions`, `ParquetScanOptions`, `ParquetBloomFilter` and Parquet query, ingestion and export extensions | `ParquetIngestionExtensions` stages projected rows for one commit. Field IDs, requiredness, temporal units, nested structure and writer limits affect encoding. Metadata and bloom probes support pruning, with possible false positives. Serialize filter mutation. Keep options, callbacks and buffers stable through enumeration. Validate limits before large reads. Invalid shape, unsupported encodings, corrupt pages and cancellation can interrupt a scan. |
| `ParquetEncryptionExtensions`, `ParquetEncryptionAlgorithm`, `ParquetEncryptionReadOptions`, `ParquetEncryptionWriteOptions`, `ParquetKeyResolver` | Configure scoped read/write policies before use. Resolver and metadata remain host inputs. Keep buffers stable and do not share a stateful resolver concurrently. Missing credentials and failed validation abort reads. These options are separate from database file keys. |
| `SqliteSnapshot`, `SqliteSchemaEntry`, `SqliteColumnInfo`, `SqliteAffinity`, `SqliteTableInfo`, `SqliteRow` and `SqliteMigration` | Hold a consistent source and WAL until async disposal. Honor stream ownership flags. Register functions and collations before reads. Seek and range APIs depend on key order, row identity and collation. Absent rows and nullable declarations are expected. `SqliteIndexMigration` reports eligibility. `SqliteIndexImportMode.RequireAll` can reject a plan before loading. `SqliteMigrationOptions` selects batching and expectations. `SqliteMigrationResult` reports rows, batches, version and atomicity. Nonatomic migration can leave acknowledged batches after error or cancellation. |
| `IntegerJoinExtensions`, `IntegerJoinKind`, `IntegerJoinMatch`, `IntegerWindowExtensions`, `IntegerWindow`, `IntegerStatisticsExtensions`, `IntegerMoments`, `IntegerRegression` | Match ordinals are nullable for absent sides. Keep input buffers stable through enumeration. Window bounds and destination length are checked. Row and valid-value counts differ. Empty or degenerate samples can lack averages or regression statistics. Merge independent accumulations, and avoid concurrent writes to one destination. |
| `IntegerSetBatchExtensions` | Renamed from `IntegerSetWideExtensions` to match the actual receiver element type. Single-column streams keep `IntegerSetExtensions`. Public visibility is needed for extension lookup. Existing extension-call examples and tests need no syntax change. |


## Optional library contracts

The public facades isolate optional dependencies. Descriptors are
public where callers construct schemas, plan work or inspect results. Keep
parsers, wire encoders, caches and provider plumbing internal.

For the format libraries, keep input and output streams open for the whole
operation. A direct stream is borrowed. A resolver must return a fresh stream
for the library to dispose. Access to one stream is sequential. A new enumeration
can start at a different stream position. Seek-based scans require stable content.
Async enumeration can fail after yielding rows. Dispose on early exit. Cancellation
can leave partial output. Treat options, arrays, dictionaries and nested values
as shallow even on records. Use separate streams and thread-safe callbacks when
running operations concurrently. Managed schema readers use explicitly supplied
columns and callbacks. Host code, providers and codecs still need their own
trimming and AOT validation.

| Package | Member review |
| --- | --- |
| Avro | `AvroFile` separates raw, logical, projected, resolved, block and range reads. Keep `AvroFileIndex` and its `AvroBlock` offsets with the original file. `AvroUnion` preserves the branch even for null. `AvroDecimal`, `AvroDuration` and `AvroNanoseconds` preserve scale, duration components and time precision. Select an `AvroCodec` supported by the writer. Schema, range, compression and record failures can interrupt decoding. |
| DeltaLake | `DeltaLakeSnapshot.LoadAsync` resolves a version. Active files are a read-only snapshot. Row and partition reads still need the resolver. `DeltaLakeHistory` exposes `DeltaLakeCommit` and `DeltaLakeAction`, with nullable fields for absent log data. Bound line sizes. Missing logs, invalid versions and unsupported protocol actions can fail independently of data reads. |
| Excel | `ExcelWorkbook` supports sheet, table, range, typed and multi-sheet reads and writes. Keep input row sequences alive when writing. `ExcelDefinedName.TryGetRange` allows expressions without a usable range. Keep `ExcelSheetRow.Values`, `ExcelTable.Columns`, `ExcelTableOptions.Columns` and `ExcelWorksheet.Rows` stable during use. Bad ranges, missing sheets and invalid package XML can fail during iteration. |
| Iceberg | `IcebergTable` selects current, named, historical or explicit snapshots. An empty table can have no current `IcebergSnapshot`. A missing explicit selection can fail. `IcebergDataFile` supplies the path, `IcebergFileFormat`, size and row count. Preserve the optional schema ID. Keep `IcebergReadOptions` field-resolution callbacks and projections stable. Unsupported formats, metadata errors and resolver failures propagate. |
| Orc | Use `OrcFile.ReadMetadata` for synchronous input and the async overload for cancellable I/O. `OrcStripe`, `OrcType`, `OrcColumnKind`, `OrcCalendar` and `OrcCompression` describe layout. `OrcColumnStatistics` can omit `OrcRangeStatistics<T>`, `OrcDateStatistics`, `OrcStringStatistics` or `OrcTimestampStatistics`. Missing bounds do not imply zero. `OrcDecimal`, `OrcTimestamp` and `OrcUnion` preserve scale, nanoseconds and branch tags. Check `OrcColumn` shape, `OrcReadOptions` projection and limits, and `OrcWriteOptions` block and stripe sizes. `OrcBatch` exposes columns by index. Invalid offsets, decoding limits and unsupported encodings can fail before or during iteration. |
| Relational | `RelationalDatabase` uses a fresh connection per operation. It disposes connection, command and readers. Configure commands without replacing the connection. Keep parameters stable. Projection callbacks borrow the current record only. Duplicate output names can fail. `RelationalResult<T>` carries result and row ordinals. `RelationalScalar` distinguishes no row, null and a present value. Use `RelationalSession` and savepoints sequentially within the transaction callback. An expired or busy session can reject calls. Keep the `RelationalScan` collection of `RelationalFilter` and `RelationalOrder` descriptors stable. Choose a supported `RelationalComparison`. `RelationalSqlTable` adapts those scans to SQL. |
| MySql, PostgreSql, SqlServer | `MySqlLive`, `PostgreSqlLive` and `SqlServerLive` remain separate public adapters for identifier quoting and catalog conventions. Pass literal schema and table components. Tables, views, columns, triggers, indexes, foreign keys and projected scans follow provider metadata and nullability. No natural row order is promised. A factory must return fresh connections and support concurrent use if shared. Providers control cancellation, errors and AOT support. |
| Sqlite | `SqliteLive` additionally exposes attached schemas, table options, storage, integrity checks and plan inspection. Projected reads borrow the current record. `SqliteLiveMigration` requires independent converted rows. Retain the source and destination throughout. Bad column counts, conversion failures or cancellation may leave earlier nonatomic batches committed. |
| Browser | `IBrowserCheckpointStore` permits a missing image. `IndexedDbCheckpointStore` now rejects blank or null keys before calling bindings. Invalid base64 fails decoding. `BrowserDatabase.OpenAsync` checks cancellation on both sides of the read even when the store ignores it. Saves serialize per handle. A handle with older data gets `BrowserCheckpointConflictException` and can call `ReloadAsync`. Only a store without `IVersionedBrowserCheckpointStore` keeps the last save. Dispose the handle after outstanding work. The host retains the store and generated schema. |
| Http | `HttpObject` and `HttpObjectEntry` identify bounded remote content. Range reads depend on a stable representation. Dispose opened streams and retain the owning `HttpSqlFileAccess` policy until completion. Listing and transfers honor cancellation. Check publication state after ambiguous transfer failure. Do not infer that the remote operation was undone. |
| Paged | `PagedDatabase` owns the file and cache. Keep it open for `PagedSnapshot` finds, scans, counts, table adapters and watches. Append validates shape and order. A missing row is allowed. Corrupt data can fail with `InvalidDataException`. Metrics describe the live cache. An optional `MemoryBudget` is shared with statements and other caches, and the host keeps it. Dispose asynchronously after readers finish. |
| Sync | `SyncChange` carries an identity, logical clock, key and nullable value. Distinguish tombstones from present values. `SyncStore` serializes mutation, validates conflicting identities and exposes export, snapshot, server and pull operations. `CreatePagedServer` returns a `SyncLinkServer`, which transfers a history of any length over TLS streams and WebSockets and does not own the store. Stop pumps before asynchronous disposal. Use the supplied static serialization metadata for persisted changes. |

## Released issues and compatible follow-up

No released signature or behavior was intentionally changed. Public names and
overload shapes stay available even when another spelling would be clearer.
The XML review found places where a summary alone is insufficient.

- The core `DatabaseSnapshot.SetLogDirectory` mutates session configuration
  despite the snapshot name. Document the shared effect. Offer a host-level
  configuration entry point alongside it if needed. Retain the existing call.
- `QueryObservation.Rows` and metadata collections such as `OrcType.Children`
  and `OrcMetadata.Stripes` offer only shallow protection. Document aliasing.
  Add opt-in snapshot factories if isolation is needed. Changing positional
  constructors, collection types or equality would affect existing consumers.
- `IcebergSnapshot.ManifestList` is non-nullable but its released positional
  constructor does not enforce that at runtime. Distinguish parser-validated
  instances in XML and offer a validating factory. Preserve existing construction
  and deconstruction. Do the same for manually constructed file descriptors.
- `DeltaLakeSnapshot.LoadAsync` XML calls resolver resources caller-owned
  although the library disposes the returned streams. Clarify ownership transfer
  and fresh-stream requirements on both load and read. Expand the XML for
  `AvroFile.ReadAsync` and workbook reads with deferred failure and early
  enumerator disposal. Keep direct stream overloads open as before.
- For `RelationalDatabase.QueryAsync`, session queries and provider projections,
  specify the borrowed-record lifetime, unmodified parameter collection,
  case-insensitive duplicate alias failure and provider cancellation limits.
  Document the differing catalog contents of adapter `TablesAsync` methods.
  Preserve their existing results. Qualify AOT guidance by provider and callback.
- Several released methods have a tokenless convenience overload. Adding a
  required parameter or renaming an existing named argument breaks callers.
  Retain those overloads and document the cancellable alternative. Preserve
  exception types and use `SqlDiagnostic.Get` for additional SQL detail.

## Exported type inventory

| Assembly | Type | Member families |
| --- | --- | --- |
| ReactiveDB | ``ReactiveDB.AnalyticsExtensions`` | AggregateBy, ApproxCountDistinctAsync, ApproxQuantileAsync, ApproxTopKAsync, ReservoirQuantileAsync, RowNumberBy, ScanBy |
| ReactiveDB | ``ReactiveDB.ApplicationAggregateExtension`` | .ctor |
| ReactiveDB | ``ReactiveDB.ApplicationAggregateFunction`` | ArgumentTypes, Create, Name, NullHandling, ReturnType, Volatility |
| ReactiveDB | ``ReactiveDB.ApplicationExtensionActivator`` | .ctor, BeginInvoke, EndInvoke, Invoke |
| ReactiveDB | ``ReactiveDB.ApplicationExtensionManifest`` | .ctor, Policy, Register, ResolveActivationOrder, WithPolicy |
| ReactiveDB | ``ReactiveDB.ApplicationExtensionServices`` | .ctor, Aggregates, Resource, Scalars, Tables |
| ReactiveDB | ``ReactiveDB.ApplicationExtension`` | .ctor, ActivationMemoryBytes, Capabilities, ConfigurationKeys, Dependencies, EngineContractVersion, ExperimentalCapability, Exports, MaximumEngineVersion, MinimumEngineVersion, Name, RequiredCapabilities, SecretNames, StorageVersion, Version |
| ReactiveDB | ``ReactiveDB.ApplicationScalarCallback`` | .ctor, BeginInvoke, EndInvoke, Invoke |
| ReactiveDB | ``ReactiveDB.ApplicationScalarExtension`` | .ctor |
| ReactiveDB | ``ReactiveDB.ApplicationScalarFunction`` | ArgumentTypes, Create, Name, NullHandling, ReturnType, Volatility |
| ReactiveDB | ``ReactiveDB.ApplicationTableBinder`` | .ctor, BeginInvoke, EndInvoke, Invoke |
| ReactiveDB | ``ReactiveDB.ApplicationTableBinding`` | .ctor, Columns, EnablePushdown, EstimatedRows |
| ReactiveDB | ``ReactiveDB.ApplicationTableColumn`` | .ctor, Deconstruct, Equals, GetHashCode, Name, ToString, Type, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ApplicationTableExtension`` | .ctor |
| ReactiveDB | ``ReactiveDB.ApplicationTableFilter`` | Column, Operator, Value |
| ReactiveDB | ``ReactiveDB.ApplicationTableFunction`` | .ctor, ArgumentTypes, Columns, EnablePushdown, EstimatedRows, HasDynamicSchema, MaximumBatchSize, Name |
| ReactiveDB | ``ReactiveDB.ApplicationTablePartition`` | .ctor, DisposeAsync, ReadAsync |
| ReactiveDB | ``ReactiveDB.ApplicationTablePartitionedScan`` | .ctor, DisposeAsync, OpenPartitionAsync, PartitionCount |
| ReactiveDB | ``ReactiveDB.ApplicationTablePartitions`` | CreateReader |
| ReactiveDB | ``ReactiveDB.ApplicationTableReader`` | .ctor, BeginInvoke, EndInvoke, Invoke |
| ReactiveDB | ``ReactiveDB.ApplicationTableScan`` | Arguments, EstimatedRows, Filters, Limit, Projection |
| ReactiveDB | ``ReactiveDB.ArrowDayTimeInterval`` | .ctor, Days, Deconstruct, Equals, GetHashCode, Milliseconds, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ArrowDecimalType`` | .ctor, BitWidth, Equals, GetHashCode, Precision, Scale, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ArrowDecimalValue`` | .ctor, Coefficient, Deconstruct, Equals, FromDecimal, GetHashCode, Scale, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ArrowDictionaryEncoding`` | .ctor, Columns, Compression, MaxEntriesPerColumn |
| ReactiveDB | ``ReactiveDB.ArrowExportBatch`` | Dispose, Memory, Retain, RowCount |
| ReactiveDB | ``ReactiveDB.ArrowIngestionExtensions`` | InsertArrowFileAsync, InsertArrowStreamAsync |
| ReactiveDB | ``ReactiveDB.ArrowIpcCompression`` | Lz4, None, Zstandard |
| ReactiveDB | ``ReactiveDB.ArrowIpc`` | BorrowBatch, ExportBatchesAsync, ReadBatchesAsync, ReadFileAsync, ReadFileBatchesAsync, ReadStreamAsync, WriteDictionaryFileAsync, WriteDictionaryStreamAsync, WriteFileAsync, WriteLz4FileAsync, WriteLz4StreamAsync, WriteNestedFileAsync, WriteNestedStreamAsync, WriteStreamAsync, WriteZstdFileAsync, WriteZstdStreamAsync |
| ReactiveDB | ``ReactiveDB.ArrowManagedBatch`` | ColumnCount, GetDecimalType, GetName, GetValue, IsBorrowed, Length, Slice, ToOwned |
| ReactiveDB | ``ReactiveDB.ArrowMonthDayNanosecondInterval`` | .ctor, Days, Deconstruct, Equals, GetHashCode, Months, Nanoseconds, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ArrowNestedType`` | BinaryView, Decimal, DenseUnion, Dictionary, FixedSizeList, LargeList, LargeListView, List, ListView, Map, RunEndEncoded, Scalar, SparseUnion, Struct, Utf8View |
| ReactiveDB | ``ReactiveDB.ArrowReadLimits`` | .ctor, MaxBytes, MaxCells, MaxDecodedBytes, MaxRows |
| ReactiveDB | ``ReactiveDB.ArrowUnionValue`` | .ctor, Deconstruct, Equals, GetHashCode, ToString, TypeId, Value, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ArrowYearMonthInterval`` | .ctor, Deconstruct, Equals, GetHashCode, Months, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.AsOfMatch`` | After, AtOrAfter, AtOrBefore, Before |
| ReactiveDB | ``ReactiveDB.BatchedBetweenExtensions`` | WhereBetween |
| ReactiveDB | ``ReactiveDB.BitString`` | ByteCount, CompareTo, CountOnes, Equals, FromBytes, GetHashCode, IndexOf, Item, Length, PadLeft, Parse, SetBit, ToByteArray, ToString, op_Equality, op_GreaterThan, op_GreaterThanOrEqual, op_Inequality, op_LessThan, op_LessThanOrEqual |
| ReactiveDB | ``ReactiveDB.BlobReadQueryExtensions`` | QueryBlobReadAsync |
| ReactiveDB | ``ReactiveDB.Blob`` | Bytes, Equals, GetHashCode, ToString |
| ReactiveDB | ``ReactiveDB.BoundSqlParameters`` | ExecuteAsync, Query |
| ReactiveDB | ``ReactiveDB.CompressedQueryExtensions`` | QueryCsvAutoAsync, QueryJsonAutoAsync |
| ReactiveDB | ``ReactiveDB.CsvDictionaries`` | ReadAsync, WriteAsync |
| ReactiveDB | ``ReactiveDB.CsvOptions`` | .ctor, Default, Delimiter, Escape, ForceQuote, NewLine, NullString, Quote |
| ReactiveDB | ``ReactiveDB.CsvQueryExtensions`` | QueryCsvAsync, QueryCsvAutoAsync, QueryCsvWithRejectsAsync |
| ReactiveDB | ``ReactiveDB.CsvRejectReason`` | Conversion, TooFewFields, TooManyFields |
| ReactiveDB | ``ReactiveDB.CsvReject`` | .ctor, Deconstruct, Equals, FieldNumber, GetHashCode, Reason, RecordNumber, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.Csv`` | ReadAsync, WriteAsync, WriteValuesAsync |
| ReactiveDB | ``ReactiveDB.CsvSniffExtensions`` | SniffCsvAsync |
| ReactiveDB | ``ReactiveDB.CsvSniffResult`` | .ctor, Columns, Deconstruct, Delimiter, Equals, Escape, GetHashCode, Header, Quote, ReaderInvocation, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.DatabaseBackup`` | WriteAsync, WriteToStreamAsync |
| ReactiveDB | ``ReactiveDB.DatabaseCheckpointPages`` | ReadAsync |
| ReactiveDB | ``ReactiveDB.DatabaseConnectionPool`` | .ctor, DisposeAsync, RentAsync |
| ReactiveDB | ``ReactiveDB.DatabaseConnection`` | .ctor, AttachAsync, AttachedDatabases, DetachAsync, DisposeAsync, ExecuteReturningAsync, ExecuteScriptAsync, ExecuteSqlAsync, InTransaction, QuerySql, RegisterLiveDatabaseAsync |
| ReactiveDB | ``ReactiveDB.DatabaseEncryptionStatus`` | .ctor, Deconstruct, EnvelopeRevision, Equals, Generation, GetHashCode, KeyId, RotationPending, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.DatabaseFileOptions`` | .ctor, Extensions, KeyProvider |
| ReactiveDB | ``ReactiveDB.DatabaseFile`` | CheckpointAsync, CheckpointFormat3Async, CheckpointPagedAsync, Current, DisposeAsync, EncryptionStatus, ExecuteReturningAsync, ExecuteSqlAsync, FileExtension, FileTransferRoot, MemoryBudget, OpenAsync, OpenSqlSession, PendingJournal, RemoteFiles, RotateDataKeyAsync, RotateWrappingKeyAsync, WatchAsync, WriteAsync, WriteWithRetryAsync |
| ReactiveDB | ``ReactiveDB.DatabaseIntegrity`` | CheckAsync |
| ReactiveDB | ``ReactiveDB.DatabaseJournalStatus`` | .ctor, Bytes, Deconstruct, Equals, GetHashCode, Segments, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.DatabaseKeyException`` | .ctor |
| ReactiveDB | ``ReactiveDB.DatabaseKeyRing`` | .ctor, CopyKeyAsync, CurrentKeyId, Dispose, KeySize, Remove, Rotate |
| ReactiveDB | ``ReactiveDB.DatabaseLinkClient`` | ConnectAsync, ConnectReactiveAsync, ConnectWebSocketAsync, DisposeAsync, ExecuteAsync, ObserveQuery, WatchQueryAsync |
| ReactiveDB | ``ReactiveDB.DatabaseLinkConnectionState`` | Connected, Connecting, Disconnected, Disposed, Faulted, Reconnecting |
| ReactiveDB | ``ReactiveDB.DatabaseLinkServer`` | .ctor, ServeAsync, ServeReactiveAsync, ServeReactiveWebSocketAsync, ServeWebSocketAsync, ValidateWebSocketOrigin |
| ReactiveDB | ``ReactiveDB.DatabaseLinkSubscriptionManager`` | .ctor, WatchAsync |
| ReactiveDB | ``ReactiveDB.DatabaseLinkTls`` | AcceptAsync, ConnectAsync |
| ReactiveDB | ``ReactiveDB.DatabaseLinkUpdate`` | .ctor, Rows, Version |
| ReactiveDB | ``ReactiveDB.DatabaseRestore`` | RestoreAsync |
| ReactiveDB | ``ReactiveDB.DatabaseSchema`` | .ctor, Register, RegisterCodec |
| ReactiveDB | ``ReactiveDB.DatabaseSnapshot`` | Names, Open, QuerySql, ReadExtensionObject, SequenceNames, SetLogDirectory, Version |
| ReactiveDB | ``ReactiveDB.DatabaseSqlSession`` | ExecuteReturningAsync, ExecuteSqlAsync, LocalOwner, Principal, QuerySql, WatchQueryAsync |
| ReactiveDB | ``ReactiveDB.DatabaseTransaction`` | Basis, Create, CurrentValue, Drop, DropExtensionObject, ExecuteReturningAsync, ExecuteSqlAsync, NextValue, Open, QuerySql, ReadExtensionObject, WriteExtensionObject |
| ReactiveDB | ``ReactiveDB.DatabaseWriteAttempt`` | .ctor, AttemptId, BaseVersion, DatabaseId, Deconstruct, Equals, GetHashCode, Number, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.DatabaseWriteConflictException`` | .ctor, Attempt, LatestVersion |
| ReactiveDB | ``ReactiveDB.DatabaseWriteRetryOptions`` | .ctor, Delay, MaximumAttempts, Timeout |
| ReactiveDB | ``ReactiveDB.Database`` | .ctor, Create, Current, ExecuteReturningAsync, ExecuteSqlAsync, FileTransferRoot, FromCheckpointAsync, MemoryBudget, OpenSqlSession, ReleaseExtensionsAsync, RemoteFiles, WatchAsync, WriteAsync, WriteWithRetryAsync |
| ReactiveDB | ``ReactiveDB.ExactDecimal`` | .ctor, Coefficient, Equals, FromDecimal, GetHashCode, MaximumPrecision, Parse, Precision, Scale, ToDecimal, ToString, TryParse, op_Equality, op_Explicit, op_Inequality |
| ReactiveDB | ``ReactiveDB.ExtensionActivationContext`` | BeginWork, Catalog, Configuration, Endpoints, ExtensionName, Files, ReadObject, ReserveMemory, Secrets |
| ReactiveDB | ``ReactiveDB.ExtensionCodecUnavailableException`` | .ctor, CodecName, RegisteredVersion, StoredVersion |
| ReactiveDB | ``ReactiveDB.ExtensionCodec`1`` | .ctor, CreateValue, Decode, Encode, Format, Ordering, Parse |
| ReactiveDB | ``ReactiveDB.ExtensionCodec`` | Name, Version |
| ReactiveDB | ``ReactiveDB.ExtensionEndpointAccess`` | Authorize, AuthorizeRedirect |
| ReactiveDB | ``ReactiveDB.ExtensionErrorCode`` | ActivationFailed, CapabilityDenied, EndpointDenied, ExecutionFailed, ExperimentalDisabled, ExportMismatch, NotBundled, NotLoaded, PathDenied, ResourceLimit, SecretDenied, SketchIncompatible, StorageVersionUnsupported, Unspecified |
| ReactiveDB | ``ReactiveDB.ExtensionException`` | .ctor, Code, DiagnosticCode, ExtensionName, Phase |
| ReactiveDB | ``ReactiveDB.ExtensionFileAccess`` | OpenRead, OpenWrite, Resolve |
| ReactiveDB | ``ReactiveDB.ExtensionHostPolicy`` | .ctor, AllowExperimental, AllowFileWrites, EndpointPatterns, FileRoots, Secrets |
| ReactiveDB | ``ReactiveDB.ExtensionObject`` | ExtensionName, MaximumPayloadBytes, ObjectName, Payload, Version |
| ReactiveDB | ``ReactiveDB.ExtensionPhase`` | Activation, Binding, Execution, Storage |
| ReactiveDB | ``ReactiveDB.ExtensionSecretAccess`` | GetAsync |
| ReactiveDB | ``ReactiveDB.ExtensionSecretResolver`` | .ctor, BeginInvoke, EndInvoke, Invoke |
| ReactiveDB | ``ReactiveDB.ExtensionSketchDescriptor`` | .ctor, Confidence, ErrorBound, HashSeed, Name, Version |
| ReactiveDB | ``ReactiveDB.ExtensionSketch`1`` | .ctor, Combine, Decode, Descriptor, Encode, Merge, Read, Write |
| ReactiveDB | ``ReactiveDB.ExtensionValue`` | CodecName, Equals, GetHashCode, ToString, Value, Version |
| ReactiveDB | ``ReactiveDB.ExternalResourceHandle`` | Generation, OperationId, Owner, Type |
| ReactiveDB | ``ReactiveDB.ExternalResourceRegistry`` | .ctor, CreateExternalResource, DeregisterExternalResource, DestroyExternalResource, GetPendingCleanup, RegisterExternalResource, RegisterExternalResourceType |
| ReactiveDB | ``ReactiveDB.FileDiagnostic`` | .ctor, ByteOffset, Code, Deconstruct, Equals, Excerpt, File, GetHashCode, Location, PhysicalLine, RecordNumber, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.FileQueryExtensions`` | GetFileDiagnostics, QueryFilesSqlAsync |
| ReactiveDB | ``ReactiveDB.FileQueryOptions`` | .ctor, CsvRejected, MaxBufferedCharacters, MaxRecordCharacters, MaxWholeFileBytes, ParquetScan, Readers, Rejected, RemoteFiles |
| ReactiveDB | ``ReactiveDB.GroupingExtensions`` | AggregateBySets |
| ReactiveDB | ``ReactiveDB.IDatabaseKeyProvider`` | CopyKeyAsync, CurrentKeyId |
| ReactiveDB | ``ReactiveDB.ISqlExecutor`` | ExecuteSqlAsync |
| ReactiveDB | ``ReactiveDB.ISqlRemoteFileAccess`` | MaxPublicationBytes, OpenAsync, PublishAsync |
| ReactiveDB | ``ReactiveDB.ISqlRemoteFile`` | OpenRead |
| ReactiveDB | ``ReactiveDB.ISqlReturningExecutor`` | ExecuteReturningAsync |
| ReactiveDB | ``ReactiveDB.IngestionProgress`` | .ctor, ChunkNumber, Count, Deconstruct, Equals, GetHashCode, ToString, Total, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.IntegerBatchReductionExtensions`` | ReduceIntegersAsync |
| ReactiveDB | ``ReactiveDB.IntegerBatchReduction`` | .ctor, Count, Deconstruct, Equals, GetHashCode, Maximum, Minimum, Sum, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.IntegerBatch`` | .ctor, Count, Equals, GetHashCode, Selection, ToString, Validity, Values, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.IntegerJoinExtensions`` | JoinIntegersAsync |
| ReactiveDB | ``ReactiveDB.IntegerJoinKind`` | Anti, Full, Inner, Left, Right, Semi |
| ReactiveDB | ``ReactiveDB.IntegerJoinMatch`` | .ctor, Deconstruct, Equals, GetHashCode, LeftRow, RightRow, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.IntegerMoments`` | Count, Equals, GetHashCode, Mean, Merge, PopulationStandardDeviation, PopulationVariance, SampleStandardDeviation, SampleVariance, Sum, SumSquares, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.IntegerRegression`` | Correlation, Count, Equals, GetHashCode, Intercept, Merge, PopulationCovariance, RSquared, SampleCovariance, Slope, SumProducts, ToString, X, Y, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.IntegerSetBatchExtensions`` | DistinctBatchesAsync, DistinctByBatchesAsync, SetBatchesAsync |
| ReactiveDB | ``ReactiveDB.IntegerSetBatch`` | .ctor, ColumnCount, Count, Item |
| ReactiveDB | ``ReactiveDB.IntegerSetExtensions`` | DistinctBatchesAsync, SetBatchesAsync |
| ReactiveDB | ``ReactiveDB.IntegerSetOperation`` | Except, ExceptAll, Intersect, IntersectAll, Union, UnionAll |
| ReactiveDB | ``ReactiveDB.IntegerStatisticsExtensions`` | MeasureIntegers, MeasureIntegersAsync, RegressIntegers, RegressIntegersAsync |
| ReactiveDB | ``ReactiveDB.IntegerWindowExtensions`` | WindowsAsync, WriteWindows |
| ReactiveDB | ``ReactiveDB.IntegerWindow`` | .ctor, Average, Count, Deconstruct, Equals, GetHashCode, Maximum, Minimum, RowCount, Sum, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.Interval`` | .ctor, CompareTo, Days, Deconstruct, Equals, GetHashCode, Microseconds, Months, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.IoTIngestion`2`` | .ctor, DisposeAsync, InsertAsync |
| ReactiveDB | ``ReactiveDB.JoinExtensions`` | AntiJoin, InnerHashJoin, OuterHashJoin, SemiJoin |
| ReactiveDB | ``ReactiveDB.JsonAutoQueryExtensions`` | QueryJsonAutoAsync |
| ReactiveDB | ``ReactiveDB.JsonLinesQueryExtensions`` | QueryJsonLinesAsync, QueryJsonObjectsAsync |
| ReactiveDB | ``ReactiveDB.JsonLines`` | ReadAsync, WriteAsync |
| ReactiveDB | ``ReactiveDB.LateralJoinExtensions`` | LateralJoin |
| ReactiveDB | ``ReactiveDB.LocalTableCacheExtensions`` | WithLocalCache |
| ReactiveDB | ``ReactiveDB.LocalTableCache`2`` | Clear, ReadAllAsync, ReadAsync |
| ReactiveDB | ``ReactiveDB.MemoryBudget`` | .ctor, PeakBytes, StatementBytes, TotalBytes, UsedBytes, WaitingStatements |
| ReactiveDB | ``ReactiveDB.MultisetExtensions`` | ExceptAll, IntersectAll |
| ReactiveDB | ``ReactiveDB.NanosecondTimestamp`` | .ctor, Deconstruct, Equals, FromDateTimeOffset, FromEpochMicroseconds, FromJulianDay, FromLocalDateTime, GetHashCode, IsAdjustedToUtc, NanosecondsSinceUnixEpoch, ToEpochMicroseconds, ToJulianDay, ToString, TryGetDateTimeOffset, TryGetLocalDateTime, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.NullableIntegerBatchReductionExtensions`` | ReduceIntegersAsync |
| ReactiveDB | ``ReactiveDB.OffsetExtensions`` | Lag, Lead |
| ReactiveDB | ``ReactiveDB.OrderedJoinExtensions`` | AsOfJoin, PositionalJoin |
| ReactiveDB | ``ReactiveDB.ParquetBloomFilter`` | .ctor, Add, FromBytes, MightContain, ToBytes |
| ReactiveDB | ``ReactiveDB.ParquetBloomQueryExtensions`` | QueryBloomProbeAsync |
| ReactiveDB | ``ReactiveDB.ParquetColumnMetadata`` | .ctor, Codec, ColumnId, CompressedSize, DataPageOffset, Deconstruct, DictionaryPageOffset, Encodings, Equals, GetHashCode, Maximum, MaximumValue, Minimum, MinimumValue, NumValues, Path, RowGroupIndex, Statistics, ToString, UncompressedSize, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ParquetColumnStatistics`` | DistinctCount, IsMaxValueExact, IsMinValueExact, LegacyMax, LegacyMin, MaxValue, MinValue, NullCount |
| ReactiveDB | ``ReactiveDB.ParquetCompression`` | Brotli, Gzip, Lz4Raw, Snappy, Uncompressed, Zstandard |
| ReactiveDB | ``ReactiveDB.ParquetEncryptionAlgorithm`` | AesGcmCtrV1, AesGcmV1 |
| ReactiveDB | ``ReactiveDB.ParquetEncryptionExtensions`` | RegisterParquetEncryption |
| ReactiveDB | ``ReactiveDB.ParquetEncryptionReadOptions`` | .ctor, AadPrefix, ExpectedFileSha256, KeyResolver |
| ReactiveDB | ``ReactiveDB.ParquetEncryptionWriteOptions`` | .ctor, AadPrefix, Algorithm, ColumnKeyMetadata, EncryptFooter, FooterKeyMetadata, KeyResolver, StoreAadPrefix |
| ReactiveDB | ``ReactiveDB.ParquetExportExtensions`` | ExportParquetAsync |
| ReactiveDB | ``ReactiveDB.ParquetField`` | AsRequired, Decimal, FieldId, IsRequired, List, Map, Name, Scalar, Struct, Time, Timestamp, WithFieldId |
| ReactiveDB | ``ReactiveDB.ParquetFileMetadata`` | .ctor, ColumnCount, CreatedBy, Deconstruct, Equals, GetHashCode, RowCount, RowGroupCount, ToString, Version, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ParquetIngestionExtensions`` | InsertParquetAsync, InsertParquetByFieldIdAsync |
| ReactiveDB | ``ReactiveDB.ParquetKeyResolver`` | .ctor, BeginInvoke, EndInvoke, Invoke |
| ReactiveDB | ``ReactiveDB.ParquetKeyValueMetadataQueryExtensions`` | QueryKeyValueMetadataAsync |
| ReactiveDB | ``ReactiveDB.ParquetQueryExtensions`` | QueryParquetAsync |
| ReactiveDB | ``ReactiveDB.ParquetReadLimits`` | .ctor, MaxDecodedBytes, MaxFileBytes, MaxRows, MaxValues, ReadUnknownLogicalTypesAsPhysical |
| ReactiveDB | ``ReactiveDB.ParquetScanOptions`` | .ctor, EnableBloomFilterPruning, EnablePageIndexPruning, EnableRowGroupPruning, FileRowNumber, PagesSkipped, ReadUnknownLogicalTypesAsPhysical, RowGroupVisited |
| ReactiveDB | ``ReactiveDB.ParquetSchemaQueryExtensions`` | QuerySchemaAsync |
| ReactiveDB | ``ReactiveDB.ParquetSchemaRow`` | .ctor, ChildCount, ConvertedType, Deconstruct, Depth, Equals, FieldId, GetHashCode, LogicalType, Name, Path, PhysicalType, Precision, Repetition, Scale, ToString, TypeLength, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ParquetTimeUnit`` | Microseconds, Milliseconds, Nanoseconds |
| ReactiveDB | ``ReactiveDB.ParquetWriteOptions`` | .ctor, BloomFilterBytes, Compression, CompressionLevel, DictionaryEncoding, Encryption, KeyValueMetadata, PageSize, PageVersion, RowGroupSize, WritePageChecksums |
| ReactiveDB | ``ReactiveDB.Parquet`` | ExportAsync, ProbeBloomFiltersAsync, QueryKeyValueMetadataAsync, QueryParquetAsync, QuerySchemaAsync, ReadAsync, ReadBloomFiltersAsync, ReadByFieldIdAsync, ReadColumnMetadataAsync, ReadEncryptedAsync, ReadFileMetadataAsync, ReadKeyValueMetadataAsync, ReadSchemaAsync, WriteAsync, WriteFieldsAsync |
| ReactiveDB | ``ReactiveDB.PivotExtensions`` | Pivot |
| ReactiveDB | ``ReactiveDB.PooledDatabaseConnection`` | AttachedDatabases, DisposeAsync, ExecuteReturningAsync, ExecuteSqlAsync, InTransaction, Principal, QuerySql, RegisterLiveDatabaseAsync, RegisterParquetEncryption, WatchQueryAsync |
| ReactiveDB | ``ReactiveDB.QueryCompression`` | Brotli, GZip, ZLib, Zstandard |
| ReactiveDB | ``ReactiveDB.QueryObservation`` | .ctor, Deconstruct, Equals, GetHashCode, Rows, ToString, Version, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.ReactiveStreamsExtensions`` | ExecuteReturningSignal, ExecuteSqlSignal, ForEachSignal, InsertInto, ObserveQuery, ToSignal |
| ReactiveDB | ``ReactiveDB.ReconnectingDatabaseLink`` | .ctor, ConnectionState, DisposeAsync, ExecuteAsync, ObserveQuery, WatchQueryAsync |
| ReactiveDB | ``ReactiveDB.RestrictedSqlSession`` | .ctor, Grant, QuerySql, RegisterSource, Revoke |
| ReactiveDB | ``ReactiveDB.ScalarNullHandling`` | CalledOnNull, Strict |
| ReactiveDB | ``ReactiveDB.ScalarVolatility`` | Immutable, Stable, Volatile |
| ReactiveDB | ``ReactiveDB.SpatialEnvelopeIndex`1`` | .ctor, Count, Search |
| ReactiveDB | ``ReactiveDB.SpatialEnvelope`` | .ctor, Equals, GetHashCode, Intersects, MaxX, MaxY, MinX, MinY, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqlBatchExtensions`` | ExecuteBatchAsync |
| ReactiveDB | ``ReactiveDB.SqlDiagnosticCategory`` | Binding, Cancellation, Catalog, Constraint, Conversion, Execution, Lexical, ResourceLimit, Syntax |
| ReactiveDB | ``ReactiveDB.SqlDiagnostic`` | .ctor, Category, Code, Column, Deconstruct, Equals, Get, GetHashCode, Hint, Length, Line, Message, Start, StatementOrdinal, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqlEnumDomain`` | .ctor, Catalog, CreateValue, Labels, Name, Range, Schema |
| ReactiveDB | ``ReactiveDB.SqlEnumValue`` | Code, Domain, Label, ToString |
| ReactiveDB | ``ReactiveDB.SqlExtensions`` | QuerySql |
| ReactiveDB | ``ReactiveDB.SqlFileReaderContext`` | Open, OpenTableResource, Path, Resolve |
| ReactiveDB | ``ReactiveDB.SqlFileReader`` | .ctor, BeginInvoke, EndInvoke, Invoke |
| ReactiveDB | ``ReactiveDB.SqlFileTable`` | .ctor, Deconstruct, Equals, GetHashCode, Names, Rows, ToString, Types, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqlLiveDatabase`` | .ctor |
| ReactiveDB | ``ReactiveDB.SqlLogicalType`` | ArrayLength, BaseName, Children, Equals, FieldNames, GetHashCode, Name, Parse, Precision, Scale, TemporalUnit, ToString |
| ReactiveDB | ``ReactiveDB.SqlManagedRecords`` | Create |
| ReactiveDB | ``ReactiveDB.SqlParameterTemplate`` | Bind, BindNamed |
| ReactiveDB | ``ReactiveDB.SqlParameters`` | Prepare |
| ReactiveDB | ``ReactiveDB.SqlScriptResult`` | .ctor, Deconstruct, Equals, GetHashCode, Rows, StatementOrdinal, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqlShellEnvironment`` | Enable, IsAllowed |
| ReactiveDB | ``ReactiveDB.SqlWriteQueue`` | .ctor, DisposeAsync, ExecuteSqlAsync |
| ReactiveDB | ``ReactiveDB.SqliteAffinity`` | Any, Blob, Integer, Numeric, Real, Text |
| ReactiveDB | ``ReactiveDB.SqliteColumnInfo`` | .ctor, Affinity, DeclaredType, Deconstruct, DefaultSql, Equals, GeneratedSql, GetHashCode, IsNotNull, IsRowIdAlias, IsStored, IsVirtual, Name, Ordinal, PrimaryKeyOrdinal, StorageOrdinal, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqliteIndexImportMode`` | RequireAll, Supported |
| ReactiveDB | ``ReactiveDB.SqliteIndexMigration`` | .ctor, CanRebuild, Deconstruct, Equals, GetHashCode, Index, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqliteMigrationOptions`` | .ctor, Append, Atomic, BatchRows, Equals, ExpectedColumns, ExpectedRows, GetHashCode, ToString, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqliteMigrationResult`` | .ctor, Atomic, Batches, Deconstruct, Equals, GetHashCode, Rows, ToString, Version, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqliteMigration`` | ImportAsync, ImportNamedAsync, ImportQueryAsync, ImportTablesAsync, ImportWithoutRowIdAsync, InspectIndexesAsync |
| ReactiveDB | ``ReactiveDB.SqliteRow`` | .ctor, Deconstruct, Equals, GetHashCode, RowId, ToString, Values, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqliteSchemaEntry`` | .ctor, Deconstruct, Equals, GetHashCode, Name, RootPage, Sql, TableName, ToString, Type, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.SqliteSnapshot`` | DescribeTableAsync, DisposeAsync, OpenAsync, OpenWalAsync, PageCount, PageSize, QuerySqliteAsync, ReadIndexAsync, ReadIndexRangeAsync, ReadNamedIndexRangeAsync, ReadNamedRowAsync, ReadNamedRowRangeAsync, ReadNamedRowsAsync, ReadNamedWithoutRowIdRangeAsync, ReadRowAsync, ReadRowRangeAsync, ReadSchemaAsync, ReadTableAsync, ReadWithoutRowIdAsync, ReadWithoutRowIdRangeAsync, RegisterCollation, RegisterFunction, SeekIndexAsync, SeekNamedIndexAsync, SeekNamedWithoutRowIdAsync, SeekWithoutRowIdAsync |
| ReactiveDB | ``ReactiveDB.SqliteTableInfo`` | Columns, Name, Strict, WithoutRowId |
| ReactiveDB | ``ReactiveDB.TableDefinition`2`` | .ctor, Name, WithColumn, WithKeyColumn, WithRowFactory |
| ReactiveDB | ``ReactiveDB.TableIngestionExtensions`` | IngestAsync |
| ReactiveDB | ``ReactiveDB.TableStorage`` | LoadAsync, SaveAsync |
| ReactiveDB | ``ReactiveDB.Table`2+Snapshot`` | Rows, Version |
| ReactiveDB | ``ReactiveDB.Table`2`` | .ctor, Current, DeleteAsync, InsertAsync, InsertFromAsync, ReadAsync, UpdateAsync, UpsertAsync, Version, WatchAsync |
| ReactiveDB | ``ReactiveDB.TimeWithOffset`` | .ctor, CompareTo, ComparisonKey, ComparisonKeyVersion, Equals, GetHashCode, LocalMicroseconds, OffsetSeconds, Parse, ToString, TryParse, op_Equality, op_Inequality |
| ReactiveDB | ``ReactiveDB.UnnestExtensions`` | Unnest |
| ReactiveDB | ``ReactiveDB.UnpivotExtensions`` | Unpivot |
| ReactiveDB | ``ReactiveDB.Variant`` | Create, Equals, GetHashCode, ToString, Type, Value |
| ReactiveDB.Avro | ``ReactiveDB.AvroBlock`` | .ctor, Deconstruct, Equals, FirstRecord, GetHashCode, Offset, PayloadLength, PayloadOffset, RecordCount, ToString, op_Equality, op_Inequality |
| ReactiveDB.Avro | ``ReactiveDB.AvroCodec`` | Deflate, None, Snappy, Zstandard |
| ReactiveDB.Avro | ``ReactiveDB.AvroDecimal`` | .ctor, Deconstruct, Equals, GetHashCode, Scale, ToString, UnscaledValue, op_Equality, op_Inequality |
| ReactiveDB.Avro | ``ReactiveDB.AvroDuration`` | .ctor, Days, Deconstruct, Equals, GetHashCode, Milliseconds, Months, ToString, op_Equality, op_Inequality |
| ReactiveDB.Avro | ``ReactiveDB.AvroFileIndex`` | Blocks, Codec, Length, RecordCount, WriterSchema |
| ReactiveDB.Avro | ``ReactiveDB.AvroFile`` | CreateSqlReader, ReadAsync, ReadBlockAsync, ReadBlockLogicalAsync, ReadColumnsAsync, ReadColumnsLogicalAsync, ReadIndexAsync, ReadLogicalAsync, ReadRangeAsync, ReadRangeColumnsAsync, ReadRangeColumnsLogicalAsync, ReadRangeLogicalAsync, ReadResolvedAsync, ReadResolvedLogicalAsync, WriteAsync, WriteLogicalAsync |
| ReactiveDB.Avro | ``ReactiveDB.AvroNanoseconds`` | .ctor, Deconstruct, Equals, GetHashCode, ToString, Value, op_Equality, op_Inequality |
| ReactiveDB.Avro | ``ReactiveDB.AvroUnion`` | .ctor, BranchIndex, Deconstruct, Equals, GetHashCode, ToString, Value, op_Equality, op_Inequality |
| ReactiveDB.Browser | ``ReactiveDB.Browser.BrowserCheckpointConflictException`` | .ctor |
| ReactiveDB.Browser | ``ReactiveDB.Browser.BrowserCheckpoint`` | .ctor, Image, Revision |
| ReactiveDB.Browser | ``ReactiveDB.Browser.BrowserDatabase`` | Database, Dispose, ExportAsync, OpenAsync, ReloadAsync, SaveAsync |
| ReactiveDB.Browser | ``ReactiveDB.Browser.IBrowserCheckpointStore`` | ReadAsync, WriteAsync |
| ReactiveDB.Browser | ``ReactiveDB.Browser.IVersionedBrowserCheckpointStore`` | ReadVersionedAsync, WriteVersionedAsync |
| ReactiveDB.Browser | ``ReactiveDB.Browser.IndexedDbCheckpointStore`` | .ctor, ReadAsync, ReadVersionedAsync, WriteAsync, WriteVersionedAsync |
| ReactiveDB.DeltaLake | ``ReactiveDB.DeltaLakeAction`` | DataChange, Name, Ordinal, Path, Value, Version |
| ReactiveDB.DeltaLake | ``ReactiveDB.DeltaLakeCommit`` | ActionCount, AddedFiles, ChangeFiles, EngineInfo, InCommitTimestamp, Info, IsBlindAppend, IsolationLevel, Operation, OperationMetrics, OperationParameters, ReadVersion, RemovedFiles, Timestamp, UserId, UserMetadata, UserName, Version |
| ReactiveDB.DeltaLake | ``ReactiveDB.DeltaLakeHistory`` | DefaultMaximumLineBytes, ReadActionsAsync, ReadAsync |
| ReactiveDB.DeltaLake | ``ReactiveDB.DeltaLakeSnapshot`` | ActiveFiles, CreateSqlReader, GetPartitionValues, LoadAsync, ReadAsync, ReadPartitionsAsync, Version |
| ReactiveDB.Excel | ``ReactiveDB.ExcelDefinedName`` | .ctor, Deconstruct, Equals, Expression, GetHashCode, IsHidden, Name, ReadRangeAsync, Scope, ToString, TryGetRange, op_Equality, op_Inequality |
| ReactiveDB.Excel | ``ReactiveDB.ExcelSheetRow`` | .ctor, Deconstruct, Equals, GetHashCode, SheetName, ToString, Values, op_Equality, op_Inequality |
| ReactiveDB.Excel | ``ReactiveDB.ExcelTableOptions`` | .ctor, Columns, Deconstruct, Equals, GetHashCode, Name, ToString, op_Equality, op_Inequality |
| ReactiveDB.Excel | ``ReactiveDB.ExcelTable`` | .ctor, Columns, Deconstruct, Equals, GetHashCode, HeaderRowCount, Name, Reference, SheetName, ToString, TotalsRowCount, op_Equality, op_Inequality |
| ReactiveDB.Excel | ``ReactiveDB.ExcelWorkbook`` | CreateSqlReader, ReadAllAsync, ReadAllTypedAsync, ReadAsync, ReadDefinedNamesAsync, ReadRangeAsync, ReadRangeTypedAsync, ReadSheetNamesAsync, ReadTableAsync, ReadTableTypedAsync, ReadTablesAsync, ReadTypedAsync, WriteAsync, WriteSheetsAsync, WriteSheetsTypedAsync, WriteTypedAsync |
| ReactiveDB.Excel | ``ReactiveDB.ExcelWorksheet`` | .ctor, Deconstruct, Equals, GetHashCode, Name, Rows, Table, ToString, op_Equality, op_Inequality |
| ReactiveDB.Http | ``ReactiveDB.HttpObjectEntry`` | ETag, Key, Length, OpenAsync |
| ReactiveDB.Http | ``ReactiveDB.HttpObject`` | Length, ListS3Async, OpenAsync, OpenPublishedAsync, OpenRead, PublishAsync, ReadAsync |
| ReactiveDB.Http | ``ReactiveDB.HttpSqlFileAccess`` | .ctor, Dispose, MaxPublicationBytes, OpenAsync, PublishAsync |
| ReactiveDB.Iceberg | ``ReactiveDB.IcebergDataFile`` | .ctor, Deconstruct, Equals, FileSize, Format, GetHashCode, Path, RecordCount, ToString, op_Equality, op_Inequality |
| ReactiveDB.Iceberg | ``ReactiveDB.IcebergFileFormat`` | Avro, Orc, Parquet |
| ReactiveDB.Iceberg | ``ReactiveDB.IcebergReadOptions`` | .ctor, Equals, GetHashCode, IncludeLastUpdatedSequenceNumber, IncludeRowId, ResolveField, ToString, op_Equality, op_Inequality |
| ReactiveDB.Iceberg | ``ReactiveDB.IcebergSnapshot`` | .ctor, Deconstruct, Equals, GetHashCode, ManifestList, SchemaId, SnapshotId, ToString, op_Equality, op_Inequality |
| ReactiveDB.Iceberg | ``ReactiveDB.IcebergTable`` | CreateSqlReader, ReadAsync, ReadDataFilesAsync, ReadReferenceAsync, ReadSnapshotAsync, ReadSnapshotAtAsync |
| ReactiveDB.MySql | ``ReactiveDB.MySqlLive`` | ColumnsAsync, Connect, ForeignKeysAsync, IndexColumnsAsync, IndexesAsync, ReadTableAsync, ScanAsync, SchemasAsync, TablesAsync, TriggersAsync, ViewsAsync |
| ReactiveDB.Orc | ``ReactiveDB.OrcBatch`` | FieldNames, GetColumn, Offset, RowCount |
| ReactiveDB.Orc | ``ReactiveDB.OrcCalendar`` | JulianGregorian, ProlepticGregorian, Unknown |
| ReactiveDB.Orc | ``ReactiveDB.OrcColumnKind`` | Binary, Boolean, Byte, Date, Decimal, Double, Float, Int, List, Long, Map, Short, String, Struct, Timestamp, TimestampInstant, Union |
| ReactiveDB.Orc | ``ReactiveDB.OrcColumnStatistics`` | .ctor, BinarySum, BytesOnDisk, Collection, Date, Decimal, Equals, FloatingPoint, GetHashCode, HasNull, Integer, NumberOfValues, Text, Timestamp, ToString, TrueCount, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcColumn`` | .ctor, Children, Deconstruct, Equals, GetHashCode, Kind, Name, Precision, Scale, ToString, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcCompression`` | Lz4, Lzo, None, Snappy, Zlib, Zstandard |
| ReactiveDB.Orc | ``ReactiveDB.OrcDateStatistics`` | .ctor, Deconstruct, Equals, GetHashCode, Maximum, Minimum, ToString, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcDecimal`` | .ctor, Deconstruct, Equals, GetHashCode, Scale, ToString, UnscaledValue, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcFile`` | CreateSqlReader, ReadAsync, ReadBatchesAsync, ReadMetadata, ReadMetadataAsync, WriteAsync |
| ReactiveDB.Orc | ``ReactiveDB.OrcMetadata`` | .ctor, Calendar, Deconstruct, Equals, GetHashCode, RowCount, RowIndexStride, SoftwareVersion, Statistics, Stripes, ToString, Types, UserMetadata, WriterId, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcRangeStatistics`1`` | .ctor, Deconstruct, Equals, GetHashCode, Maximum, Minimum, Sum, ToString, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcReadOptions`` | .ctor, Columns, Equals, FieldPaths, GetHashCode, Limit, MaximumDecodedStripeBytes, Offset, ToString, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcStringStatistics`` | .ctor, Deconstruct, Equals, GetHashCode, LowerBound, Maximum, Minimum, Sum, ToString, UpperBound, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcStripe`` | .ctor, DataLength, Deconstruct, Equals, FooterLength, GetHashCode, IndexLength, Offset, RowCount, ToString, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcTimestampStatistics`` | .ctor, Deconstruct, Equals, GetHashCode, Maximum, MaximumNanos, MaximumUtc, Minimum, MinimumNanos, MinimumUtc, ToString, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcTimestamp`` | .ctor, Deconstruct, Equals, GetHashCode, IsInstant, Nanoseconds, SecondsSince2015, ToString, WriterTimeZone, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcType`` | .ctor, Attributes, Children, Deconstruct, Equals, FieldNames, GetHashCode, Kind, MaximumLength, Precision, Scale, ToString, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcUnion`` | .ctor, Deconstruct, Equals, GetHashCode, Tag, ToString, Value, op_Equality, op_Inequality |
| ReactiveDB.Orc | ``ReactiveDB.OrcWriteOptions`` | .ctor, BlockSize, Compression, StripeRows |
| ReactiveDB.Paged | ``ReactiveDB.Paged.PagedDatabase`` | AppendAsync, Current, DisposeAsync, Hits, Misses, OpenAsync, ResidentBytes, WatchAsync |
| ReactiveDB.Paged | ``ReactiveDB.Paged.PagedSnapshot`` | AsTable, Columns, Count, CountAtLeastAsync, FindAsync, ScanAsync, Version |
| ReactiveDB.PostgreSql | ``ReactiveDB.PostgreSqlLive`` | ColumnsAsync, Connect, ForeignKeysAsync, IndexColumnsAsync, IndexesAsync, ReadTableAsync, ScanAsync, SchemasAsync, TablesAsync, TriggersAsync, ViewsAsync |
| ReactiveDB.Relational | ``ReactiveDB.RelationalComparison`` | Equal, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual, NotEqual |
| ReactiveDB.Relational | ``ReactiveDB.RelationalDatabase`` | .ctor, ExecuteAsync, ExecuteBatchAsync, ExecuteReturningBatchAsync, ExecuteScalarAsync, ExecuteScalarBatchAsync, ExecuteSqlAsync, QueryAsync, QueryMultipleAsync, QuerySqlAsync, TransactionAsync |
| ReactiveDB.Relational | ``ReactiveDB.RelationalFilter`` | .ctor, Column, Comparison, Deconstruct, Equals, GetHashCode, ToString, Value, op_Equality, op_Inequality |
| ReactiveDB.Relational | ``ReactiveDB.RelationalOrder`` | .ctor, Column, Deconstruct, Descending, Equals, GetHashCode, ToString, op_Equality, op_Inequality |
| ReactiveDB.Relational | ``ReactiveDB.RelationalResult`1`` | .ctor, Deconstruct, Equals, GetHashCode, ResultIndex, RowIndex, ToString, Value, op_Equality, op_Inequality |
| ReactiveDB.Relational | ``ReactiveDB.RelationalScalar`` | Equals, GetHashCode, HasRow, IsNull, ToString, TryGet, Value, op_Equality, op_Inequality |
| ReactiveDB.Relational | ``ReactiveDB.RelationalScan`` | .ctor, After, Before, Columns, Equals, Filters, GetHashCode, Limit, Offset, OrderBy, ToString, op_Equality, op_Inequality |
| ReactiveDB.Relational | ``ReactiveDB.RelationalSession`` | ExecuteAsync, ExecuteBatchAsync, ExecuteReturningBatchAsync, ExecuteScalarAsync, ExecuteScalarBatchAsync, QueryAsync, QueryMultipleAsync, SavepointAsync |
| ReactiveDB.Relational | ``ReactiveDB.RelationalSqlTable`` | Create |
| ReactiveDB.SqlServer | ``ReactiveDB.SqlServerLive`` | ColumnsAsync, Connect, ForeignKeysAsync, IndexColumnsAsync, IndexesAsync, ReadTableAsync, ScanAsync, SchemasAsync, TablesAsync, TriggersAsync, ViewsAsync |
| ReactiveDB.Sqlite | ``ReactiveDB.SqliteLiveMigration`` | ImportAsync, ImportProjectedAsync |
| ReactiveDB.Sqlite | ``ReactiveDB.SqliteLive`` | CheckForeignKeysAsync, ColumnsAsync, Connect, ExplainScanAsync, ForeignKeysAsync, IndexColumnsAsync, IndexesAsync, IntegrityCheckAsync, QuickCheckAsync, ReadTableAsync, ScanAsync, SchemasAsync, StorageAsync, TableOptionsAsync, TablesAsync, TriggersAsync, ViewsAsync |
| ReactiveDB.Sync | ``ReactiveDB.Sync.SyncChange`` | .ctor, Clock, Deconstruct, Deleted, Equals, GetHashCode, Id, Key, Replica, Sequence, ToString, Value, op_Equality, op_Inequality |
| ReactiveDB.Sync | ``ReactiveDB.Sync.SyncLinkServer`` | ServeAsync, ServeWebSocketAsync |
| ReactiveDB.Sync | ``ReactiveDB.Sync.SyncStore`` | ApplyAsync, CreatePagedServer, CreateServer, DisposeAsync, Export, OpenAsync, PullAsync, Replica, SetAsync, Snapshot, SnapshotSql |
