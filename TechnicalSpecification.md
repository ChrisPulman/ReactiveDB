# ReactiveDB technical specification

- **Product** · ReactiveDB embedded analytical database
- **Audience** · Engine implementers, application developers, maintainers and release engineers
- **Reference implementation** · Source revision `4285590`, 17 December 2026
- **Delivery** · Pure managed C# library, `net10.0` and `net11.0`, Native AOT consumers, `*.dbrx` files

ReactiveDB lets an application capture a consistent database, query it as typed rows or SQL, and subscribe to committed results. A writer can change several tables while readers finish queries against earlier versions. The same program can run entirely in memory, recover a database from disk or consume an explicitly supplied external stream. The core engine runs inside the process. A server, runtime compiler and native database library are unnecessary.

This specification describes the product to build. It also identifies behavior already available at the reference revision. Use [the open release blockers](docs/ProductionReadiness.md) for qualification status and [the user guide](README.md) for current examples.

## How to use this specification

- **Baseline** describes observable behavior in the reference source. A snapshot of the implementation can be incomplete or have known limitations. Later commits can implement additional targets.
- **Target** describes required product behavior. Unless labelled otherwise, feature descriptions, syntax, results and acceptance examples are targets. A target is a requirement even when its current implementation is absent.
- **Proposed** identifies a design choice that still needs a decision, such as a public signature, byte layout or limit. Preserve the observable contract if the design changes. Record the decision with its compatibility tests before shipping.
- **Must** is a release condition for the feature in question. **Should** identifies a preferred choice that can change with measured evidence. **May** permits an implementation choice. A bounded implementation must report its supported limits and reject operations beyond them predictably.

When adding a capability, start from its input and output contract. Trace it through binding, execution, cancellation, storage and observation. An implementation is incomplete if it only recognizes syntax or returns the correct value in the happy path. Include the failure cases and interactions in the owning chapter. Apply the security, portability and release gates to every chapter. Where a baseline limitation differs from a target, add acceptance tests for the target and a migration test before changing a shipped contract.

### Navigation

| Chapter | Engineering area |
| --- | --- |
| [01 Public C# API and typed tables](#chapter-01-public-c-api-and-typed-tables) | Application development |
| [02 Reactive execution and subscriptions](#chapter-02-reactive-execution-and-subscriptions) | Reactivity |
| [03 Transactions and concurrency](#chapter-03-transactions-and-concurrency) | State management |
| [04 Durability, storage and recovery](#chapter-04-durability-storage-and-recovery) | State management |
| [05 SQL front end and statement execution](#chapter-05-sql-front-end-and-statement-execution) | SQL language |
| [06 Schemas, catalog objects and DDL](#chapter-06-schemas-catalog-objects-and-ddl) | SQL language |
| [07 Data modification and integrity](#chapter-07-data-modification-and-integrity) | SQL language |
| [08 Query blocks, subqueries and recursion](#chapter-08-query-blocks-subqueries-and-recursion) | Relational execution |
| [09 Joins, sets and reshaping](#chapter-09-joins-sets-and-reshaping) | Relational execution |
| [10 Data types, conversion and comparison](#chapter-10-data-types-conversion-and-comparison) | Type system |
| [11 Numeric, bit, logical and utility functions](#chapter-11-numeric-bit-logical-and-utility-functions) | Function catalog |
| [12 Text, binary, regex and path functions](#chapter-12-text-binary-regex-and-path-functions) | Function catalog |
| [13 Temporal and interval functions](#chapter-13-temporal-and-interval-functions) | Function catalog |
| [14 Nested values, lambdas and JSON](#chapter-14-nested-values-lambdas-and-json) | Function catalog |
| [15 Grouping, aggregates and windows](#chapter-15-grouping-aggregates-and-windows) | Function catalog |
| [16 Planning, execution and performance](#chapter-16-planning-execution-and-performance) | Engine internals |
| [17 Streams, file access and interchange](#chapter-17-streams-file-access-and-interchange) | Interchange |
| [18 Parquet and Arrow interoperability](#chapter-18-parquet-and-arrow-interoperability) | Interchange |
| [19 Extensions, connectors and application integration](#chapter-19-extensions-connectors-and-application-integration) | Integration |
| [20 Introspection, administration and tooling](#chapter-20-introspection-administration-and-tooling) | Operations |
| [21 Security, isolation and resource control](#chapter-21-security-isolation-and-resource-control) | Governance |
| [22 Host integration and deployment profiles](#chapter-22-host-integration-and-deployment-profiles) | Integration |
| [23 Additional function contracts and compatibility cases](#chapter-23-additional-function-contracts-and-compatibility-cases) | Function catalog |
| [24 Build, distribution and release acceptance](#chapter-24-build-distribution-and-release-acceptance) | Qualification |
| [25 Conformance inventory and delivery order](#chapter-25-conformance-inventory-and-delivery-order) | Qualification |

### Implementation changes through `9874018`

The baseline throughout the chapters remains `4285590` for reproducibility. The following additions supersede earlier availability notes for the named operations. They implement parts of the target contracts. The remaining acceptance criteria still apply.

| Chapters | Available behavior at the later revision | Regression case |
| --- | --- | --- |
| 02, 03 | [`ObserveQuery`](docs/query-observation.md) on `Database` and `DatabaseFile` creates a cold signal of `QueryObservation`. Each delivery pairs a snapshot version with an immutable array of immutable row maps. Slow subscribers may skip intermediate versions. | Subscribe twice, delay one subscriber, commit twice and compare each delivered result with its own snapshot. Cancellation stops delivery silently. Invalid SQL reaches the error channel. |
| 03, 05 | [`ExecuteBatchAsync`](docs/sql-batch.md) stages DDL and DML together and returns the total affected count. Optional transaction framing requires a matching final commit or rollback. | Place a semicolon inside a quoted value and fail the last command. No staged table may survive. An explicit rollback returns zero. |
| 08, 15 | [Large window offsets](docs/window-large-groups.md) in `GROUPS` frames count peer groups and accept nonnegative offsets through `Int64.MaxValue`. Normalize oversized distances before index arithmetic. | Repeat the first sort key twice and extend the frame to both extremes. Neither peer may be lost to overflow. |
| 17 | [`QueryCsvAsync`](docs/csv-query.md) reads headers from the supplied reader and converts non-null fields through an explicit schema. [`QueryParquetAsync`](docs/parquet-query.md) binds a readable seekable stream to `read_parquet('input')` or `parquet_scan('input')`. | Count converter calls for a column containing nulls. Verify caller ownership after enumeration and early disposal of either query. |
| 18 | [Zstandard page decoding](docs/parquet-zstandard.md) bounds the managed destination at 64 MiB and checks exact decoded size. V2 level bytes remain outside the compressed values. | Exercise dictionary pages, V1 and V2 pages, a damaged frame and a mismatched output length. Fail before allocating an oversized destination. |
| 13, 18 | [INT64 timestamps](docs/parquet-timestamps.md) accept millisecond, microsecond and nanosecond annotations. Legacy values are UTC. Modern local values have unspecified kind. Truncate nanoseconds toward zero to 100 ns ticks. | Read −199 ns and +199 ns around the epoch on two hosts with different local zones. Expect −1 and +1 ticks respectively. Reject values beyond the CLR calendar. |
| 18 | [`ArrowIpc.ReadStreamAsync`](docs/arrow-ipc-stream.md) reads Arrow IPC streams sequentially without seeking. It supports V4 and V5 metadata, top-level signed and unsigned integers, HALF, SINGLE and DOUBLE floating point, Booleans, UTF-8 strings with 32-bit offsets and the temporal types specified in 18.7. FlatBuffers offsets, message order, alignment, body bounds, null counts and string offsets are validated. `ArrowIpc.ReadFileAsync` reads the file format from a seekable stream after validating its magic, footer and blocks. `ArrowIpc.WriteStreamAsync` and `WriteFileAsync` write supported types with validity bitmaps. Unsupported types raise `NotSupportedException`. | Read an independently written stream containing an empty batch, null, false, empty string and non-ASCII values through a non-seekable reader. Compare the bits of signed zeros, finite extremes, NaN payloads and infinities at each float width. Corrupt each metadata and buffer bound and expect `FormatException` before a row from the batch is produced. |

## Product architecture

### Responsibilities and boundaries

| Boundary | Inputs | Required output and lifetime |
| --- | --- | --- |
| Host and application | Schema registrations, options, credentials, paths and caller-owned streams | A configured database handle. The host selects capabilities before executing untrusted commands. Disposing a session releases its resources. |
| API and signal adapters | Typed delegates, SQL, bound values, cancellation tokens and subscriptions | An operation with a single execution owner. A deferred read starts when consumed. A new cold subscription owns an independent execution. |
| Parser and binder | SQL tokens, parameter types, visible objects, correlation scopes and settings | Typed expressions, ordered column metadata and stable object identities. Reject ambiguous bindings before effects. |
| Planner | Logical operators, statistics, limits and required ordering | An executable operator graph and inspectable decisions. Result semantics survive every rewrite. |
| Executor | Bound statements, input batches, operator state and cancellation | Rows, affected counts, a staged mutation or an error. Dispose child operators on success, early exit and exception. |
| Transaction manager | A captured base version and staged changes | One committed catalog or no visible change. Preserve access to previous versions while readers use them. |
| Persistence | Frozen catalog, changed rows, page ownership and journal records | Recoverable version lineage, validated bytes and a checkpoint boundary. Preserve the last recoverable state during replacement. |
| Interchange and extensions | Explicit capabilities, external schemas and typed values | Converted columns with provenance, bounded buffering and deterministic ownership of resources. |
| Operations | Redacted identifiers, counters, plan events and verification artifacts | Diagnostics that explain a failure without requiring access to row contents or secrets. |

```mermaid
flowchart TD
    App[Host application] --> API[Typed operations and signals]
    App --> SQL[SQL and parameters]
    SQL --> Bind[Parse and bind]
    Bind --> Plan[Plan and optimize]
    Plan --> Exec[Execute operators]
    API --> Exec
    Streams[Authorized external streams] --> Exec
    Snap[Immutable catalog version] --> Bind
    Snap --> Exec
    Exec --> Results[Async rows and result metadata]
    Exec --> Tx[Stage transaction]
    Tx --> Check{Base still current}
    Check -->|No| Conflict[Abort and report conflict]
    Check -->|Yes| Persist[Publish recoverable file changes when persistent]
    Persist --> Commit[Install one committed version]
    Commit --> Snap
    Commit --> Notify[Wake observers]
    Notify --> API
```

The diagram describes dependencies. It does not require a disk write for each read or a catalog lock throughout query execution. A file writer may prepare private bytes before checking the base version. The publication step must still exclude any writer that would publish a competing successor.

### Cross-cutting invariants

1. **One read version.** Capture the snapshot once for a statement. Views, expressions, correlated subqueries, generated columns and table functions reading the database must resolve against that context. An explicit transaction also sees its own staged writes.
2. **One publication.** Publish data, catalog changes, version and commit identity together. Readers must never reconstruct a logical transaction by reading independently mutable table references. A rejected transaction cannot emit a committed result.
3. **One owner for each buffer.** Document whether input is borrowed, copied or transferred. A result retained by application code must remain valid across later calls unless the API explicitly exposes a short-lived lease. Freeze or defensively copy mutable keys before indexing.
4. **One meaning per type.** The binder, hash comparer, sort comparer, grouping, joins, execution kernels and storage codecs must agree on type identity, equality, ordering, precision and null handling. An empty result still has a schema. A typed SQL null, an absent field and a serialized JSON null remain distinguishable where the format permits.
5. **One failure boundary.** Validation precedes irreversible side effects. SQL errors retain the statement and operator context. Cancellation before publication discards private state. Once publication succeeds, report the committed outcome. A cancelled client that missed an acknowledgement must reconcile the operation before retrying.
6. **One semantic contract for each execution path.** Streaming, materialized, indexed, vectorized, parallel, spilled, JIT and Native AOT execution must agree on observable results. Preserve required ordering and documented numerical tolerances. A plan must never skip a required side effect or invoke a user callback twice to resolve a conflict.

### Reference scenario for integration testing

Use a temporary directory and a fresh file named `orders.dbrx`. Run the following as a sequence of statements through a single transaction, or through the target atomic script API.

```sql
CREATE TABLE orders (id BIGINT PRIMARY KEY, region VARCHAR, cents BIGINT);
INSERT INTO orders VALUES (1, 'north', 125), (2, 'north', NULL), (3, 'west', 225);
```

Capture snapshot A and subscribe to the following ordered result. Wait for the subscriber to acknowledge its initial delivery before allowing a writer to proceed.

```sql
SELECT region, count(*) AS orders_in_region, count(cents) AS priced, sum(cents) AS total
FROM orders
GROUP BY region
ORDER BY region;
```

| Step | Action | Observable result |
| --- | --- | --- |
| A | Enumerate the initial query | `('north', 2, 1, 125)`, then `('west', 1, 1, 225)`. |
| B | In one transaction set the missing amount to 75 and add `(4, 'west', 25)` | The transaction sees both effects. A concurrent reader of A still sees the original groups. |
| C | Commit B and wait for the observer | A later version yields `('north', 2, 2, 200)` and `('west', 2, 2, 250)`. No observer sees a half-applied pair. |
| D | Attempt an insert reusing key 1 after staging an update | Reject the transaction. A fresh read equals C, including the version. No successful change notification is emitted. |
| E | Export the current snapshot, checkpoint and close | Reopen both the standalone backup and the database. Each contains four orders and a grand total of 450. |
| F | Read the export through another supported interchange path | Compare column names, nullability, exact amounts and keys explicitly. Sort by key before comparing unordered sources. |

Also run the sequence with B interrupted before publication, with disposal after the first result row, and with two writers starting from A. A failed B leaves the original three rows. Early disposal frees the query and retains the caller's database. A stale writer cannot undo a committed transaction. Use barriers at each step, never an assumed delay.

## Chapter 01 Public C# API and typed tables

### 01.1 Contract and implementation boundary

**Baseline** at `4285590` exposes `Table<TKey, TRow>`, `TableDefinition<TKey, TRow>`, `Database`, `DatabaseSnapshot`, `DatabaseSchema`, and `DatabaseFile`. `src/ReactiveDB/Table.cs` implements immutable dictionary snapshots and asynchronous reads. `src/ReactiveDB/TableDefinition.cs` implements explicit delegates for keys, columns, and row construction. `src/ReactiveDB/DatabaseSchema.cs` binds persistence codecs through generated JSON metadata. `tests/ReactiveDB.Tests/TableTests.cs` and `tests/ReactiveDB.Tests/DatabaseTests.cs` provide the initial executable contract.

**Target** retains a pure managed C# implementation that publishes Native AOT applications for both `net10.0` and `net11.0`. Public typed operations must work without runtime code generation, assembly scanning, expression compilation, or implicit reflection serialization. Composition provides optional codecs, schedulers, allocators, and diagnostics. Application row classes need no database base class.

**Proposed** signatures in this chapter specify API direction and require implementation review before release. Existing signatures identified as baseline remain authoritative until an intentional compatibility change is approved. Query operators added later must obey the shared lifetime, cancellation, isolation, and error rules here.

**API-01** A publication smoke application for each target framework shall create a table, write two rows, run a typed query, persist to `.dbrx`, reopen it using generated metadata, and obtain the same values. Tests use TUnit and TUnit assertions. Native execution must exercise the delegates and codecs so unused-code elimination cannot conceal missing metadata.

### 01.2 Construction and table identity

**Baseline** supports a standalone table whose key selector is supplied directly. Its initial version is zero and `Current.Rows` is an empty `ImmutableDictionary<TKey, TRow>`. Catalog definitions carry a case-insensitive name and require `TKey` to satisfy `notnull`. Construction rejects a null selector and blank names. Definitions extended with `WithColumn`, `WithKeyColumn`, or `WithRowFactory` return new definitions.

The C# examples in this chapter are excerpts from an asynchronous TUnit test with implicit usings enabled. Import `ReactiveDB`, `System.Text.Json.Serialization`, `TUnit.Core` and `TUnit.Assertions` with its assertion extensions. Declare `public sealed record Person(int Id, string Name, int TeamId);` at file scope. Use a fresh working directory and set `var token = CancellationToken.None;` before executing the excerpts in order.

```csharp
var people = new Table<int, Person>(static row => row.Id);
await people.InsertAsync([new(1, "Ada", 10), new(2, "Lin", 20)]);
var snapshot = people.Current;
await Assert.That(snapshot.Rows.Count).IsEqualTo(2);
await Assert.That(snapshot.Rows[1].Name).IsEqualTo("Ada");
```

**Target** distinguishes a table handle, its logical identity, and a captured snapshot. Opening a definition with matching catalog name and incompatible generic key or row types must fail before returning a handle. A newly supplied selector shall never silently reinterpret existing rows. A dropped and recreated table receives a fresh identity even if its name is reused. A handle to the earlier identity must not mutate the replacement.

Key selectors must be deterministic over stored values. The engine evaluates a selector during staging, validates the resulting key, and uses the table's captured equality comparer for duplicate detection and lookup. A mutable closure cannot redefine the key semantics of already committed rows. Composite keys are supported through immutable value tuples or explicit immutable key types. Strings use documented ordinal key equality by default, independently of case-insensitive catalog lookup.

**Proposed** comparer injection is a construction option captured once per table. Persistence registration records the comparer identifier or rejects reopening with incompatible semantics. Comparers supplied only as opaque process delegates cannot be assumed recoverable.

**API-02** Insert two rows with key `1` in one batch and require a duplicate-key failure with no partial row visibility. Insert keys `"A"` and `"a"` into a default string-key table and require distinct rows. Repeat with an explicitly configured ordinal-ignore-case comparer and require a duplicate-key failure. A null reference key produced despite nullable analysis must fail before publication.

### 01.3 Schema registration and generated codecs

**Baseline** supports an explicit persistence schema through `DatabaseSchema.Register(definition, JsonTypeInfo<TRow[]>)`. Registration returns an extended schema and does not create a table. The registered name map uses ordinal-ignore-case equality. The caller must retain the returned instance.

Declare `[JsonSerializable(typeof(Person[]))] internal partial class PersonJsonContext : JsonSerializerContext { }` at file scope to generate the array codec at build time.

```csharp
var definition = new TableDefinition<int, Person>("people", static p => p.Id)
    .WithKeyColumn("id", static p => p.Id)
    .WithColumn("name", static p => p.Name)
    .WithColumn("team_id", static p => p.TeamId);
var schema = new DatabaseSchema()
    .Register(definition, PersonJsonContext.Default.PersonArray);
```

The example requires a generated context in the containing application. Column accessors are explicit and reflection-free. `WithRowFactory` supplies construction from a column-value dictionary when write paths require that capability. Declaring accessors alone does not establish a row constructor.

**Target** exposes complete column descriptors with logical type, nullability, ordinal, key participation, and conversion policy. Column declaration order is stable. Duplicate names differing only by case are rejected. Registration validates required metadata, accessor compatibility, and duplicate names before opening a file. Unsupported member shapes produce actionable schema errors that identify the table and column. Schema registration must not execute arbitrary row delegates merely to discover their types.

**Proposed** a generic `WithColumn<TValue>` overload captures typed descriptors while retaining a boxed compatibility accessor. A source generator may emit equivalent explicit registrations. Generator output must be inspectable and cannot become a requirement for standalone immutable tables.

**API-03** Extend one definition twice and verify the original retains its original column set. Register one name twice using different casing and require rejection. Register a codec for a row type containing an unsupported nested value and require a deterministic schema or encoding error before any affected batch publishes. Test a generated context under Native AOT with serialization reflection disabled.

### 01.4 Snapshot and value ownership

**Baseline** captures table version and row index in a single snapshot object. `Current` uses an atomic reference read. `ReadAsync(cancellationToken)` captures `Current.Rows` when called, as shown in `src/ReactiveDB/Table.cs`. The returned stream enumerates that captured dictionary in unspecified order. `ImmutableDictionary` protects the index structure. The baseline type declaration describes rows as immutable and does not by itself prove deep copying of arbitrary application objects.

**Target** defines row ownership explicitly. Persistable values must not permit external mutations to change committed observations. Records containing mutable lists, arrays, dictionaries, or object graphs require a registered isolation policy. The supported policies are validated deep immutability, generated structural copying, and explicit application codecs that freeze inputs and isolate outputs. A readonly field pointing to a mutable object does not satisfy deep immutability.

All ingress paths apply the same policy before key extraction and validation. Access through snapshots, readers, query projections, returned rows, and diagnostics must preserve it. Binary values copy caller-owned buffers or adopt memory through an explicit ownership-transfer API. No API returns pooled memory after its lease expires. Nested list and map values retain their null markers and element order when isolated.

A snapshot owns a stable logical view after subsequent updates, deletes, checkpoints, or disposal of its originating mutable handle. Any resource-backed snapshot alternative must expose its lease explicitly and throw after lease disposal. Public immutable snapshots cannot quietly acquire that behavior.

**API-04** Capture a snapshot, update the same key, and verify the earlier snapshot retains its earlier value and version. Capture `ReadAsync`, commit another row, then enumerate and require only the rows visible when `ReadAsync` was called. Insert a row containing a caller-owned byte array, mutate the array, and require unchanged stored bytes under the selected isolation policy. Repeat by mutating a value obtained from an output API.

### 01.5 Fluent asynchronous reads and transforms

**Target** uses `IAsyncEnumerable<T>` as the typed row-stream interchange and `ValueTask<T>` for terminal asynchronous operations. Operators integrate with `ReactiveUI.Primitives.Async` without forcing synchronous blocking. Scalar transforms accept delegates directly and support static lambdas. No expression tree is necessary for normal typed use.

Filtering, projection, flattening, skip, take, distinct, ordering, grouping, joins, aggregates, and materialization compose without hidden subscriptions. Operators validate null sources and delegates when constructed. Data-dependent failures occur during enumeration. Every enumeration receives independent operator state and disposes its upstream enumerator on completion, exception, cancellation, or early termination.

This example uses the asynchronous LINQ operators available to the consumer. The proposed immutable terminal in §01.7 must preserve this sequence.

```csharp
var names = await people.ReadAsync(token)
    .Where(static p => p.TeamId == 10)
    .Select(static p => p.Name)
    .OrderBy(static name => name, StringComparer.Ordinal)
    .ToArrayAsync(token);
await Assert.That(names).IsEquivalentTo(new[] { "Ada" });
```

A delegate query executes managed delegates. Any optional translation path must declare supported operations and reject unsupported translation explicitly. Query construction must not unexpectedly execute callbacks. Ordering must specify comparer and null placement. A query lacking ordering has no stable row sequence contract. `Take(0)` must dispose correctly and avoid evaluating projection delegates or reading unnecessary input.

Cancellation combines method and enumerator tokens without losing either source. Infinite streams require bounded operators or explicit cancellation for terminal collection operations. Operators that need a full input, including general sorting and hash grouping, must state that requirement and obey memory budgets or spill policy.

**API-05** Enumerate a query twice and require two independent scans. Throw from a projection on its third row and verify upstream disposal exactly once. Cancel after the first result and require `OperationCanceledException` with no further callback invocations after cancellation is observed. A bounded consumer taking one row must not exhaust an infinite producer.

### 01.6 Join and aggregate surfaces

**Baseline** `src/ReactiveDB/JoinExtensions.cs` exposes `InnerHashJoin` with separate key selectors, result projection, optional comparer, and cancellation token. It delegates to an outer-hash-join implementation. `src/ReactiveDB/GroupingExtensions.cs` exposes `AggregateBySets` with selector sets, seed factory, accumulator, comparer, and cancellation. A null selector requests a grand total, including for empty input. These are typed stream operators.

`JoinIntegersAsync` joins two `IAsyncEnumerable<IntegerBatch>` sources by their integer keys and returns a lazy `IAsyncEnumerable<ReadOnlyMemory<IntegerJoinMatch>>`. Its `IntegerJoinKind` supports inner, left, right, full, semi, and anti joins. Inner and outer joins emit every matching pair, with a null offset for an absent side. Semi and anti joins emit each qualifying left row once with a null right offset. Null keys never match, including other null keys.

Each match contains nullable, zero-based global logical row offsets across the respective source's batches, after selection. Repeated selections count as separate logical rows; a null offset denotes an absent side, not a null key. Matches follow left order and then right order for each left row; unmatched right rows follow in right order. Output batches are nonempty, contain at most the positive `batchSize`, and remain valid after enumeration advances. Input buffers are borrowed and must remain stable while their batch is processed; a source may reuse them after its next advance.

The finite right source is fully indexed before the left source is read. The in-memory build table is Int32-indexed; output batching does not bound its memory. Null inputs, invalid join kinds, and nonpositive batch sizes are rejected at construction. Cancellation applies to both enumerators and join processing. SQL planner selection is out of scope for this API.

**Target** typed joins preserve relational multiplicity. Two matching left rows and three matching right rows produce six inner-join results. Outer joins use explicit unmatched projections or an option value so an absent row is distinguishable from a present nullable payload. Null join keys do not match under default relational equality. Applications may request a separately named null-safe comparison. Comparer use must be consistent between hashing and equality.

Hash joins build one side with duplicate-preserving buckets and probe the other side. Cancellation is checked during both phases. The implementation documents its build side and budget behavior. General joins over two unbounded streams require an explicit window or bounded retention contract and cannot reuse a finite hash join with unbounded hidden storage.

Aggregation supplies fresh state per group. Mutable accumulator objects cannot be shared between groups or enumerations through an internal cached seed. Numeric overflow, empty input, nullable inputs, and output type follow the scalar and aggregate chapters. Stream adapters preserve those semantics. Grouping output order is unspecified unless subsequently ordered.

**API-06** Join key sequences `[1, 1]` and `[1, 1, 1]` and assert a count of six. Add null keys on both sides and assert no extra default matches. Aggregate an empty stream with a grand-total grouping and require one seeded total. Aggregate two distinct groups using mutable state and verify their accumulators are different instances.

### 01.7 Immutable materialization

**Target** provides terminal materializers for immutable arrays, lists, dictionaries, and sets, with explicit equality comparers where relevant. Materialization enumerates input once and checks cancellation throughout. Dictionary materialization rejects duplicate keys by default. Separately named overloads may provide first-wins, last-wins, or aggregation policies. The selected policy must appear in the call and cannot depend on collection iteration accidents.

An immutable collection of mutable rows still follows the row-isolation rules. Materialization does not promise ordering for a source without ordering. Immutable arrays preserve the observed source order. A materializer must not publish a partially filled collection if enumeration fails. Resource limits include element count and estimated bytes, with overflow-safe accounting.

**API-07** Materialize a stream of three rows into an immutable array and require exactly one source enumeration. Materialize two rows with the same dictionary key and require the documented duplicate-key error. Cancel midway and require no successful partial-result return. Distinct with a custom comparer must use that comparer for the complete operation.

### 01.8 Streaming ingestion and appender

**Baseline** `Table.InsertFromAsync` accepts an asynchronous finite row stream, stages rows, then inserts a batch. It provides one operation-level atomic boundary. `ReactiveStreamsExtensions.InsertInto` creates a cold asynchronous completion signal that invokes this API. Subscription begins ingestion. This baseline does not establish a bounded-memory appender.

**Target** retains finite atomic ingestion and adds an explicit incremental bulk mode. Finite atomic mode fails completely when source enumeration, key extraction, isolation, validation, or encoding fails. It may use spill staging to respect budgets. Incremental mode commits named chunks and returns progress that identifies committed row count and the last completed chunk. Cancellation does not erase chunks already committed by incremental mode.

**Proposed** `CreateAppenderAsync`, `AppendAsync`, `FlushAsync`, and `CompleteAsync` form a disposable appender surface. Its options specify atomic completion or incremental flush, row and byte bounds, duplicate policy, and ownership of caller buffers. Appenders capture table identity and schema generation at creation. An incompatible schema change fails before a later chunk can commit.

Appending a row validates its shape and transfers it into appender-owned staging. Flush validates and commits one eligible batch according to its mode. Complete flushes remaining rows and transitions to completed. Disposing an incomplete atomic appender aborts its staged work. Disposal cannot implicitly commit. A failed appender enters a faulted state and rejects subsequent writes with a stable failure category. Concurrent use is rejected unless thread-safe mode is explicitly supported.

**API-08** Feed a source that throws after five rows into atomic ingestion and require zero committed rows. Use incremental chunks of two and fail during the third chunk, requiring exactly four committed rows and progress identifying two completed chunks. Append after completion and require a lifetime error. Dispose without completion and require the atomic batch to remain absent. Flush an empty appender and require no artificial data mutation.

### 01.9 Configuration, errors, and disposal

**Baseline** `DatabaseFile.OpenAsync(path, schema, cancellationToken)` returns an asynchronously disposable file handle and exposes `.dbrx` as `FileExtension`. `Database` and standalone `Table` do not advertise disposal through their declarations. Applications must use the lifetime contract of the actual returned type.

```csharp
await using var file = await DatabaseFile.OpenAsync(
    "people.dbrx", schema, token);
await file.WriteAsync((transaction, cancellationToken) =>
{
    var table = transaction.Create(definition);
    return AddAsync(table, cancellationToken);
}, token);

static async ValueTask AddAsync(Table<int, Person> table, CancellationToken token)
{
    await table.InsertAsync([new(1, "Ada", 10)], token);
}
```

**Target** immutable options configure memory budgets, temporary directory, read-only access, execution parallelism, cancellation defaults, diagnostics, and ingestion bounds. Validation rejects contradictory settings before opening resources. The engine records effective values for inspection. Process-global mutable configuration must not change an existing database's behavior silently.

Disposal is idempotent and awaitable. It stops new operations, cancels or drains outstanding work according to a documented close policy, releases file handles and temporary resources, and completes owned channels. Operations after closing throw `ObjectDisposedException`. A failed open releases every partially acquired resource. Caller-owned streams and services are disposed only when explicit ownership was transferred.

Errors preserve cancellation as cancellation and retain original delegate exceptions as causes. Structured categories distinguish invalid arguments, schema incompatibility, duplicate keys, conversion failure, resource exhaustion, unsupported operations, and disposed handles. Diagnostic messages include table or column names when useful and exclude row contents by default. An exception must not conceal whether incremental ingestion already committed chunks.

**API-09** Reject negative budgets and invalid parallelism before opening the file. Open a read-only handle and reject writes before evaluating write delegates. Dispose twice successfully, then require a disposed-handle error on a new operation. Fail during open and immediately reopen the path successfully to prove resource release. Verify disposing an API wrapper leaves a caller-owned stream usable when ownership was retained.

### 01.10 Concrete entry points and result contracts

**Baseline.** The following map connects the public names at the reference revision to the operations specified in later chapters. Identify the receiver before interpreting a numeric result. For example, deleting 100 rows can advance a table by one version.

| Receiver or family | How to use the operation | What the caller observes |
| --- | --- | --- |
| `Table<TKey, TRow>` | Enumerate `ReadAsync` with cancellation. Use `InsertAsync` for new keys, `UpsertAsync` for insert or replacement, `UpdateAsync` for predicate and replacement delegates and `DeleteAsync` for predicate removal. | Typed writes return the table version. An update stages key changes before checking the final key set. Two rows can swap keys. Two final rows claiming one key fail without publishing either replacement. |
| `DatabaseSnapshot` | Discover table names through `Names` and sequence names through `SequenceNames`. Enumerate `QuerySql(sql, token)` against the captured snapshot. | Each result row is an `IReadOnlyDictionary<string, object?>`. Project distinct aliases and use the aliases to look up values. SQL null arrives as a null value under an existing column name. |
| `DatabaseTransaction` | Use `Create`, `Open` and `Drop` within the write callback. `NextValue` advances a sequence and `CurrentValue` reads its current state. Use the transaction's `QuerySql` to inspect staged changes. | A read through the captured basis remains isolated from staged writes. Complete the callback successfully to request publication. Await `WriteAsync` on the owning database for the resulting database version. |
| `ISqlExecutor` and `ISqlReturningExecutor` | Use `ExecuteSqlAsync` for a command and `ExecuteReturningAsync` for a command projecting rows. Choose the transaction receiver to compose several commands. | The former returns the SQL affected count. The latter returns a materialized read-only list of row dictionaries. Results from inside the callback can still be rolled back by failure of a subsequent statement. |
| `DatabaseFile` | Open with a path and schema, save a standalone snapshot with `DatabaseBackup.WriteAsync`, or request `CheckpointAsync` on the live file. Finish enumeration and await `DisposeAsync` through `await using`. | A backup has its own path and can be reopened separately. A checkpoint reduces recovery work for the existing file. Disposing the handle releases its file resources. |
| `TableStorage` | Pass generated array metadata to `SaveAsync` and `LoadAsync` for a standalone row array. Supply the key selector when loading so rows can be indexed again. | This interchange operation carries the rows of one table. Use a database backup to preserve a catalog and its sequence state. |
| `SqlExtensions` and JSON stream queries | Map column names to selectors for `QuerySql` over an `IAsyncEnumerable<T>`. For `QueryJsonLinesAsync<T>`, supply the input stream, generated `JsonTypeInfo<T>`, named selectors over `T?`, a byte limit per record, SQL and cancellation. Bind the supplied input using `read_ndjson('input')`. | The mapping defines the SQL-visible columns. Read the results asynchronously and treat decode, record size and selector errors as failures of enumeration. The input name selects the supplied data source. |

**Baseline.** Typed operators use the following conventions. The relational and analytics chapters specify the corresponding target SQL semantics. When a typed delegate is responsible for comparison, ordering or producing a missing-side value, exercise that delegate explicitly in tests.

- `JoinExtensions.InnerHashJoin` produces a projection for each matching pair. `OuterHashJoin` also invokes the appropriate unmatched projection. `SemiJoin` retains a left row if any right key matches and `AntiJoin` retains it if none match. Duplicating a right key multiplies inner matches but cannot duplicate a semi-join output.
- `OrderedJoinExtensions.PositionalJoin` aligns the two enumerations by position. `AsOfJoin` chooses a single nearest qualifying right row within the selected partition. With right times 4, 7 and 9 and a left time of 7, `AsOfMatch.AtOrBefore` and `AtOrAfter` choose 7. `Before` chooses 4 and `After` chooses 9. Select the unmatched projection when the partition has no qualifying candidate.
- `LateralJoinExtensions.LateralJoin` obtains the related sequence for each left row. `MultisetExtensions.IntersectAll` consumes one available right occurrence per match. `ExceptAll` emits left occurrences beyond that supply. Three left occurrences and two right occurrences give two and one respectively.
- `AnalyticsExtensions.AggregateBy` computes a final accumulator per key. `ScanBy` exposes successive states and `RowNumberBy` counts within each key. `OffsetExtensions.Lag` and `Lead` associate a row with a value from an earlier or later row of the partition, using the boundary default when needed. Order the source first whenever position matters.
- `ApproxCountDistinctAsync` estimates cardinality. `ApproxQuantileAsync` estimates a rank over finite samples. `ApproxTopKAsync` finds frequent candidates and `ReservoirQuantileAsync` uses a bounded sample for rank estimation. Test estimates with the algorithm-specific tolerances in the aggregate chapter. Use exact aggregates for contractual totals.
- `PivotExtensions` converts selected categories to grouped values. `UnpivotExtensions` emits named values with their row key. `UnnestExtensions` expands elements of a selected collection. A pivot that combined multiple inputs into a single aggregate loses the original multiplicities.
- `ParquetBloomFilter.Add` marks a value and `MightContain` tests a candidate. A positive result still requires comparison with decoded values. `ToBytes` and `FromBytes` isolate the filter state from later edits to the caller's byte array. Verify both directions by mutating the external array after conversion.

## Chapter 02 Reactive execution and subscriptions

### 02.1 Contract boundary and verified implementation

**Baseline** at `4285590`. `src/ReactiveDB/ReactiveDB.csproj` references `ReactiveUI.Primitives` and `ReactiveUI.Primitives.Async` and declares trimming and AOT compatibility. `src/ReactiveDB/ReactiveStreamsExtensions.cs` implements cold bridges using `Signal.FromAsyncEnumerable`, `Signal.FromAsync`, and `SignalAsyncReactiveExtensions.FromAsync`. The public synchronous observer bridge returns `IObservable<T>`. Completion adapters return `IObservableAsync<RxVoid>`. These concrete types define the existing integration surface.

`src/ReactiveDB/Database.cs` and `src/ReactiveDB/Table.cs` expose initial and subsequent snapshot enumeration through `WatchAsync`. Database publication exchanges an immutable catalog reference and then releases waiters attached to its predecessor. A watcher reads the current snapshot, yields it, and awaits that snapshot's change task. This connects initial capture and subsequent waiting without a separate notification registration gap.

`tests/ReactiveDB.Tests/BoundedDeliveryTests.cs` exercises burst coalescing and independent command execution by overlapping subscribers. `tests/ReactiveDB.Tests/SubscriptionLifetimeTests.cs` exercises concurrent cold subscriptions, callback failure, insertion completion, and cancellation of pending enumeration through disposal. These tests establish specific baseline guarantees. They do not establish durable change replay, incremental SQL maintenance, scheduler selection, or arbitrary observer exception handling.

**Target.** All reactive execution shall work as pure managed C# under Native AOT on both `net10.0` and `net11.0`. Query observation, command execution, and change capture shall have separately documented contracts. Applications shall be able to consume asynchronous enumeration directly or use the two Primitives integrations without adding reflection-generated adapters. Generated row mappings shall preserve SQL nullability and nested value ownership.

### 02.2 Cold execution and adapter ownership

**Target.** Constructing a signal shall validate immediate arguments without executing SQL, opening a source enumerator, acquiring a transaction snapshot, or retaining a database read lease. Each subscription shall create an independent operation context. Reusing a signal object shall not reuse a mutable cursor or a partially consumed `ValueTask`. Subscription disposal shall cancel only that subscription unless an explicitly supplied external token is shared.

`ToSignal` shall preserve source order and source terminal failure. `ForEachSignal` shall await each callback before requesting the next row. At most one callback shall execute per subscription at a time. `InsertInto` shall consume its finite input as one atomic write batch and publish completion only after commit. Infinite sources require explicit batching before this adapter. Configured input limits shall fail the batch without partial publication.

`ExecuteSqlSignal` shall execute one command per subscription and emit one affected-row count after successful publication. `ExecuteReturningSignal` shall expose projected rows only after its command succeeds. An execution error shall terminate that subscriber and shall never publish speculative returning rows. Overlapping subscribers may encounter ordinary transaction or uniqueness conflicts. The adapter shall not replay a write automatically.

Sharing shall be explicit. A shared read subscription may use reference counting with one upstream execution. A shared write result shall require an explicit command-sharing operation with documented replay retention. Generic read sharing must never silently deduplicate commands.

### 02.3 Snapshot watches and version identity

**Target.** Every emitted snapshot shall represent one committed state. A database watch shall include all tables and catalog entries from the same database version. A table watch shall identify its own version domain. Versions from independent tables or database instances shall not be compared as a global ordering.

Each event envelope shall include database instance identity, source generation, committed version, and event kind. Persistent reopen shall retain database identity while advancing or validating generation according to restore semantics. Restoring an older image shall not produce an apparently newer event in the old generation. Numeric overflow shall fail publication before state becomes visible.

A watch begins when its enumerator first advances. Its initial event shall contain the then-current snapshot even when the database is empty. A commit concurrent with initial acquisition may appear in that initial snapshot or in a later event. It must never be permanently lost. Later versions shall increase strictly within the watch's generation. Aborted writes shall produce no event. Whether a successful no-op write advances the version shall follow the transaction contract consistently across watch types.

Snapshot watches shall provide latest-state delivery. A slow reader may skip intermediate versions. It shall eventually observe the newest committed state after writes stop and it resumes consuming. An event shall identify skipped versions when this information is available. Consumers requiring every commit shall select the change-feed contract.

### 02.4 Observed SQL result batches

**Target.** Observed SQL shall execute a read-only bound query against an initial captured snapshot and then reevaluate after relevant committed changes. Each evaluation shall produce an atomic result batch with source version, schema identity, parameters identity, and complete rows. An empty result shall still produce a batch. Flattening batches into rows shall be an explicit adapter because an empty result cannot be represented by a row notification.

Dependencies shall include base tables, views, referenced catalog objects, and functions whose definitions affect the bound plan. Conservative invalidation is valid when dependency precision is unavailable. A change to an unrelated table may cause recomputation but must not alter correctness. Parameter changes shall start a new evaluation generation. Results from an older generation shall never overtake results from its replacement.

The initial algorithm shall capture one immutable database snapshot, bind or validate the plan, evaluate completely within configured limits, and publish the completed batch. It shall then compare the latest relevant committed version with the captured version before waiting. A commit during evaluation shall schedule a subsequent evaluation. The query shall never read one table from the old catalog and another from the new catalog.

Long computations may be superseded in latest-state mode. Cancellation of an obsolete evaluation shall release its buffers and leases. The implementation shall avoid starvation by guaranteeing eventual completion after commits quiesce and by exposing supersession metrics. Optional delivery of completed older evaluations shall preserve version order.

A SQL query without `ORDER BY` shall not acquire an implicit row ordering guarantee through observation. Duplicate rows shall retain multiplicity. A result equality filter shall compare SQL values using the declared result types, including nulls, NaN policy, collations, nested structures, and exact decimal scales where observable. Suppression of equal batches shall retain access to the latest evaluated version watermark.

Volatile functions, current time, random values, and external scans shall have an explicit reevaluation policy. Ordinary table commits shall not imply periodic reevaluation. A clock-driven query requires an explicit clock dependency and schedule. Queries that mutate data shall be rejected by the observed-read entry point before execution.

### 02.5 Subscription state machine

**Target.** One serialized transition owner shall control each subscription. User callbacks shall execute outside catalog publication locks. Terminal selection shall use an atomic gate so concurrent cancellation and failure select one externally visible terminal outcome.

| State | Permitted operation | Result |
| --- | --- | --- |
| Created | First subscribe or first advance | Allocate independent context and enter Starting |
| Starting | Acquire snapshot or enumerator | Enter Running or select terminal failure |
| Running | Deliver value and await demand | Remain Running with ordered notifications |
| Running | Source completes | Enter Completing |
| Starting or Running | Cancellation or disposal | Enter Stopping and request cooperative cancellation |
| Starting or Running | Execution failure | Enter Faulting with original failure |
| Completing, Stopping, or Faulting | Release owned resources | Enter Terminated |
| Terminated | Repeated disposal | Complete without new notifications |

Completion and error shall be mutually exclusive. No notification may begin after the disposal barrier completes. A callback already executing when disposal is requested may finish before that barrier. Synchronous disposal shall initiate cancellation promptly. An asynchronous cleanup operation shall be available wherever resources require awaiting. Callback-triggered disposal shall avoid waiting on its own callback and deadlocking.

Observer exceptions shall terminate that subscription, release upstream enumeration, and reach a documented diagnostic hook if the observer cannot safely receive `OnError`. They shall not escape into database commit publication or fault unrelated subscribers. Async callback exceptions shall remain the terminal error of that completion signal.

### 02.6 Cancellation, failure, and file lifetime

**Target.** Cancellation tokens supplied at operation construction and enumeration shall be combined correctly. Pre-cancelled enumeration shall acquire no expensive resources. Tokens shall propagate to waits, scans, callbacks, external reads, and spill operations. Cancellation shall be checked at bounded work intervals so large scans remain responsive.

Direct enumeration shall surface cancellation through `OperationCanceledException` associated with the effective token. Disposal shall suppress further observer delivery. Any cancellation-to-observer terminal mapping shall be documented consistently by each adapter and tested against the selected Primitives package version.

A file-backed watch shall hold only leases needed by its active snapshot and evaluation. Database closure shall stop new subscriptions and terminate existing operations according to the connection lifetime contract. Close shall not wait indefinitely for an unresponsive observer. A retained materialized result shall remain valid after connection closure when its ownership contract promises detached values.

Errors shall retain their category, SQL location when relevant, and original exception as inner context. Bind failures, schema incompatibility, resource limits, and storage failure shall terminate the affected subscription by default. Retry shall require explicit policy. A read retry shall reacquire a snapshot and publish a new generation marker. A write retry shall require transaction-layer authorization and shall not be implemented as generic observable resubscription.

### 02.7 Scheduling and bounded consumers

**Target.** Engine awaits shall avoid implicitly depending on a UI synchronization context. Users shall select notification scheduling explicitly through documented Primitives operators or an engine scheduler option. Scheduling delivery to a dispatcher shall not move catalog mutation onto that dispatcher. One subscription shall never deliver concurrent callbacks unless it explicitly requests a parallel operator downstream.

Latest-state watches shall retain a bounded pending state independent of commit burst size. A suspended consumer shall hold at most its current snapshot, an active evaluation, and a pending latest-version marker, subject to explicit result ownership. The engine shall not allocate one notification object per missed commit.

Budgets shall cover active subscriptions, retained snapshot bytes, result batch bytes, pending notifications, incremental state, spill bytes, evaluation concurrency, and callback duration diagnostics. Shared plans shall account shared and per-subscriber resources separately. Resource exhaustion shall report a stable category and the exceeded limit. It shall never silently return an incomplete result as a complete batch.

A lossless mode shall apply backpressure only within the declared feed pipeline. Database commit latency shall remain isolated from arbitrary subscriber callback latency. When retention or queue limits are exceeded, the subscriber shall receive an explicit overflow or replay-expired failure. Latest-state mode may coalesce pending versions and shall report that policy in subscription metadata.

### 02.8 Derived signals and change feeds

**Target.** Derived signals shall support projection, filtering, aggregate results, joins, and composed dependencies while preserving version provenance. Combining two values from one database shall evaluate against one common snapshot when atomic consistency is requested. Generic combine-latest behavior shall expose both input versions and shall not claim a single transactional version for mixed inputs.

Incremental evaluation shall produce the same SQL multiset as full recomputation at every delivered version. Updates shall account for both old and new rows. Key moves, duplicate join matches, null grouping, outer-join transitions, and deletes of an aggregate's final row shall be covered. Unsupported plans shall use correct full recomputation with observable diagnostics. Plan optimization shall not change delivery consistency.

Change feeds shall emit transaction boundaries, commit version, ordered changes within the declared ordering domain, table identity, operation kind, and available old/new values. A multi-table commit shall be reconstructable atomically. Change records shall describe committed effects and shall exclude aborted intermediate states. DDL shall produce catalog change records or an explicit reset requiring resnapshot.

Resume tokens shall bind database identity, generation, position, and feed format. Invalid or expired tokens shall fail explicitly. Establishing a snapshot plus feed shall atomically associate the initial version with a replay position so changes between snapshot acquisition and feed attachment remain available. Delivery shall be at least once across reconnect unless acknowledgment persistence provides a stronger contract. Consumers shall deduplicate using transaction identity and change ordinal.

**Proposed.** Incremental SQL operators may use keyed arrangements and signed row multiplicities. Durable feeds may reuse committed journal records after defining retention independently of recovery truncation. These implementation choices require measurement and storage-format review. They do not change the required observable behavior.

### 02.9 Acceptance criteria and executable scenarios

**Target.** Implement these scenarios with TUnit assertions and deterministic barriers. Use the test MCP server for execution. Timing assertions shall use bounded deadlines only for detecting hangs. They shall not infer correctness from arbitrary sleeps.

**SIGNALS-01**. The following direct watch scenario shall yield the initial catalog and exactly one later latest snapshot when consumption pauses across two writes.

```csharp
var db = new Database();
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
await using var watch = db.WatchAsync(stop.Token).GetAsyncEnumerator();
await Assert.That(await watch.MoveNextAsync()).IsTrue();
var initial = watch.Current.Version;
await db.ExecuteSqlAsync("CREATE TABLE item AS SELECT 1 AS n", stop.Token);
await db.ExecuteSqlAsync("UPDATE item SET n = 2", stop.Token);
await Assert.That(await watch.MoveNextAsync()).IsTrue();
await Assert.That(watch.Current.Version).IsEqualTo(db.Current.Version);
await Assert.That(watch.Current.Version > initial).IsTrue();
```

**SIGNALS-02**. Create one `ExecuteSqlSignal` for inserting a unique key and collect it twice. Expected outcome is one committed insertion and one uniqueness failure when the second subscription executes after the first. Constructing the signal alone shall leave the table empty.

**SIGNALS-03**. Run `ForEachSignal` against an instrumented three-row source. Block the first callback on a barrier. Expected source advance count remains one until that callback completes. Throw from the second callback. Expected outcome is one error, zero completion events, and exactly one enumerator disposal.

**SIGNALS-04**. Dispose a `ToSignal` subscription while its source awaits cancellation after its first row. Expected outcome is prompt source-finally execution, no later row, and no cancellation of a second independent subscriber. Extend `SubscriptionLifetimeTests` to verify both lifetimes with separate barriers.

**SIGNALS-05**. For observed SQL, use `SELECT COUNT(*) AS n FROM item`. Initial empty-table batch shall contain one row with zero. Commit two inserted rows atomically. The next batch shall contain two with the commit's version. No batch shall contain one from that transaction.

**SIGNALS-06**. Observe `SELECT n FROM item WHERE n > 10 ORDER BY n`. Start with no matching rows. Initial delivery shall be an empty batch. Insert 11 and then delete it in distinct commits while consuming each version. Expected batches are empty, `[11]`, and empty.

**SIGNALS-07**. Pause evaluation after capturing its snapshot, commit a relevant change, and release evaluation. Expected outcome is a consistent old batch followed by a consistent new batch, or one superseding new batch according to the selected policy. The final state must appear without another write waking the subscription.

**SIGNALS-08**. Publish bursts increasing from one to 1024 commits while a watcher is suspended. Expected retained notification state remains bounded independently of burst size. On resumption its version equals the current version. This extends the existing bounded-delivery baseline with allocation and retained-lease instrumentation.

**SIGNALS-09**. Race cancellation, source failure, and completion through a three-way barrier for repeated deterministic schedules. Expected outcome is one terminal selection, exactly one cleanup, and no callback after the disposal barrier.

**SIGNALS-10**. Update two joined tables in one transaction while observing a join. Expected result contains either the previous complete join or the new complete join. Mixed-version rows shall never occur. Compare incremental results with full recomputation including duplicate keys and nulls.

**SIGNALS-11**. Exceed a result-byte budget during observed evaluation. Expected outcome is a resource-limit failure carrying the configured limit, no partial batch, released spill files, and continued operation of another subscriber.

**SIGNALS-12**. Establish snapshot-plus-feed at version V, commit during attachment, disconnect after delivery, and resume with the last acknowledged token. Expected replay has no missing committed transaction. Duplicate delivery is identifiable. Expired retention shall produce explicit replay failure and require a fresh snapshot.

**SIGNALS-13**. Publish trimmed Native AOT smoke applications for both target frameworks. Exercise `ToSignal`, `ForEachSignal`, insertion completion, command errors, cancellation, and observed SQL using statically known row types. Expected behavior matches managed execution without missing metadata or dynamic-code requirements.

## Chapter 03 Transactions and concurrency

### 03.1 Contract and verified starting point

**Baseline** at `4285590` provides immutable database snapshots and transaction-local writable table copies. `src/ReactiveDB/Database.cs` publishes a complete candidate using reference compare-and-exchange. `src/ReactiveDB/DatabaseFile.cs` stages durable output, validates the original snapshot under a publication gate, moves the staged file into place, and publishes the new snapshot. Both implementations execute a supplied writer callback once and reject a stale basis with `InvalidOperationException`. The conflict unit is the entire database snapshot. Independent concurrent changes can therefore conflict.

`src/ReactiveDB/DatabaseTransaction.cs` exposes `Basis`, stages mutations and resolves queries against transaction-local state. Its `Freeze` method forks staged tables to prevent escaped handles from changing published data. `src/ReactiveDB/DatabaseSnapshot.cs` exposes `Version`, immutable catalog state and detached table handles. Durable `CommitId` is internal. File transactions allocate a GUID while memory transactions currently retain the empty GUID. A transaction captures one UTC start instant for SQL clock bindings.

`tests/ReactiveDB.Tests/FileConcurrencyTests.cs` verifies winning-snapshot publication, stale writer rejection, a single callback invocation and cancellation cleanup. `tests/ReactiveDB.Tests/SerialTransactionTests.cs` covers SQL transactional sequence behavior including constraint rollback. These references establish specific baseline behavior. SQL session transaction commands, savepoints, row-level concurrent merging and configurable retry policies remain target requirements unless independently established by their implementation chapters.

**Target** is one transactional contract for memory databases and `.dbrx` databases, implemented in pure C# and compatible with Native AOT on net10.0 and net11.0. Storage durability, isolation, notification and SQL execution must share the same publication boundary. Transaction state must be composed from catalog, row storage, constraints, sequence state and change records.

### 03.2 Snapshot identity and lifetime

**Target** defines a database identity, a monotonically increasing committed version and a unique commit identity. Database identity distinguishes independent databases and restored forks. Version orders commits within one database lineage. Commit identity identifies a particular committed state and remains stable across checkpointing, compaction and reopening. Wall-clock time must never determine commit ordering.

Version zero denotes the initial empty state. A successful state-changing commit advances the latest committed version exactly once. A failed attempt, rolled-back transaction, rejected conflict, read-only transaction or savepoint operation must not advance it. An explicit transaction containing several mutations produces one version. Version overflow fails before publication with a dedicated resource-limit diagnostic. Numeric wraparound is forbidden.

Every snapshot retains its catalog definitions, row versions, indexes, constraints and transactional sequence state. A reader sees the entire state belonging to one commit. It must never combine a newer catalog with older rows. Snapshot ownership pins the state needed by active readers. Reclaiming obsolete versions requires proof that no transaction, result enumerator, detached snapshot or asynchronous observer still references them.

An explicit transaction pins its snapshot when `BEGIN` succeeds. An autocommit statement pins at statement start. Transaction-local reads overlay successful staged mutations on that basis. Creating a query result captures its logical input state before deferred enumeration begins. Later mutations through the same session cannot alter an already-created result. Results that depend on mutable execution buffers must retain private ownership or immutable references.

Snapshots remain readable after later commits and compaction. Database disposal terminates new operations and releases storage ownership, while already-materialized managed snapshots remain readable when their backing data has independent ownership. Lazy disk-backed results must hold a storage lease until completion or disposal. The storage chapter must make this lease explicit.

**TXN-01** Create table `t(id INTEGER PRIMARY KEY, v INTEGER)`, insert `(1,10)`, capture snapshot S, then update the current database to `v=20`. A query against S returns `10` on every enumeration. A newly captured snapshot returns `20`. Both snapshots resolve the same schema independently.

**TXN-02** Record version V and commit identity C, compact and reopen the file. The reopened state retains V and C. Restore into a separately identified writable fork and verify that future commit identities cannot be confused with the original lineage.

### 03.3 Transaction state machine

**Available in atomic batches:** [`ExecuteBatchAsync`](docs/sql-batch.md) accepts all six transaction controls as batch framing. `ABORT` discards the staged batch just like `ROLLBACK`. Nested, standalone and malformed controls fail before execution. This does not establish a session-scoped transaction.

**Target** provides SQL `BEGIN`, `BEGIN TRANSACTION`, `START TRANSACTION`, `COMMIT`, `ROLLBACK` and `ABORT`. `ABORT` performs full rollback. Nested `BEGIN` fails with a transaction-state diagnostic. `COMMIT` and `ROLLBACK` without an active explicit transaction fail predictably and leave autocommit enabled.

| State | Permitted operations | Transition |
| --- | --- | --- |
| Idle | Autocommit SQL, begin | Begin establishes Active |
| Active | Read, mutate, savepoint, commit, rollback | Successful commit reaches Committed |
| Failed | Rollback, eligible rollback to savepoint | Full rollback reaches RolledBack |
| Committing | Await terminal outcome | Success reaches Committed, failure reaches Failed |
| Committed or RolledBack | Release handles | Terminal transaction instance |

A session owns at most one explicit transaction. Independent sessions may execute concurrently. A transaction object supports one logical operation at a time. Overlapping operations on the same session fail before changing state. SQL execution must not hold a publication lock while awaiting a user callback, disk staging, external source input or observer continuation.

A failed mutation must discard its statement-local changes. Execution failures that invalidate transactional state mark the transaction Failed. Subsequent reads and mutations return a transaction-aborted diagnostic until rollback. Parse and bind failures discovered before statement execution leave the active transaction unchanged. Cancellation during execution marks the explicit transaction Failed after restoring the statement boundary. An implementation must classify failures consistently across synchronous and asynchronous entry points.

Disposal of an active transaction performs rollback. Disposal never commits implicitly. Connection disposal rolls back owned work, cancels owned execution, awaits cleanup and releases leases. Abandoning a result enumerator must not commit its surrounding explicit transaction.

**TXN-03** Execute `BEGIN; INSERT INTO t VALUES (2,30); ROLLBACK; SELECT COUNT(*) FROM t WHERE id=2;`. The result is zero. Repeat using `ABORT` with the same result. No version or notification is produced by the discarded work.

**TXN-04** Execute `BEGIN; BEGIN;`. The second command fails without starting another transaction. Execute `ROLLBACK` to end the original transaction. A second `ROLLBACK` fails with the no-active-transaction diagnostic.

### 03.4 Atomic statements and script boundaries

**Target** gives every individual SQL statement atomic database effects. This includes multirow insertion, updates, deletion, merge operations, cascades, index maintenance, generated values, schema changes and transactional sequence changes. Constraint validation occurs before publication. If row 100 fails, rows 1 through 99 from that statement cannot remain staged or committed.

SQL text containing multiple statements follows sequential autocommit execution unless an explicit transaction groups them. Each successful statement commits before the next begins. Execution stops at the first failure. Earlier successful autocommit statements remain committed. The script parser must respect quoted literals, identifiers, comments and procedural syntax when locating statement boundaries.

An API explicitly documented as an atomic script executes all enclosed statements under one transaction and publishes once. It rejects embedded transaction-control commands that would escape its scope. This is a separate execution option with an explicit contract. Existing callback-based `WriteAsync` already groups callback operations into one publication attempt, subject to the baseline implementation details.

Result metadata, affected-row counts and `RETURNING` values must distinguish provisional execution from committed success. An explicit transaction may return provisional results to its owner. Rollback invalidates their persistence claim. A streaming mutation cannot publish a prefix because its consumer stops early. A result disposal path must either finish a documented eager mutation or roll it back under a documented execution contract.

**TXN-05** With `t` containing key 1, execute `INSERT INTO t VALUES (2,20),(1,99),(3,30);`. The duplicate key fails the statement. Keys 2 and 3 are absent, and key 1 retains its previous value.

**TXN-06** Execute an autocommit script `INSERT INTO t VALUES (2,20); INSERT INTO t VALUES (1,99); INSERT INTO t VALUES (3,30);`. Key 2 exists, the second statement fails, and key 3 is absent. Execute the equivalent script inside an explicit transaction and roll back after failure. Neither key 2 nor key 3 persists.

### 03.5 Isolation guarantees and permitted anomalies

**Target** defaults to snapshot isolation. Transactions read a stable committed snapshot plus their own writes. Uncommitted changes from another transaction are invisible. Repeated reads of unchanged transaction-local state return the same rows. Predicate queries use the same snapshot, so concurrent inserts do not appear as phantoms within that transaction.

Concurrent modifications to the same logical row must conflict. Updating different columns of that row still conflicts. Delete versus update, delete versus delete and primary-key replacement versus update must also conflict. A row identity must remain stable across index rebuilds, physical movement and checkpointing. Reusing a deleted key must not conceal a version conflict.

Snapshot isolation permits write skew across disjoint rows when application invariants depend on a predicate that is not protected by a declared constraint. Documentation must state this limitation. Declared uniqueness, foreign keys and checks remain enforced at commit against the prospective committed state. Implementers must not describe repeatable reads as proof of serializability.

**Proposed** serializable execution may use read-set and predicate validation. Its public syntax, performance contract and supported predicate forms require a separate design decision. Until available, a caller needing serialization may coordinate through an explicit application gate or a supported transaction-level invariant mechanism. A request for an unsupported isolation level must fail before beginning work.

**TXN-07** Sessions A and B begin from the same state. A reads `COUNT(*)`, B inserts a new row and commits, and A reads `COUNT(*)` again. A obtains the same count twice. A new transaction sees B's row.

**TXN-08** Initialize `on_call(id INTEGER PRIMARY KEY, active BOOLEAN)` with two active rows. A and B each read two active rows, then independently disable different rows and commit. Snapshot isolation may allow both commits when no declared invariant forbids the final state. A serializable option, when implemented, must reject at least one attempt.

### 03.6 Concurrent writer validation

**Target** allows independent appends and disjoint row mutations to commit from the same initial snapshot when their combined state satisfies constraints. Whole-database stale-basis rejection remains a correct conservative baseline, but it does not satisfy this concurrency target.

Each transaction records immutable identities for modified rows, observed row versions, inserted keys, removed keys and catalog dependencies. Commit validation executes against the latest committed state under a short publication gate. A modified existing row must still have the version observed by the transaction. Inserts must satisfy current unique indexes and foreign-key requirements. Catalog objects used during binding must retain compatible identities and definitions.

After validation, the engine rebases the staged write set onto the latest committed state without rerunning user SQL expressions. Values derived from the transaction snapshot retain their original evaluation semantics. The combined candidate receives the next version and one new commit identity. Validation and publication form one linearizable operation relative to other committers.

A schema mutation conflicts with concurrent mutations whose bindings depend on the changed object. Dropping and recreating a table under the same name creates a new object identity. Independent catalog names may proceed concurrently when dependency validation proves compatibility. Changing a referenced key and inserting a referencing row must be resolved with commit-time referential validation.

**TXN-09** A and B begin together, update different existing keys and commit in controlled order. Both commits succeed and a fresh snapshot contains both changes. Repeat with two inserts into the same table using different unique keys.

**TXN-10** A and B both update key 1 from the same snapshot. Release A's commit barrier first. A commits, B receives a retryable write-conflict diagnostic, and the final value equals A's staged value. Repeat for delete/update and delete/reinsert schedules.

**TXN-11** A and B insert the same unique key. Exactly one succeeds. The other returns a constraint or conflict classification that clearly distinguishes a replayable stale observation from an unconditional duplicate in its own input. No partial rows or orphan index entries remain.

### 03.7 File ownership and durable publication

**Baseline** `DatabaseFile` owns an exclusive sidecar lock handle using `FileShare.None`. This provides one file owner until disposal. Its write gate rejects a stale snapshot after staging, before moving the candidate into its committed location. The current file suffix in tests does not establish the target `.dbrx` format.

**Target** preserves one writable process owner for a local `.dbrx` database. Concurrent writer sessions inside that owner use the same transaction validator as memory databases. Opening another independent writer owner fails with a structured database-in-use diagnostic. Read-only multi-process access requires a storage protocol that preserves consistent checkpoint and journal generations. It must be explicitly supported before being advertised.

The storage implementation owns flush ordering, checksums, recovery and atomic commit markers. The transaction layer must publish memory state only after the durable commit boundary succeeds. A crash after the durable boundary and before the caller receives success may leave a committed transaction. Recovery must expose that entire committed state. A crash before the boundary must expose the preceding state. Recovery may never accept half of a transaction.

Cancellation is honored before the durable boundary. Once the boundary is crossed, the engine completes publication and reports committed success even if cancellation races with completion. An I/O failure whose commit outcome cannot be established returns an indeterminate-outcome diagnostic containing the attempt identity. Callers must be able to reconcile that identity after reopening. An ordinary conflict guarantees no durable effects from the rejected attempt.

**TXN-12** Inject failures before staging, during staging, before the commit marker, after the marker and before in-memory publication. Reopen after each simulated crash. The visible state is exactly the old commit or the complete new commit according to the durable boundary. Commit identity permits reconciliation.

### 03.8 Retry policy and side effects

**Target** never silently replays an arbitrary user callback. A retryable conflict reports database identity, basis version, latest observed version, attempt identity and a stable conflict category. Sensitive row contents need not appear in diagnostics. Constraint failures, syntax errors, unsupported operations and cancellation are not automatically retryable.

An opt-in retry facility starts each attempt with a fresh transaction and reevaluates the entire operation. It accepts a finite attempt limit, cancellation token and bounded delay policy. Delay must be asynchronous and cancellation-aware. Exhaustion preserves the final conflict and attempt count. An execution deadline bounds all attempts together.

Callbacks used with retries must explicitly accept replay semantics. External email, file output, network requests and observer messages cannot be rolled back by the database. Applications must use idempotency keys or a transactional outbox when coordinating such effects. Commit identities and attempt identities have different purposes. A failed attempt never becomes a successful commit merely because its callback completed.

**TXN-13** Force one conflict, then allow the next attempt to proceed. Opt-in retry runs twice, returns one committed result and increments the database version once for its own successful work. Ordinary `WriteAsync` runs its callback once and propagates the conflict.

### 03.9 Savepoints and partial rollback

**Target** supports `SAVEPOINT name`, `ROLLBACK TO SAVEPOINT name` and `RELEASE SAVEPOINT name` within an explicit transaction. Savepoints capture staged catalog state, rows, indexes, relation bookkeeping, transactional sequence state, statement results and pending change notifications. They do not allocate a committed version or release the original snapshot pin.

Rolling back restores the named savepoint and discards younger savepoints while retaining the named savepoint for reuse. Releasing a savepoint discards it and younger nested savepoints while preserving staged changes. Repeated names resolve to the most recent live matching name. Unknown names fail without changing staged state. Nested transaction syntax remains invalid.

A savepoint may recover a failed statement only when statement rollback completed and the failure category permits local recovery. File corruption, lost storage ownership and indeterminate commit outcomes terminate the transaction. External effects remain outside savepoint rollback.

**TXN-14** Execute `BEGIN; INSERT INTO t VALUES (2,20); SAVEPOINT s; INSERT INTO t VALUES (3,30); ROLLBACK TO SAVEPOINT s; INSERT INTO t VALUES (4,40); RELEASE SAVEPOINT s; COMMIT;`. Keys 2 and 4 persist, key 3 is absent and one commit is published.

### 03.10 Cancellation, readers and deterministic verification

**Target** propagates cancellation through parsing, binding, scans, sorting, joins, validation, staging and retry delays at bounded work intervals. Cancellation cleanup releases private buffers and leases and never publishes aborted work. Cancelling one reader affects only that reader. Cancelling a transaction affects all work owned by that transaction after outstanding operations have joined cleanup.

Commit notifications occur after publication and identify a committed snapshot. They never expose staged state. Observer callbacks run outside publication locks. Slow observers must not block committers. Coalescing snapshot streams may skip intermediate versions only when their API explicitly permits it. A durable changefeed that promises every commit must retain enough information or report a resumable retention gap.

**TXN-15** Use task completion barriers to pause a writer after staging, cancel it, await completion and inspect state. The version, rows and notification count remain unchanged. Repeat with cancellation released immediately after the durable boundary and expect committed success with one notification.

**TXN-16** Hold a reader at version V while repeatedly committing, compacting and reclaiming newer generations. The reader completes with V's rows. A cancelled second reader releases its resources without changing the first reader or any writer outcome.

All concurrency acceptance tests must use deterministic barriers and bounded timeouts. Sleep-based timing cannot establish ordering. Run equivalent schedules for memory and file databases, including first commit, empty database, repeated reopen, simultaneous constraints and disposal during staging. Tests use TUnit through the designated test MCP server and only TUnit assertions. Documentation-only work does not imply that these target tests already exist or have passed.

## Chapter 04 Durability, storage and recovery

### 04.1 Persistence boundary and verified baseline

**Baseline** at `4285590` uses managed checkpoint serialization and immutable transaction segment files. The implementation resides in `src/ReactiveDB/DatabaseFile.cs`, `src/ReactiveDB/JournalFiles.cs`, `src/ReactiveDB/DatabaseSchema.cs`, `src/ReactiveDB/DatabaseBackup.cs` and `src/ReactiveDB/TableCheckpointCodec.cs`. A `.dbrx` extension identifies the application database file. It does not identify a paged binary format in this baseline.

The database file contains a 32 byte SHA-256 digest followed immediately by a UTF-8 JSON payload. The digest covers every payload byte and excludes the digest itself. There is no binary magic, length prefix, byte order marker, page directory or independent header checksum. A file of 32 bytes or fewer is invalid. A file longer than `Array.MaxLength` is rejected before allocation. Recovery allocates one buffer for the complete file, verifies its digest, then parses JSON and invokes registered codecs. Malformed JSON is wrapped in `InvalidDataException`. Shape and codec errors can also surface from schema reconstruction.

The current checkpoint payload has the following positional grammar. Entries retain their codec-specific shape.

```text
["ReactiveDB/Checkpoint2", databaseVersion, commitGuid, sequenceEntry, tableEntry...]
typedTableEntry = [tableName, tableVersion, rowsArray]
droppedTableWalEntry = [tableName]
```

`DatabaseSchema.Read` also accepts `ReactiveDB/1`. This earlier form omits the explicit commit identity. Recovery derives that identity from the first 16 bytes of the SHA-256 digest of the JSON root's raw text. SQL tables and views have separate encodings in `SqlTableStorage` and `SqlView`. Sequence records use a null name discriminator. These dispatch rules are part of legacy decoding and must remain isolated from future format negotiation.

The WAL is a directory named `<database>.wal`. Published segments have a twenty digit decimal version followed by `.wal`, for example `00000000000000000002.wal`. Every segment uses the same digest-plus-JSON framing as the checkpoint. Its root is `['ReactiveDB/WAL1', version, parentCommitGuid, commitGuid, entries...]`, with JSON double quoted strings in actual files. Temporary files end in a random GUID and `.tmp`, so published segment enumeration excludes them.

Opening normalizes the absolute path. A nonexistent extensionless path receives `.dbrx` unless the original path already has a WAL directory. The handle opens `<database>.lock` with exclusive file sharing and retains that lease until disposal. Lock file existence alone does not indicate a live owner. A failed open releases the lease. This baseline provides exclusive database ownership, including against a second reader opening through this API.

### 04.2 Baseline publication, replay and backup

**Baseline** `WriteAsync` captures `Current`, runs the user callback once against a private transaction, freezes a candidate snapshot and stages its bytes outside the publication lock. Version zero causes the first successful commit to create the checkpoint. Later commits create one segment each. Staging uses a unique sibling file, `CreateNew`, asynchronous write-through file options and `FlushAsync`. Under the publication lock, the implementation checks disposal, cancellation and reference identity of the captured snapshot. A stale writer receives `InvalidOperationException`. It does not automatically repeat user code.

A successful same-volume `File.Move` publishes the staged file before `Volatile.Write` publishes the snapshot and before the prior snapshot's change completion is signalled. Existing final segment files are not overwritten. Temporary cleanup runs in `finally`. A process failure between file publication and memory publication can leave a committed transaction recoverable on restart even though the caller did not observe success. Implementations and callers must preserve this acknowledgement ambiguity.

Replay sorts valid segment filenames numerically, skips versions already covered by the checkpoint and requires every subsequent version to be contiguous. A journal without a starting checkpoint is rejected. The payload version must advance by exactly one and its parent GUID must match the recovered commit GUID. Checksums and parent identity jointly prevent accidental replay of unrelated history. SQL relation restoration happens only after segment recovery. Neither a corrupt published segment nor a missing segment is silently skipped.

Checkpointing captures an immutable committed snapshot and stages its complete serialization. Under the publication lock it rejects an older candidate when a newer checkpoint has already been published by the same handle, replaces the checkpoint, and prunes segments through the captured version. Concurrent newer commits remain available for replay. Cancellation before replacement preserves the published checkpoint. Disposal releases ownership and wakes watchers. It does not itself call checkpoint.

`CHECKPOINT` and `FORCE CHECKPOINT` currently enter the same `CheckpointAsync` path and return zero affected rows. Their spelling does not establish distinct lock-wait or transaction-abort behavior in this baseline.

`DatabaseBackup.WriteAsync` serializes an explicitly supplied immutable `DatabaseSnapshot`, writes the same digest framing to a sibling staging file and publishes with a non-overwriting move. An extensionless destination receives `.dbrx`. The result is a standalone full checkpoint for the captured commit and needs no source WAL directory. Existing destination files cause failure. Snapshot backup and current-state backup are distinct caller choices. `TableStorage.SaveAsync` produces a plain JSON row array and is not a database backup or `.dbrx` checkpoint.

Relevant baseline test evidence includes `tests/ReactiveDB.Tests/JournalRoundTripTests.cs`, `JournalCorruptionTests.cs`, `JournalGuardTests.cs`, `JournalCancellationTests.cs`, `JournalReplayCancellationTests.cs`, `CheckpointBoundaryTests.cs`, `TableCheckpointCancellationTests.cs`, `SqlCheckpointTests.cs`, `BackupRestoreTests.cs`, `SnapshotBackupTests.cs` and `StorageFailureTests.cs`. Their existence and source behavior establish a testable baseline.

**Baseline** (R07) after staging, `DatabaseFile` forces the staged commit or checkpoint file to stable storage, makes the `.wal` directory durable before its first segment, renames, and forces the containing directory before `Volatile.Write`. A post-rename barrier failure throws, is not retried, leaves the snapshot unchanged and faults the handle until reopen. Checkpoint pruning starts only after the checkpoint's directory barrier. Linux uses `fsync`, macOS `F_FULLFSYNC`, and Windows `FlushFileBuffers` for both the file and its directory. A failed Windows directory open or flush prevents successful acknowledgement. `docs/durability.md` defines the acknowledgement, and `docs/power-loss-experiment.md` records Linux machine-interruption evidence. Backup, restore, path-based Parquet export and `TableStorage.SaveAsync` also stage beside their destination, flush the file, rename it and flush the containing directory. A failure after rename leaves an indeterminate outcome. Reconcile the destination before retrying.

### 04.3 Required durability contract

**Target** persistent state must include catalog metadata, committed rows, sequence state, constraints, indexes required for recovery, and identifiers needed to resume commit ordering. Recovery must reproduce one complete committed database state. It must never publish a mixture of catalog and row versions. All persistent implementation components must use pure C# compatible with Native AOT on `net10.0` and `net11.0`. Source-generated codecs or explicit binary codecs must replace reflection-dependent serialization.

| Durability policy | Successful commit acknowledgement requires | Permitted restart loss |
| --- | --- | --- |
| Strict | Data needed for replay, commit marker and required namespace changes reach the supported stable-storage barrier | No acknowledged transaction under the documented storage assumptions |
| Buffered | Complete commit records enter operating-system buffers and ordered publication completes | Recent acknowledged commits can be lost after host failure |
| Volatile | In-memory publication completes with persistence explicitly disabled | All volatile changes |

**Proposed** these policy names and defaults require API design approval. Strict is the intended persistent default. A platform unable to satisfy its required barriers must reject Strict with a capability error. It must not downgrade silently. Diagnostics must expose the requested and effective policy. Neither write-through flags nor an asynchronous stream flush alone constitute evidence of the complete Strict contract. The R07 baseline applies the Strict barrier sequence to every file-backed commit and checkpoint without a policy API. Windows fails closed when the filesystem cannot flush directory metadata. This behavior alone does not qualify a particular storage device for power loss.

**Target** cancellation has a defined final cancellable point before commit publication. Once publication starts, the operation completes its atomic protocol and reports the resulting commit identity when possible. A lost connection or process termination can still make acknowledgement uncertain. Transaction identity lookup must allow a caller to resolve a retry without replaying non-idempotent writes. Storage failures before publication preserve the prior state. Failures after durable publication must not report a definitive rollback.

### 04.4 Proposed paged file format

**Proposed** format generation 3 introduces fixed 16 KiB physical pages and copy-on-write roots. All multibyte integers are unsigned little endian unless their field explicitly states otherwise. Physical pages zero and one are independent superblock slots. Data page identifiers begin at two and map to `pageId * 16384` with checked arithmetic. Page zero remains a reserved identifier in logical references. A null reference uses the all-ones 64 bit value.

Each superblock fills one page. Its first 160 bytes contain the following layout. Remaining bytes are zero and covered by its checksum.

| Offset | Bytes | Field |
| --- | --- | --- |
| 0 | 8 | Magic `RDBRX003` |
| 8 | 2 | Major format |
| 10 | 2 | Minor format |
| 12 | 4 | Page size |
| 16 | 16 | Database identity |
| 32 | 8 | Root generation |
| 40 | 8 | Checkpoint commit sequence |
| 48 | 16 | Checkpoint commit identity |
| 64 | 8 | Catalog root page |
| 72 | 8 | Allocation root page |
| 80 | 8 | Reclamation root page |
| 88 | 8 | Durable WAL boundary |
| 96 | 8 | Required reader feature mask |
| 104 | 8 | Required writer feature mask |
| 112 | 8 | Declared file page count |
| 120 | 8 | Reserved zero |
| 128 | 32 | SHA-256 of entire superblock with these bytes zeroed |

Each data page has a 96 byte header. Offsets 0 through 7 contain magic `RDBXP003`. Offset 8 contains a two byte page kind. Offset 10 contains two byte flags. Offset 12 contains the four byte header size, initially 96. Offsets 16, 24, 32 and 40 contain eight byte page identity, allocation incarnation, creation generation and owner object identity respectively. Offsets 48 and 52 contain four byte encoded and decoded payload lengths. Offset 56 contains an eight byte next-page reference. Offset 64 contains the 32 byte page digest computed with its own bytes zeroed. The payload begins at 96. Unused bytes are zero and participate in the checksum.

Page kinds cover catalog nodes, row-group descriptors, column segments, overflow values, indexes, allocation maps and reclamation records. Kind-specific payloads begin with their own version. Unknown required kinds or flags produce an unsupported-format error before traversal. Optional ignorable metadata must explicitly declare that it cannot affect query results, constraints or recovery. Decoders must validate lengths before allocation, impose configured decoded-size limits and detect page cycles. Compression precedes page checksum calculation. Decoders verify the encoded page before decompression and enforce decoded length exactly.

**Target** columnar persistence must preserve null validity, physical type, logical type parameters, nested child boundaries and encoding metadata. Compression choice must not change SQL equality, ordering, overflow or timestamp interpretation. Large values span explicitly bounded overflow chains. References include page identity and allocation incarnation to detect reuse of a stale reference. Index and statistics pages may be rebuilt only when declared derived and validated against their owning catalog generation.

**Baseline** `DatabaseFile.CheckpointFormat3Async` publishes the opt-in allocated checkpoint profile (reader and writer feature masks `0x4`). It stores an ordered catalog directory (kind 1), bounded checkpoint JSON fragments (kind 2 with kind 4 continuations), and a persisted allocation map (kind 6) using the common page headers. The older `0x1` image-chain profile remains readable but is no longer published by the public checkpoint method. Legacy and `RDBPAGE1` remain unchanged. The [format contract](docs/paged-checkpoints.md#generation-3-checkpoint-files) specifies both encodings and checks. The allocated profile still reconstructs a materialized JSON image; binary column segments, query-time page access, binary WAL and compression remain targets.

**Baseline** the profile's superblock database identity is read from the selected, verified superblock at open, or generated once for an open database that has none. Every generation 3 checkpoint from that open database writes it, so consecutive checkpoints and reopening preserve it, and independently created databases differ. `tests/ReactiveDB.Tests/Format3IdentityTests.cs` checks the raw selected header. Preservation across legacy and paged checkpoints, backup and restore, and forks is not guaranteed. The remaining 03.1 identity, lineage and WAL semantics remain unimplemented.

### 04.5 Negotiation and compatibility

**Target** file format compatibility must be independent of package version and target framework. Opening first probes bounded bytes and selects an explicit decoder. Legacy digest-framed JSON remains readable through its legacy decoder. An unknown major version fails before any write. An unknown mandatory reader feature fails all opens. An unknown mandatory writer feature permits read-only open only when every reader requirement is supported.

A requested compatibility floor constrains every page encoding, logical type and metadata feature written. An operation requiring a newer feature fails before commit or requires an explicitly selected upgrade. Merely opening a file must not rewrite or upgrade it. Persisted culture-sensitive strings, enum ordinals, process hash codes and runtime object layouts are forbidden as format identifiers.

**Proposed** migration creates a separate sibling database with a new identity, streams a single pinned source snapshot, rebuilds derived structures, validates counts and constraints, flushes all required structures, then publishes the destination. Source replacement is a separate atomic publication step after successful validation. Low disk space, cancellation and unavailable codecs leave the source readable. In-place major upgrades are excluded until an independently reviewed recovery protocol exists. Downgrade export must reject unsupported values explicitly and identify the first unsupported object.

### 04.6 WAL, checkpoint ordering and reclamation

**Proposed** the paged engine uses a versioned binary WAL with bounded frames. Each frame carries database identity, frame length, transaction identity, parent commit identity, monotonic sequence, payload kind and checksum. A transaction ends in a commit frame containing the ordered frame count and aggregate transaction digest. WAL payloads describe catalog changes and row mutations deterministically, including assigned sequence values and generated defaults. Replay never reevaluates nondeterministic expressions or invokes external effects.

**Target** the writer appends all frames, validates complete output and executes the configured stable-storage barrier before acknowledging a Strict commit. Memory publication and reactive change signals follow commit publication. Group commit may share a barrier across complete transactions, preserving acknowledgement order and transaction boundaries. Replay stages each transaction privately and publishes it only after validating its commit marker, identity chain and constraints. Replaying the same committed boundary twice is idempotent. A partial uncommitted tail may be discarded under exclusive recovery ownership. A corrupt committed frame, checksum mismatch inside a committed transaction or gap before a later committed frame is a hard recovery error.

**Proposed** checkpoint sequence is fixed as follows.

1. Pin committed boundary C and its catalog root.
2. Allocate fresh pages and write every reachable data, allocation and reclamation page for C.
3. Flush those pages using the configured checkpoint barrier.
4. Write the inactive superblock with generation G plus one and WAL boundary C.
5. Flush the superblock and required directory metadata.
6. Publish its root to new readers.
7. Reclaim WAL through C only after the published checkpoint is durable.

**Target** startup validates both superblocks and selects the highest valid generation whose required root metadata validates. A torn unpublished candidate can fall back to the older root while replaying retained WAL. Corruption in previously committed data must produce an integrity error when encountered. Recovery must not hide arbitrary data corruption by silently selecting an older logical state. Cleanup failure after successful checkpoint publication is reported as maintenance failure and retains safe redundant WAL.

Allocation maps must distinguish reserved, allocated, retired and reusable pages. A retired page becomes reusable only when no active snapshot, backup, checkpoint or retained recovery root can reference its incarnation. Epoch tracking must include long-running readers. A failed transaction releases unpublished allocations without publishing them as live. Allocation metadata itself follows copy-on-write publication and cannot depend on an in-memory free list for correctness. Reclamation must detect double allocation, overlapping extents and references outside the declared file bounds.

**Baseline** allocated generation-3 checkpoints retain the prior valid root and prune WAL1 only through that root's checkpoint boundary. They reuse unchanged fragments and only write into free pages or append before the alternating slot publication. A reachable page in either valid on-disk root is never reusable in the pending update. Snapshots and backups use materialized state, so they do not hold page incarnations. Reclamation reuses holes without shrinking the published file. The [checkpoint drills](docs/paged-checkpoints.md#recovery-and-scale-drills) exercise process termination at the publication boundaries and measure reuse on a 256 MiB dataset. This does not claim the cross-platform Strict durability contract.

**Target** compaction exposes estimated reclaimable bytes and pinned bytes. It may relocate live pages while readers retain old roots. File truncation applies only to a contiguous free suffix unreachable from all recovery roots. Disk-full conditions during compaction preserve the previous root and keep the database reopenable. Storage quotas include temporary checkpoint space, WAL, overflow values and backup staging.

### 04.7 Locks, backups and operational limits

**Target** writable ownership remains one coordinated writer process per local database unless a separately specified server protocol provides coordination. Read-only multi-process access requires a stable generation protocol and shared lease that prevents unsafe truncation and format replacement. Filesystem aliases, case normalization, symbolic links and hard links must not permit independent writer ownership of the same underlying file. Lease errors identify the database and access mode without deleting another owner's lock file.

Checkpoint lock acquisition must be cancellable and follow a documented lock order. A normal checkpoint must either obtain its required safe boundary or report that active work blocks it. A forced checkpoint may wait for that boundary. It must not abort user transactions implicitly. Locks must never remain held while invoking user codecs, subscriber callbacks or arbitrary user transaction delegates. Backup pin release and cancellation cleanup must run on every exit path.

Backup must capture one database identity, commit identity and format version. A standalone backup includes all required data and catalog objects and excludes uncommitted transactions. Its manifest records checksums, lengths, required feature bits and compatibility floor. Publication occurs only after independent validation of the complete staged output. Restore validates framing, integrity, resource limits and schema dependencies before replacing a destination. Overwrite requires an explicit restore option and exclusive destination ownership.

**Proposed** incremental backups identify a validated base backup and include all changed pages and metadata through a selected commit. Every chain link includes base identity and content digest. Missing, reordered or substituted links fail validation. Retention cannot remove a base needed by a retained incremental chain. Point-in-time recovery requires an explicitly retained complete WAL interval and reports available commit boundaries. Time selection resolves against recorded commit metadata and never implies recovery between atomic transactions.

### 04.8 Acceptance criteria

**Target** all criteria run through the TUnit MCP test route with TUnit assertions. Crash cases use a controlled child process and instrumented I/O fault boundaries. Hardware power-loss qualification is a separate activity requiring stated operating system, filesystem, device and cache assumptions.

- **STORAGE-01** Write a legacy checkpoint and two valid segments, reopen and compare every table, sequence, database version and commit identity. Delete the middle segment and expect a recovery integrity failure with no published snapshot.
- **STORAGE-02** Flip one payload byte, truncate the digest to 31 bytes and append malformed JSON with a recomputed digest in separate fixtures. Expect rejection before any user codec executes for checksum failures and a parse integrity failure for malformed JSON.
- **STORAGE-03** Start two writes from the same baseline and let both finish staging. Publish one, then release the other. Expect one committed version, one conflict and exactly one callback invocation per writer.
- **STORAGE-04** Cancel after row N in checkpoint serialization. Reopen the prior destination and expect its previous identity and rows. Verify no newly published checkpoint and no orphaned owned staging file.
- **STORAGE-05** Capture version C, commit C plus one, then finish checkpoint C. Reopen and expect C plus one recovered from its retained segment. Finish a newer checkpoint before an older staged checkpoint and verify the older candidate cannot replace it.
- **STORAGE-06** Back up a captured snapshot, advance the source, delete the backup's nonexistent WAL dependency from the fixture setup and reopen only the backup file. Expect exactly the captured commit. Repeat against an existing destination and expect unchanged destination bytes.
- **STORAGE-07** Execute `CREATE TABLE durable_items(id INTEGER PRIMARY KEY)` and `INSERT INTO durable_items VALUES (1)` in a persistent database. Terminate after successful Strict acknowledgement, reopen and run `SELECT count(*) FROM durable_items`. Expect `1` under the supported crash-test model.
- **STORAGE-08** Inject failure after each page write, barrier, superblock write and WAL cleanup step. Restart must return the preceding committed state or the newly committed state allowed by the publication boundary. It must never return partial rows or an incoherent catalog.
- **STORAGE-09** Hold snapshot C while deleting its rows and running compaction. Verify C remains readable, its pages are pinned and their incarnations are not reused. Release C, compact again and verify eligible pages become reusable.
- **STORAGE-10** Construct a page with valid checksum but invalid decoded length, out-of-range reference, cyclic overflow chain or unknown required kind. Expect bounded integrity or unsupported-format errors without unbounded allocation or traversal.
- **STORAGE-11** Corrupt the inactive unpublished superblock and expect recovery from the committed root. Corrupt a committed data page and expect an integrity error identifying its page and generation without silently losing acknowledged commits.
- **STORAGE-12** Run writer ownership tests in separate processes using canonical paths and supported aliases. Expect one owner. Dispose it and verify the second process can acquire ownership while the sidecar still exists.
- **STORAGE-13** Produce files on both target frameworks using the same compatibility floor and open each on the other framework in Native AOT test executables. Expect equal logical results and supported format metadata. `scripts/CrossFrameworkStorage.cs` covers legacy, `RDBPAGE1`, and allocated `RDBRX003` checkpoints with committed WAL in both directions; see [cross-framework storage exchange](docs/cross-framework-storage.md) for its limits.
- **STORAGE-14** Migrate a legacy fixture containing typed rows, SQL rows, views, nested values and sequences. Inject cancellation and disk-full failures before publication. Expect original bytes unchanged. Successful migration must preserve logical contents and validate all constraints.
- **STORAGE-15** Restore an incremental chain with a missing base, a substituted database identity and a checksum failure in separate cases. Expect validation failure before destination publication. A complete chain must restore exactly its terminal commit.
- **STORAGE-16** Force checkpoint cleanup to fail after durable root publication. Expect the new root to remain recoverable, redundant WAL to remain safe and maintenance diagnostics to distinguish cleanup failure from transaction rollback.

## Chapter 05 SQL front end and statement execution

### 05.1 Contract and verified starting point

**Baseline** at `4285590` includes SQL text handling distributed across statement and expression components. `src/ReactiveDB/SqlComments.cs` scans quoted strings and names, removes line comments and nested block comments, and rejects unterminated block comments. `tests/ReactiveDB.Tests/SqlCommentsTests.cs` verifies nested comments, token boundaries, quoted comment markers, and normalization offsets. `src/ReactiveDB/SqlScope.cs` normalizes comments before constructing scoped query execution and captures physical inputs. `src/ReactiveDB/SqlExpression.cs` and `src/ReactiveDB/SqlLiteralReader.cs` provide expression and literal processing. `tests/ReactiveDB.Tests/SqlLiteralTests.cs` demonstrates integer, long, decimal, string, boolean, and null projections. These observations establish existing behavior only for the inspected paths. They do not establish a complete tokenizer, formal grammar, prepared statement protocol, or uniform diagnostic contract.

**Target** defines one SQL language service shared by read, write, catalog, prepared execution, explain, and reactive subscription entry points. A statement accepted through one entry point shall have the same lexical and binding interpretation through every other applicable entry point. Language processing shall be pure managed C# and work under Native AOT on both target frameworks. Runtime code generation, reflection-based discovery of grammar productions, and loading a native parser are prohibited.

**Proposed** implementation uses a span-based scanner, immutable syntax nodes, an explicit binder, and executable bound nodes. This is an implementation choice requiring review. The observable requirements below apply regardless of the internal representation.

### 05.2 Input text and token boundaries

**Target** accepts .NET strings and maintains source locations in original UTF-16 code units. Public diagnostics additionally report one-based line and column, with CRLF counted as one line break. A supplementary Unicode scalar occupies two UTF-16 units. No source transformation may silently change diagnostic offsets. A leading byte-order mark is accepted as trivia. An embedded zero character, invalid surrogate sequence, or prohibited control character produces a lexical error at its position. String values may contain valid control characters when permitted by the literal form.

The scanner shall emit token kind, original span, decoded value where applicable, and trivia boundaries. Whitespace and comments separate tokens. Removing a comment must never combine two identifiers or operators. Tokenization uses longest legal token recognition outside quoted regions. Keywords are recognized after an identifier has been scanned completely, so `selection` cannot become `SELECT` followed by a suffix.

Line comments begin with `--` and extend through the next line break or input end. Block comments begin with `/*`, end with the matching `*/`, and allow nesting with a bounded nesting counter. Comments may occur wherever whitespace is legal. Comment-looking text inside strings, quoted identifiers, and dollar strings remains data. Unterminated block comments identify their unmatched opening delimiter. Scanner resource limits shall produce a controlled error before counter overflow or excessive allocation.

The parser shall consume the entire statement. Trailing garbage is an error even when a valid prefix exists. End-of-input is a distinct token and carries a zero-width span at the original input length.

**Table creation and group detection.** After comment normalization and name binding, recognize a complete `CREATE [OR REPLACE] TABLE [IF NOT EXISTS]` declaration or `AS` query before opening the destination. Keep the source body intact for the schema or query binder. Reject an extra unquoted statement separator and incomplete string delimiters even when an existing table would make creation a no-op. A request for a returning projection cannot enter this path. Keep the existing object visible to a replacement query until its new table is ready.

During projection analysis, inspect unquoted opening parentheses and look up the immediately preceding complete identifier in the aggregate registry. Include grouping and ordered-set functions. Skip quoted names and strings with doubled delimiters. An aggregate nested in a scalar argument must still trigger grouping. A name suffix such as `discount` must not trigger `count`. Both boundary checks should run in linear time without constructing a new matcher on first use.

### 05.3 Names, keywords, and normalization

**Target** recognizes unquoted names beginning with a letter, underscore, or allowed non-ASCII identifier character, followed by identifier characters, digits, or dollar characters. A leading digit belongs to numeric token processing. Reserved words require quoting in identifier positions. Contextual keywords remain legal names outside the productions that give them meaning. A versioned keyword inventory shall identify reserved, unreserved, type, and function-name categories and power catalog introspection.

Double quotes delimit names. A doubled double quote represents one embedded quote. Empty quoted names shall receive a deterministic invalid-identifier error. Quoted names may contain spaces, punctuation, keywords, and supplementary characters. A dot inside quotes belongs to the name. Qualification dots outside quotes separate catalog, schema, relation, or member components according to the bound expression category.

Identifier comparison shall use ASCII case-insensitive matching for ASCII letters and preserve non-ASCII characters without culture-dependent folding. Quoting preserves spelling and permits special characters while retaining the same identifier comparison rule. Original spelling is retained for metadata and result headings. No Unicode normalization shall collapse distinct names. String comparison follows its own type and collation rules.

`"A.B"` is one name. `"A"."B"` is two components. `"Ä"` and `"ä"` remain distinct under the default identifier policy. Session settings affecting name preservation apply at statement boundaries and must participate in parser or binder cache keys.

**Proposed** backtick-delimited names may be offered only under an explicitly versioned dialect capability. Their default acceptance is undecided and must not be inferred from ordinary double-quote support.

### 05.4 Literal forms

**Target** separates lexical spelling from contextual SQL type inference. Literal nodes retain their exact spelling and a checked, culture-independent value representation. Numeric parsing shall never depend on process locale.

| Form | Required interpretation |
| --- | --- |
| `NULL` | Untyped null until contextual binding assigns a type |
| `TRUE`, `FALSE` | Boolean literals |
| `42`, `2147483648` | Exact integer literals with checked widening during binding |
| `12.50`, `.5`, `5.` | Decimal numeric spellings preserving lexical precision information |
| `1e3`, `1.25E-2` | Exponent numeric spellings with checked exponent parsing |
| `'it''s'` | String with doubled quote decoding |
| `E'a\nb'` | Escape string with documented backslash escapes |
| `$$a'b$$`, `$tag$a'b$tag$` | Dollar-quoted string with exact matching delimiter |
| `DATE '2026-12-17'` | Typed literal delegated to the relevant type converter |
| `INTERVAL '2 days'` | Interval literal with type-specific validation |
| `NULL::INTEGER` | Null explicitly assigned an integer type |

Ordinary strings preserve backslashes. Escape strings support escaped quote, backslash, newline, carriage return, tab, hexadecimal escapes, and Unicode escapes with strict digit counts and scalar validation. Invalid escape sequences fail at the escape span. Dollar-quote tags are case-sensitive, cannot begin with a digit, and are recognized before dollar parameter tokens when a complete opening delimiter is present. Dollar strings do not decode doubled quotes or backslashes.

Adjacent single-quoted string literals separated by whitespace containing a newline concatenate as one string expression. Adjacent strings on the same line require an operator or produce a syntax error. Comment trivia containing a newline satisfies the newline condition. Typed literal prefixes apply only where the grammar permits them, preventing ordinary function calls or column names from being captured accidentally.

Numeric underscores are permitted only between digits, including exponent digits. Leading, trailing, and repeated separators fail. Hexadecimal and binary integer conversion through string casts shall follow the type chapter. Whether direct radix-prefixed numeric tokens are accepted shall be recorded in the dialect capability inventory before implementation. A unary sign is an operator, allowing the minimum signed integer to bind without prematurely overflowing its positive magnitude. Nonfinite floating values are obtained through typed conversion with explicit rules and do not become ordinary bare identifiers.

### 05.5 Expression grammar and operator binding

**Target** defines precedence in a grammar table used by the parser and exposed in language documentation. The following tiers run from strongest to weakest. Operators in a tier associate left unless its production states otherwise.

| Tier | Syntax families | Binding requirement |
| --- | --- | --- |
| 1 | Parentheses, calls, member access, indexing, slicing | Preserve explicit grouping and resolve postfix chains in order |
| 2 | Postfix casts `::` | Bind to the preceding expression |
| 3 | Unary `+`, `-`, bit complement | Bind one scalar operand |
| 4 | Exponentiation | Preserve the dialect's left-associative exponent chain |
| 5 | `*`, `/`, `//`, `%` | Numeric overload selection |
| 6 | `+`, `-` | Numeric or temporal overload selection |
| 7 | Concatenation, shifts, bitwise families | Follow a versioned exact operator subtable |
| 8 | Comparisons, membership, ranges, patterns, null predicates | Produce boolean or nullable boolean |
| 9 | `NOT` | Applies to a complete predicate |
| 10 | `AND` | Three-valued conjunction |
| 11 | `OR` | Three-valued disjunction |

The exact subordering of concatenation, bitwise, JSON extraction, and extension-defined operators requires explicit conformance fixtures before release. Unknown operator sequences must fail visibly. The scanner must distinguish `->` and `->>` from minus, greater-than, and lambda syntax using grammar context. JSON extraction precedence must be covered by fixtures using explicit parentheses and unparenthesized forms.

`BETWEEN` consumes its internal `AND` as part of the predicate. `NOT BETWEEN`, `NOT IN`, `NOT LIKE`, and related negated predicates are grammar productions. `IS NULL`, `IS NOT NULL`, `IS DISTINCT FROM`, and `IS NOT DISTINCT FROM` have explicit nodes. `CASE`, `CAST`, `TRY_CAST`, tuple construction, subqueries, lambda expressions, star expansion, and named arguments have dedicated productions and cannot be reconstructed by textual replacement. A comparison chain shall either have a defined grammar interpretation or fail with a parenthesization diagnostic.

### 05.6 Null truth and evaluation guarantees

**Target** represents SQL unknown as nullable boolean. `NOT NULL` yields null. `FALSE AND NULL` yields false, `TRUE AND NULL` yields null, `TRUE OR NULL` yields true, and `FALSE OR NULL` yields null. A filter retains only true. Null comparisons yield unknown except for the explicit null-safe predicates. `NULL IS NULL` is true and `NULL IS DISTINCT FROM NULL` is false.

`IN` is true if an equality match exists. It is unknown when no match exists and at least one comparison is unknown. Otherwise it is false. `NOT IN` negates that three-valued result. Empty membership subqueries yield false for `IN` and true for `NOT IN`, including a null left operand. `BETWEEN` follows its constituent comparisons and three-valued conjunction.

The language shall not promise left-to-right evaluation of arbitrary boolean operands. Rewrites must preserve observable behavior for volatile functions and side effects according to their registered volatility contract. `CASE` and coalescing forms evaluate only the branch needed for each row at execution, subject to separately documented constant-binding errors. Type checking still visits unreachable branches. A missing function in an unreachable branch remains a binding error.

### 05.7 Parsing, binding, and namespaces

**Target** parsing produces syntax without reading table data or executing functions. Binding resolves objects against one statement catalog snapshot, assigns types and nullability, expands stars, selects overloads, validates aggregate and window placement, and records dependencies. Execution begins only after successful binding of the statement. Errors in late projections cannot leave partially executed writes from that statement.

Scopes form explicit parent relationships. A local relation alias hides the underlying relation name in that query block. Unqualified columns search the innermost eligible relational scope first. Multiple matches in the same eligible scope produce ambiguity. A correlated reference searches outward only when correlation is permitted. A derived table receives access to preceding sources only through the language's lateral rules. CTE names belong to the query scope and shadow catalog relations according to query grammar. Recursive self-reference has a dedicated binding environment.

Catalog and schema resolution shall use the current catalog, current schema, temporary namespace, and configured search path in a documented deterministic order. Explicit qualification bypasses irrelevant search-path entries. Search-path changes invalidate affected cached bindings. Function, relation, type, sequence, window, lambda parameter, and prepared statement namespaces are distinct where their syntax allows distinction. Struct member lookup begins only after resolving the expression to its left. Qualified column lookup must not guess between a table and a struct silently.

Projection aliases follow clause-specific visibility rules. Reusable select aliases, filtering aliases, grouping aliases, and ordering aliases shall be bound through dedicated lookup policies with collision tests. No alias may recursively resolve to itself. Duplicate output headings shall retain ordinal identity internally and use a deterministic deduplication policy only at API boundaries requiring unique dictionary keys.

### 05.8 Prepared parameters and variables

**Target** supports `PREPARE name AS statement`, optional declared parameter types, `EXECUTE`, and both `DEALLOCATE name` and `DEALLOCATE PREPARE name`. Parameter tokens support `?`, `$1`, and `$name`. Anonymous parameters receive one-based occurrence indexes. Repeated numbered or named tokens share one value and one inferred type. Parameter values never become SQL source, identifiers, keywords, or statement delimiters.

The binder unifies constraints from every occurrence and reports incompatible uses before execution. Declared parameter types constrain implicit conversion. A null parameter retains its declared or inferred type. An unconstrained null parameter requiring a concrete overload produces an inference error with a cast suggestion. Missing arguments, excess arguments, duplicate named arguments, invalid indexes, and mixed incompatible addressing modes produce deterministic errors. Parameter metadata includes ordinal, optional name, inferred type, nullability, and source occurrences.

Prepared handles belong to the session and retain immutable syntax plus dependency information. Each execution owns its parameter buffer and cancellation state. Concurrent executions cannot overwrite one another's values. Catalog changes trigger dependency validation and safe rebinding before execution. A cached physical plan must not preserve values, permissions, transaction snapshots, or clocks from a previous execution. Deallocation prevents new executions and permits already-started executions to finish according to session disposal rules.

`SET VARIABLE name = expression`, `getvariable('name')`, and `RESET VARIABLE name` operate on session state. Variable expressions are evaluated once when the statement executes. A failed assignment preserves the previous value. An absent variable reads as null through `getvariable`. Variables do not expand into SQL text. Variables used where binding requires a constant participate in cache invalidation.

**Proposed** filling omitted named parameters from same-named session variables is a versioned capability requiring an explicit release decision. If enabled, resolution occurs at each execution, explicit arguments win, and positional parameters never consult variables.

### 05.9 Batching, cancellation, and diagnostics

**Target** splits batches only at top-level semicolon tokens. Semicolons inside any quoted form or comment are data. Empty statements and trailing separators produce no result. Each nonempty statement receives a stable batch ordinal. All lexical and syntactic structure is validated before execution starts. Catalog binding occurs in execution order so later statements can refer to objects created earlier in the batch.

Batch results preserve statement order and expose each statement's result schema, affected-row information, completion status, and diagnostics. Failure stops subsequent execution by default. Transaction atomicity follows the surrounding transaction contract. A parse error executes nothing. A later binding or execution error may follow successful earlier statements when the caller selected independent statement transactions. The API must expose that distinction explicitly.

Cancellation is checked during scanning, parsing, binding, and execution using bounded work intervals. Cancellation before a statement starts prevents its effects. Statement cleanup releases temporary buffers and subscriptions. Query enumeration must preserve the already-bound interpretation and snapshot rules. Reactive re-evaluation must execute bound nodes with updated data under the subscription contract, without reparsing source for every change.

Diagnostics include category, stable code, message, original source span, statement ordinal, and optional related spans and hint. Categories distinguish lexical, syntax, binding, catalog, conversion, constraint, resource-limit, cancellation, and execution errors. Malformed input must never leak an index exception, stack overflow, regex timeout, or internal implementation type. Diagnostic formatting must redact bound values by default. Full SQL text is optional telemetry because literals may contain confidential data.

### 05.10 Acceptance criteria

**Target** acceptance examples run through every applicable public SQL entry point. Tests shall use TUnit assertions and run through the configured test MCP service. These examples specify required outcomes and do not claim existing coverage.

- **SQLFRONT-01** `SELECT/* a /* b */ c */1 AS x -- tail` returns one row with `x = 1`. `SELECT 1 /*` produces an unterminated-comment error at the opening slash.
- **SQLFRONT-02** `SELECT '--/*;*/' AS x` returns the exact seven-character value. No batch separator or comment is recognized inside the literal.
- **SQLFRONT-03** `SELECT 'it''s' AS x, E'a\nb' AS y, $$c;d$$ AS z` returns `it's`, a string containing one newline, and `c;d`.
- **SQLFRONT-04** `SELECT 'a'` followed by a newline and `'b' AS x` returns `ab`. `SELECT 'a' 'b'` receives a syntax error under the adjacent-literal rule.
- **SQLFRONT-05** `SELECT 1_000 + 2 AS x` returns `1002`. `SELECT 1__000` fails at the malformed numeric token. Parsing remains identical under English and French process cultures.
- **SQLFRONT-06** `SELECT 1 AS "a.b", 2 AS "a""b"` exposes headings `a.b` and `a"b`. Quoted dots do not create qualification components.
- **SQLFRONT-07** `SELECT 1 + 2 * 3 AS x, (1 + 2) * 3 AS y` returns `7` and `9`. `SELECT NOT 1 = 1 OR TRUE AS x` returns true.
- **SQLFRONT-08** `SELECT FALSE AND NULL AS a, TRUE OR NULL AS b, NOT NULL AS c` returns false, true, and null. `SELECT 1 WHERE NULL` returns no rows.
- **SQLFRONT-09** `SELECT 2 IN (1, NULL) AS a, NULL IS DISTINCT FROM NULL AS b` returns null and false.
- **SQLFRONT-10** With two sources each exposing `id`, an unqualified `id` produces an ambiguity error listing both candidates. An explicitly qualified reference resolves deterministically.
- **SQLFRONT-11** `PREPARE p(INTEGER) AS SELECT $1 + $1 AS x; EXECUTE p(21); DEALLOCATE PREPARE p;` produces `42` for the execution. A later `EXECUTE p(1)` reports an unknown prepared statement.
- **SQLFRONT-12** A bound string value `x'; SELECT 999; --` supplied to `SELECT $1 AS x` returns that exact string in one row and executes one statement.
- **SQLFRONT-13** `SET VARIABLE n = 7; SELECT getvariable('n') AS x; RESET VARIABLE n; SELECT getvariable('n') AS x;` returns `7` and null in the two query results.
- **SQLFRONT-14** `SELECT ';' AS x; SELECT 2 AS y;;` yields two ordered results. `SELECT 1; SELECT (` produces a syntax error and executes neither query.
- **SQLFRONT-15** A syntax error after a supplementary Unicode character reports a correct original UTF-16 span and one-based line location. CRLF and LF versions point to the same logical line.
- **SQLFRONT-16** Exhausting token, nesting, literal-size, or parameter-count limits produces a stable resource diagnostic. The session remains usable for `SELECT 1` afterward.
- **SQLFRONT-17** Two concurrent executions of a prepared `SELECT $1 AS x` with values `10` and `20` return their own values under repeated scheduling and cancellation interleavings.

## Chapter 06 Schemas, catalog objects and DDL

### 06.1 Scope and verified starting point

**Baseline** at `4285590` includes SQL table alteration implemented through private replacement table versions in `src/ReactiveDB/SqlSchemaChange.cs`. Metadata edits rebind layouts, required-column changes validate existing values, and row rewrites reconstruct indexes before returning a replacement. `tests/ReactiveDB.Tests/SqlIndexTests.cs` verifies conditional index creation, case-insensitive index-name collisions, and preservation of the published snapshot after a failed unique-index build. `tests/ReactiveDB.Tests/SqlSequenceOptionsTests.cs` verifies option rejection, descending counters, overflow-safe cycling and snapshot-visible sequence state. Additional baseline coverage exists in `tests/ReactiveDB.Tests/SqlAlterTests.cs`, `tests/ReactiveDB.Tests/SqlViewTests.cs`, `tests/ReactiveDB.Tests/SqlInsertDefaultTests.cs` and their file persistence counterparts. These files establish a starting point, not completion of the target below.

**Target** covers creation, binding, alteration, deletion and recovery of catalog objects. Every accepted definition must work through the pure C# execution pipeline under Native AOT on both target frameworks. Persistent definitions belong to the owning `.dbrx` database. Session configuration and temporary definitions do not become persistent catalog entries.

### 06.2 Catalog identity and name resolution

**Target** assigns stable internal identifiers to databases, schemas, tables, columns, constraints, indexes, views, sequences, macros and user-defined types. Renaming changes a display name and lookup entry without changing identity. Persisted expressions retain resolved identities and their original SQL representation. Reopening a database must not accidentally bind a dependency to an unrelated object that reused a dropped name.

Identifiers follow the SQL frontend identifier rules consistently across every object kind. Preserve spelling for display while using invariant identifier comparison for lookup. Reject duplicate column names after normalization. Separate namespaces must be explicit, including the shared relation namespace for tables and views and the routine overload namespace for macros. A table and view cannot have the same qualified relation name.

Support `catalog.schema.object`, `schema.object` and unqualified names. Resolution evaluates explicit qualification first, then the ordered session search path, including the session temporary namespace where appropriate. A missing explicitly named schema is an error rather than an instruction to search elsewhere. Store search-path components as parsed identifiers, preserving quoted dots and commas. Do not split SQL identifiers with string operations.

Support `USE catalog`, `USE catalog.schema`, `SET schema = 'schema'` and `SET search_path = 'schema1,schema2'`. Changing the path affects subsequent binding and does not rebind already prepared statements or existing view dependencies. Creation without an explicit schema selects the active creation schema. Read lookup and creation placement must have separately specified rules so that an object found later in the path does not silently choose where a new object is stored.

System catalogs and reserved internal schemas reject user DDL. Catalog lookup failures distinguish unknown catalog, unknown schema and unknown object. Diagnostics include the failing identifier and operation without leaking unrelated file paths.

### 06.3 Database attachment and schemas

**Implemented subset.** [DatabaseConnection](docs/Attachments.md) provides connection-local aliases for borrowed handles, in-memory catalogs and host-authorized local files. Queries can join committed snapshots across catalogs. Writes use a single target. Cross-database atomic commits and switching the primary catalog with `USE` remain outside this subset.

**Target** supports the following forms.

```sql
ATTACH 'warehouse.dbrx' AS warehouse;
ATTACH 'archive.dbrx' AS archive (READ_ONLY);
ATTACH ':memory:' AS scratch;
DETACH archive;
CREATE SCHEMA warehouse.reporting;
CREATE SCHEMA IF NOT EXISTS warehouse.reporting;
DROP SCHEMA warehouse.reporting RESTRICT;
DROP SCHEMA warehouse.reporting CASCADE;
```

Attachment opens and validates a database before publishing its alias. Failed header validation, incompatible format versions, file locking, cancellation or authorization must leave the connection attachment map unchanged. Alias collisions fail before a second visible attachment appears. Resolve file identity using the storage layer so alternate spellings of the same file cannot evade locking rules. Attachments are connection resources and must be explicitly recreated in a new session. Persistent cross-catalog dependencies require a defined durable identity mapping and must be rejected until such mapping is implemented.

A read-only attachment permits queries and session-local objects but rejects persistent writes, DDL, sequence advancement and checkpoint operations targeting that database. Detachment must reject unresolved active transaction work and pinned resources that cannot remain valid independently. Detaching the active default database requires selecting a valid replacement first. Detachment releases resources only after removing future name resolution access atomically. Existing query snapshots either retain a safe reference-counted storage lease or cause a deterministic busy error before detachment.

Schema creation initializes an empty namespace. `IF NOT EXISTS` suppresses only an existing compatible schema-name conflict. It must not suppress invalid qualification, inaccessible storage or invalid syntax. `RESTRICT` rejects a nonempty schema. `CASCADE` enumerates the dependency closure and removes it in one catalog transaction. Built-in schemas cannot be removed.

**Proposed** uses a connection-owned attachment registry and immutable per-database catalog roots. Transactions that modify multiple attached databases require an explicit coordinator design. Until a durable coordinator exists, reject a second persistent write target before it performs any mutation. Read joins across attached databases remain permitted.

### 06.4 Table definitions and CTAS

**Target** supports ordinary and temporary tables, conditional creation, replacement and CTAS.

```sql
CREATE TABLE ledger (
    id BIGINT PRIMARY KEY,
    amount DECIMAL(18,2) DEFAULT 0 NOT NULL,
    note VARCHAR,
    CHECK (amount >= 0)
);
CREATE TABLE IF NOT EXISTS empty_copy AS SELECT * FROM ledger LIMIT 0;
CREATE OR REPLACE TABLE totals AS SELECT sum(amount) AS amount FROM ledger;
CREATE TEMP TABLE working AS SELECT * FROM ledger;
```

Bind every declared type, default, generated expression and constraint before publication. Validate duplicate columns, duplicate constraint names, unknown referenced columns, unsupported expressions and contradictory declarations. A table requires a valid row layout even when empty. User columns that overlap hidden row identifiers follow the SQL identifier contract and cannot silently replace engine metadata.

CTAS derives ordered column names and logical types from its bound query. An explicit CTAS column-name list must match projection arity. Duplicate output names follow the query output-name normalization rule and must be persisted deterministically. CTAS copies query results and inferred schema only. It does not inherit source defaults, constraints, generated expressions, indexes or ownership. A zero-row query still creates a fully typed table. Table constraints cannot be attached to CTAS syntax unless a separately supported grammar production defines their meaning.

CTAS executes against a fixed input snapshot, accumulates private rows and indexes, then publishes one completed table. Failure during expression evaluation, input reading, cancellation or durable writing leaves no visible partial table. `CREATE OR REPLACE` retains the old object until the replacement is fully validated. Replacement must validate dependents and cannot emulate an externally visible drop followed by create. A conditional existing-table no-op must not execute the CTAS source query or its side effects after the conflict has been resolved.

Temporary tables live in a connection-owned temporary catalog and disappear when that connection closes. They may shadow persistent tables for unqualified resolution. Explicit persistent qualification remains available. Temporary contents may spill through the storage resource policy, but spill files must never become recovery-visible persistent tables. A persistent view cannot depend on a temporary relation. Temporary object creation and removal participate in statement and transaction rollback.

### 06.5 Defaults and generated columns

**Target** binds defaults to the declared column type and evaluates them for each inserted row that omits the column or explicitly uses `DEFAULT`. Explicit `NULL` remains null and is checked against nullability. Defaults may include permitted volatile expressions and sequence calls, whose evaluation order must follow the statement execution contract. Defaults cannot reference another column in the new row. Altering a default changes future writes and does not rewrite stored rows.

Generated columns use `name [type] GENERATED ALWAYS AS (expression) [VIRTUAL]`. An omitted type is inferred. Explicit types impose checked conversion. Reject cycles through generated columns, unknown references, aggregates, windows, subqueries and expressions with prohibited side effects. Build a dependency graph and evaluate in topological order. Explicit insertion into a generated column fails unless the accepted syntax supplies `DEFAULT` with defined generated-column behavior. An update to any dependency changes the generated value in the same row version.

Virtual columns store their expression and dependencies rather than a second persistent value. They must produce the same result in projection, filtering, sorting and recovery. Accepting stored generated columns requires a separate storage contract specifying materialization, updates, recovery and format compatibility. Until that contract exists, `STORED` must fail clearly and cannot be treated as `VIRTUAL`.

### 06.6 Integrity constraints

**Target** supports named and unnamed `NOT NULL`, `CHECK`, `UNIQUE`, primary-key and foreign-key constraints in column and table forms. A primary key implies non-nullability and uniqueness, supports composite keys and occurs at most once per table. Multiple unique constraints are permitted. Nulls in ordinary unique constraints do not conflict with each other. Composite key equality uses the same typed comparison and collation rules during insertion, lookup, alteration, index rebuilding and recovery.

A check constraint fails only when its expression evaluates to false. Null satisfies the check unless another constraint rejects it. Check expressions bind to the affected row and reject subqueries, aggregates and side-effecting routines. Constraint evaluation errors remain errors and must not be converted into false or null. Constraint names are stable metadata and appear in violation diagnostics where available.

A foreign key references an existing compatible primary or unique key with matching arity and supported type comparisons. Each non-null referencing key must find a referenced row in the applicable transaction view. The default composite-key null rule permits a row when any referencing component is null. Parent deletion and referenced-key updates use `NO ACTION` or `RESTRICT` semantics supported by the grammar. Unsupported cascading actions, deferred checking and match modes must fail at definition time. Self-reference and mutually dependent table definitions require explicit support with transaction-visible validation, otherwise creation must reject them deterministically.

Validate the final statement candidate state before publication. A failed multirow insert, update or delete restores all rows, indexes and transactional sequence effects covered by the transaction contract. Concurrent writers cannot both commit duplicate keys or commit an orphan through independently successful checks. Constraint validation must therefore participate in conflict detection, not merely scan an old snapshot.

Adding a supported constraint to an existing table validates all visible rows before publishing metadata. Dropping an index that supplies a required constraint must fail unless the constraint operation removes or replaces that dependency atomically.

### 06.7 Indexes

**Baseline** standalone ordinary and unique index behavior is exercised by `tests/ReactiveDB.Tests/SqlIndexTests.cs`, with durable coverage in `tests/ReactiveDB.Tests/SqlIndexFileTests.cs`.

**Target** supports `CREATE [UNIQUE] INDEX [IF NOT EXISTS] name ON table (expression, ...)` and `DROP INDEX [IF EXISTS] name`. Initial column-index support must expand to deterministic scalar expression keys where the expression binder and persistent format can preserve their meaning. Reject unsupported index methods, predicates, collations and included-column syntax rather than ignoring them. Index names use the owning schema namespace. Qualification must not permit an index to be placed in a different persistent catalog from its table.

Build an index from a consistent table version into private structures. A unique build validates existing data before publication. Updates maintain every affected index in the same candidate version as row changes. Cancellation and allocation failures dispose private structures. An ordinary index may affect planning and performance but cannot change query results, null semantics or ordering guarantees. Unique indexes remain enforceable when an optimizer chooses a full scan.

Persist definitions and sufficient recovery information to reconstruct consistent structures. Recovery validates structural integrity and must not silently ignore uniqueness violations. Rebuilding an index must preserve its catalog identity where dependents refer to it. Constraint-owned indexes and explicitly created indexes must be distinguishable in metadata and deletion rules.

### 06.8 ALTER, DROP and dependency handling

**Target** supports table rename, column rename, add column, drop column, change column type with optional `USING`, set or drop default, and set or drop `NOT NULL`. Each operation is transactional. Adding a column populates existing rows according to its default or null value and validates resulting constraints. Type changes evaluate `USING` against each original row and validate every converted value and affected constraint. Failed conversion leaves both metadata and rows intact.

Dropping a column checks generated expressions, checks, keys, indexes, views and other bound expressions. `RESTRICT` rejects dependencies. `CASCADE`, where supported, removes the explicitly defined dependency closure. It must not leave a partial composite index or constraint with changed meaning. Reject removing the final user column unless zero-column tables have a defined execution and persistence representation.

Renaming a column updates structured bound references and rendered metadata without text substitution. Quoted identifiers, string constants and unrelated columns sharing text remain unchanged. Views and prepared statements whose dependencies cannot be updated safely become explicitly invalid or cause the rename to fail according to the dependency policy. Never execute a cached plan using an obsolete ordinal against a new layout.

Support `DROP TABLE`, `DROP VIEW`, `DROP SEQUENCE`, `DROP MACRO`, `DROP TYPE` and corresponding conditional forms. Resolve object kind before applying `IF EXISTS`. Suppressing absence must not suppress a dependency violation. `RESTRICT` is the default. Cascade traversal detects cycles, computes a stable removal order and publishes all removals together. Old snapshots retain old definitions and rows until their storage leases end.

**Proposed** records dependency edges by stable object and column identifiers with an edge category for binding, ownership or constraint enforcement. Persist the graph alongside catalog objects and validate it during recovery. This permits column-level diagnostics and avoids deleting an entire table merely because an unrelated default once referenced a sequence.

### 06.9 Views

**Target** supports `CREATE [OR REPLACE] [TEMPORARY] VIEW [IF NOT EXISTS] name [(columns)] AS query`. A view stores a bound logical query definition and normalized output schema. It has no materialized row collection. Execute its definition within the caller's statement snapshot. An explicit output-name list must match arity. Expansion must preserve scope, aliases, correlation and security boundaries defined by the query frontend.

Detect direct and indirect recursive expansion unless a separately supported recursive-view feature defines evaluation. A replacement must validate every dependent object's required output contract before publication. Persisted views cannot capture session temporary objects or unstable attachment aliases. Read-only attachments permit selecting persisted views while prohibiting view replacement in that catalog. Updates through views require a dedicated updatability contract and otherwise fail at binding.

### 06.10 Sequences

**Target** supports `CREATE [OR REPLACE] [TEMPORARY] SEQUENCE [IF NOT EXISTS] name` with `INCREMENT [BY]`, `MINVALUE`, `MAXVALUE`, `START [WITH]`, `CYCLE`, `NO CYCLE` and supported `NO MINVALUE` and `NO MAXVALUE` forms. Reject duplicate contradictory options, zero increments, invalid bounds and out-of-range starts before publication. Ascending defaults begin at the positive lower bound and descending defaults at the negative upper bound. Arithmetic checks exhaustion before overflowing the signed sequence representation.

`nextval` advances and returns a value through the supported mutating execution path. `currval` requires a defined prior advancement in the applicable state. Resolve sequence names with schema qualification and record default-expression dependencies. Cycling wraps to the appropriate bound and does not guarantee uniqueness. A key constraint still detects collisions after cycling.

**Baseline** snapshot-visible and statement rollback behavior already has explicit tests in `tests/ReactiveDB.Tests/SqlSequenceOptionsTests.cs`. **Target** preserves that contract unless a separately approved compatibility decision changes it. Persistence must restore the last committed sequence state, increment and bounds. A failed default-bearing insert cannot publish a new row while losing the sequence state required by its transaction semantics. Concurrent advancement must follow the transaction conflict contract and must not accidentally return the same committed advancement twice.

### 06.11 SQL macros and named types

**Target** supports scalar macros through `CREATE MACRO name(parameters) AS expression`, table macros through `AS TABLE query`, and the accepted `CREATE FUNCTION` alias. A parameter may be untyped or declared as `x INTEGER`; typed and untyped parameters may be mixed, including parameters with defaults. Bind positional and named arguments, reject duplicate arguments and missing required parameters, and use defaults for omitted optional parameters. Convert each supplied or defaulted typed argument with the same semantics and errors as an explicit `CAST` to its declared type. Untyped arguments retain their bound type. Overloads may differ in arity; select a unique applicable overload after accounting for defaults and named arguments, and reject ambiguous calls. Expand parsed syntax trees with hygienic substitution. Never implement macro expansion through SQL string replacement.

Support `CREATE [OR REPLACE] TEMP MACRO`, `CREATE [OR REPLACE] TEMPORARY MACRO`, and the corresponding `FUNCTION` aliases. Temporary definitions shadow permanent definitions with the same name for the lifetime of the session and are not persisted. `DROP MACRO` removes the visible definition; `DROP TEMP MACRO` explicitly removes the temporary definition, revealing any permanent definition it shadowed. Creation, replacement and dropping publish catalog changes through database snapshots, so already acquired snapshots retain their visible definitions. Conditional forms follow the same namespace and visibility rules.

A scalar macro produces one scalar expression and a table macro produces a relation with bound output columns. Macro expansion must respect caller correlation while keeping parameter references distinct from same-named columns. Lambda and list-comprehension variables introduce inner lexical scopes and shadow same-named macro parameters in their bodies; substitution must not capture them or caller expressions. Detect recursive expansion and enforce a bounded expansion budget. Persist permanent definitions and dependency identities. Native AOT execution uses the same interpreted or statically compiled expression machinery as ordinary SQL and cannot require runtime assembly generation.

**Target** supports `CREATE TYPE name AS ENUM (...)`, named structural types and aliases over supported logical types. Reject duplicate enum labels, invalid recursive definitions and aliases to unavailable types. Persist enum label order and stable type identity. Assignment, casts and comparisons must follow the type-system chapter, including whether two structurally equal named types are assignment-compatible. Dropping a type used by a column, cast, macro or view must fail under `RESTRICT`. Altering enum labels requires an explicit encoding and ordering migration contract before acceptance.

### 06.12 Local acceptance criteria

Every example runs in an isolated database unless it explicitly reuses an earlier statement. Verification must use the TUnit MCP workflow and TUnit assertions. File cases reopen the `.dbrx` file and assert values and definitions. Cancellation cases assert unchanged catalog version, rows and dependencies.

**DDL-01** creates a schema and resolves an explicitly qualified object independently of the current path.

```sql
CREATE SCHEMA reporting;
CREATE TABLE reporting.t (i INTEGER);
INSERT INTO reporting.t VALUES (7);
SELECT i FROM reporting.t;
```

Expect one row containing `7`. A query against `missing.t` fails with an unknown-schema diagnostic.

**DDL-02** verifies CTAS schema copying.

```sql
CREATE TABLE source (i INTEGER DEFAULT 9 NOT NULL);
CREATE TABLE copy AS SELECT * FROM source LIMIT 0;
INSERT INTO copy DEFAULT VALUES;
SELECT i FROM copy;
```

Expect one null value because CTAS copied neither the default nor the nullability constraint.

**DDL-03** verifies temporary shadowing. Create persistent `main.t` containing `1`, then temporary `t` containing `2`. `SELECT * FROM t` returns `2` and an explicitly catalog-qualified persistent query returns `1`. Closing the connection removes the temporary table and reopening exposes the persistent value.

**DDL-04** verifies check and null semantics.

```sql
CREATE TABLE c (i INTEGER CHECK (i > 0));
INSERT INTO c VALUES (NULL), (1);
INSERT INTO c VALUES (-1);
SELECT count(*) FROM c;
```

The second insert fails and the count remains `2`.

**DDL-05** verifies composite uniqueness. Create `UNIQUE(a,b)`, insert `(1,2)` twice in one statement and expect total rollback. Insert `(NULL,2)` twice and expect success. Rebuild and reopen the index and repeat the duplicate non-null insertion with the same failure.

**DDL-06** verifies foreign keys. Create parent `p(id INTEGER PRIMARY KEY)` and child `c(pid INTEGER REFERENCES p(id))`. Inserting child `3` before its parent fails. Insert parent `3`, then child `3`, and expect success. Deleting that parent fails and leaves both tables unchanged.

**DDL-07** verifies atomic type alteration.

```sql
CREATE TABLE a (s VARCHAR);
INSERT INTO a VALUES ('12'), ('bad');
ALTER TABLE a ALTER COLUMN s TYPE INTEGER USING CAST(s AS INTEGER);
SELECT s FROM a ORDER BY s;
```

The alteration fails. The column remains `VARCHAR` and both original strings remain available.

**DDL-08** verifies generated dependencies.

```sql
CREATE TABLE g (a INTEGER, b INTEGER GENERATED ALWAYS AS (a * 2));
INSERT INTO g (a) VALUES (3);
UPDATE g SET a = 4;
SELECT b FROM g;
```

Expect `8`. Direct assignment of a numeric value to `b` fails. A generated-column cycle fails before table creation.

**DDL-09** verifies unique-index publication. Populate a table with duplicate keys, capture its snapshot, then attempt a unique-index build. Expect a constraint violation, no visible index and an unchanged published snapshot. Correct the duplicates and retry successfully.

**DDL-10** verifies dependency-safe views. Create table `vbase(i INTEGER)` and view `v AS SELECT i FROM vbase`. Dropping `vbase RESTRICT` fails. Dropping it with supported cascade removes both objects in one commit. A pinned earlier snapshot remains readable.

**DDL-11** verifies sequence boundaries.

```sql
CREATE SEQUENCE s START 2 MINVALUE 1 MAXVALUE 2 CYCLE;
SELECT nextval('s');
SELECT nextval('s');
```

Through the supported mutating query path, expect `2` then `1`. `INCREMENT 0` fails at definition time. Read-only attachment advancement fails without changing sequence state.

**DDL-12** verifies hygienic macros.

```sql
CREATE MACRO twice(x) AS x + x;
SELECT twice(3);
CREATE MACRO rows_after(n) AS TABLE SELECT i FROM range(5) AS r(i) WHERE i > n;
SELECT * FROM rows_after(2) ORDER BY i;
```

Expect scalar `6` and table rows `3`, `4`. Wrong arity and recursive expansion fail with binding diagnostics.

**DDL-12a** verifies typed parameters, defaults, overloads and temporary visibility.

```sql
CREATE MACRO add_to(x INTEGER, y := 2) AS x + y;
SELECT add_to('3'), add_to('3', 4);
CREATE MACRO pick(x) AS x, (x, y) AS x + y;
SELECT pick(2), pick(2, 3);
CREATE TEMP MACRO pick(x) AS x * 10;
SELECT pick(2);
DROP TEMP MACRO pick;
SELECT pick(2);
```

Expect `(5, 7)`, `(2, 5)`, `20`, then `2`. An invalid conversion to `INTEGER` fails as the equivalent `CAST` would. Also verify mixed typed and untyped defaults, ambiguous overloads, `TEMPORARY` and `FUNCTION` aliases, replacement, ordinary `DROP MACRO`, and visibility from snapshots acquired before and after each catalog change. A reopened database has only permanent definitions.

**DDL-12b** verifies that nested lambda and comprehension variables shadow macro parameters while unshadowed references still use the argument. Include correlated caller expressions and nested scopes to detect accidental capture.

**DDL-13** verifies persistent named types.

```sql
CREATE TYPE priority AS ENUM ('low', 'high');
CREATE TABLE jobs (p priority);
INSERT INTO jobs VALUES ('high');
```

After reopening, the type identity, label ordering and stored value remain valid. Dropping `priority RESTRICT` fails while `jobs` exists.

**DDL-14** verifies attachment isolation. Attach a valid file read-only and query a persisted table successfully. Attempt table creation and expect a read-only error. Attempt an attachment with a corrupt header and assert that no alias was published and the existing attachments remain usable.

**DDL-15** verifies durable DDL boundaries. Cancel CTAS, index construction and row-rewriting alteration at several progress points, including immediately before catalog publication. Each cancellation exposes either the complete prior committed state or a fully committed result according to the transaction boundary. Recovery never exposes a partially created object or a table with stale indexes.

## Chapter 07 Data modification and integrity

### 07.1 Scope and established behavior

**Baseline** at `4285590` includes SQL mutation facilities with explicit defaults, joined updates, joined deletes and conditional merge actions. `tests/ReactiveDB.Tests/SqlInsertDefaultTests.cs` verifies reordered target columns, per-field `DEFAULT`, explicit nulls and sequence-backed defaults. `tests/ReactiveDB.Tests/SqlUpdateFromTests.cs` verifies simultaneous assignments against original target values. `tests/ReactiveDB.Tests/SqlDeleteUsingTests.cs` verifies duplicate source matches delete a target once and return its old values. `tests/ReactiveDB.Tests/SqlMergeActionTests.cs` covers ordered conditional actions, action labels, shorthand column matching and unmatched-source deletion.

`src/ReactiveDB/SqlWriter.Merge.cs` binds source and target scopes, buffers source rows and dispatches a merge batch. `src/ReactiveDB/SqlMergeBatch.cs`, `src/ReactiveDB/SqlMergeSource.cs` and `src/ReactiveDB/SqlMergeClause.cs` separate batch execution, source matching and clause representation. These observations establish a useful implementation starting point. They do not establish complete SQL grammar, concurrency guarantees or every constraint interaction described below.

**Target** requirements apply equally to synchronous execution, asynchronous execution and mutation signals. Pure C# implementations shall support Native AOT on net10.0 and net11.0 without runtime code generation. A signal subscription executes a mutation once for that subscription. Re-enumeration of a cold mutation signal executes again. APIs shall distinguish execution from observing an already committed change stream.

### 07.2 Binding and candidate construction

**Target** mutation binding shall resolve the destination relation, write permissions, target columns, source names, expressions, constraints and result schema before publishing any changes. Views and external relations shall expose explicit write capabilities. An unsupported destination shall fail during binding.

An explicit target list maps source positions to named destination columns. Duplicate target names, unknown names, excess fields and missing positional fields shall fail. Identifier comparison shall follow the catalog identifier rules, including quoted identifiers. A source expression alias shall never silently change positional insertion mapping.

`INSERT INTO t BY POSITION SELECT ...` shall map projected fields by position. `INSERT INTO t BY NAME SELECT ...` shall map projected names to destination names. Missing destination fields receive defaults. Unknown source names and ambiguous duplicate source names shall fail before writing. A computed source expression requires an unambiguous output name for name-based mapping. Source star expansion shall use the bound source schema.

For every candidate row, construct the complete logical destination row, evaluate omitted defaults, convert assigned values, calculate generated values and validate row-local constraints. Explicit `NULL` stays null and shall not invoke a default. `DEFAULT` invokes the bound destination default. A column without a default receives null, subject to its nullability constraint. Generated columns reject direct user assignments unless a separately specified override syntax explicitly permits them.

Defaults that call a sequence shall execute once for each candidate needing that default. Statement-stable functions shall share a statement context. Volatile expressions shall not be duplicated by projection rewrites. Rolled-back sequence allocations may leave gaps according to sequence transaction policy. No successful mutation shall promise consecutive generated identifiers.

**DML-01** The following statement shall return `(10, 'x', 7)` when the declared defaults are evaluated.

```sql
CREATE SEQUENCE ids START 10;
CREATE TABLE products (
  id BIGINT PRIMARY KEY DEFAULT nextval('ids'),
  label VARCHAR DEFAULT 'unnamed',
  qty INTEGER DEFAULT 7
);
INSERT INTO products (label, qty, id)
VALUES ('x', DEFAULT, DEFAULT)
RETURNING id, label, qty;
```

**DML-02** `INSERT INTO products BY NAME SELECT 4 AS qty, 'y' AS label` shall insert one row with a generated identifier. `INSERT INTO products BY NAME SELECT 4 AS missing` shall fail with no inserted row. An explicit null quantity shall remain null.

### 07.3 Insertion forms and source isolation

**Target** insertion shall support one or many `VALUES` rows, query sources, explicit column lists, name-based sources and `DEFAULT VALUES`. Every `VALUES` row shall have the same arity. `DEFAULT VALUES` constructs exactly one row from destination defaults. A query returning no rows shall succeed with zero affected rows and an empty `RETURNING` result whose schema remains available.

Query insertion shall accept the query features defined elsewhere in this specification, including common table expressions, joins, aggregates and set operations. Source reads shall use the statement snapshot plus the transaction's previously committed-in-transaction writes. Newly inserted rows shall never recursively become additional source rows during the same statement. Source ordering shall not imply a persistent table order.

**DML-03** Starting with a table containing identifiers 1 and 2, `INSERT INTO t SELECT id + 10 FROM t` shall add exactly 11 and 12. It shall terminate after two insertions. A cast failure in the final source row shall roll back all earlier candidates in that statement.

### 07.4 Updates and joined updates

**Target** `UPDATE` shall support aliases, multiple assignments, scalar expressions, scalar subqueries, `DEFAULT`, predicates, `FROM` relations and `RETURNING`. Unassigned fields retain their previous values. Every assignment expression observes the original target row and the selected source row. Assignment order shall not change results. Duplicate assignment targets shall fail during binding.

A predicate selects only rows for which it evaluates to true. False and unknown leave the row unchanged. Omitting the predicate selects all target rows. Updating a primary key changes index entries and referencing-key validation atomically. Physical relocation shall preserve logical mutation identity and shall not expose an intermediate delete.

Joined updates shall identify each target by an internal stable row identifier independent of mutable SQL keys. Multiple source matches shall never apply sequential updates to one target. Compatibility mode may select one matching source without guaranteeing which source wins. Applications requiring deterministic source choice shall supply a unique source relation. The selected policy shall be documented and consistent across parallel and serial execution.

Scalar subqueries shall reject multiple rows under the default scalar-subquery policy. A scalar subquery returning no rows supplies null. Alias scopes shall distinguish self-joins and diagnose ambiguous unqualified names.

**DML-04** With `t(id, amount, previous)` containing `(1,10,0)` and `s(id,delta)` containing `(1,5)`, the following shall return `(1,15,10)`.

```sql
UPDATE t AS target
SET amount = target.amount + source.delta,
    previous = target.amount
FROM s AS source
WHERE target.id = source.id
RETURNING id, amount, previous;
```

**DML-05** `UPDATE t SET amount = DEFAULT WHERE id = 1` shall evaluate the current bound default once for that row. An omitted default produces null and shall fail atomically if the field is not nullable.

### 07.5 Deletes and source-driven selection

**Target** `DELETE FROM` shall support target aliases, predicates, `USING` relations, scalar subqueries and `RETURNING`. A target qualifying through several source matches shall be deleted exactly once. A target with no qualifying match shall remain. Omitting a predicate shall delete every target row, subject to referential constraints.

`DELETE` shall return old row images. A returned expression shall evaluate against the removed row and permitted bound expressions. A deletion shall remove all relevant index entries and persistent references in the same atomic operation. Storage reclamation may follow later and shall respect active snapshots.

**DML-06** Given target `(1,10),(2,20)` and source categories `(10),(10),(NULL)`, `DELETE FROM t USING s WHERE t.category = s.category RETURNING t.id` shall return identifier 1 once, report one affected row and retain identifier 2. Null equality shall not match.

### 07.6 Conflict arbitration and replacement

**Target** insertion shall support `ON CONFLICT DO NOTHING`, `ON CONFLICT (...) DO UPDATE SET ...`, `INSERT OR IGNORE` and `INSERT OR REPLACE`. Conflict handling applies to eligible uniqueness violations. It shall not suppress conversion, check, not-null, foreign-key, cancellation or storage errors.

A conflict target shall bind to an eligible unique key or unique index with the specified columns. A nonexistent target shall fail. When the schema makes omitted-target update arbitration ambiguous, the statement shall require an explicit target. Conflict-target predicates shall be accepted only when partial-index arbitration is implemented and specified. Unsupported predicate syntax shall fail explicitly.

`EXCLUDED` refers to the fully converted proposed insertion values, including evaluated defaults. Existing-row references refer to the stored conflicting row. The update action uses simultaneous assignment semantics and revalidates every affected constraint. Its optional `WHERE` predicate determines whether a conflicting row is updated. A skipped conflict contributes zero rows to the affected count and result.

Replacement shall construct the replacement values according to insertion mapping and defaults, then apply the defined conflict update behavior. It shall not silently become a user-visible deletion followed by insertion or trigger cascading deletes. In particular, a supplied subset of columns shall have a documented relationship to omitted defaults. Compatibility replacement shall use the proposed complete insertion row for replaced fields.

Multiple proposed rows sharing one conflict key require an explicit duplicate-candidate policy. Compatibility behavior shall permit at most one conflict update per key without promising last-input-wins selection. Tests shall assert the invariant and allowed result set. An optional stricter deterministic mode is **Proposed** and shall require an explicit API or session option.

**DML-07** Starting with `t(id PRIMARY KEY, qty)` containing `(1,10)`, insertion of `(1,3)` with `ON CONFLICT(id) DO UPDATE SET qty = t.qty + EXCLUDED.qty RETURNING qty` shall return 13. Repeating with `WHERE t.qty < 0` shall return no rows and leave quantity 13.

**DML-08** `INSERT OR IGNORE` with a duplicate key shall skip the duplicate. A candidate with a failing check constraint shall still fail the entire statement. A secondary unique-key collision caused by a conflict update shall fail atomically.

### 07.7 Merge matching and action selection

**Target** `MERGE INTO` shall support a table or derived source relation, aliases, arbitrary boolean `ON` conditions, shared-column `USING` matching and ordered conditional branches. Matching shall not require a declared primary key. Source materialization and target matching shall use one statement snapshot.

Supported action categories shall include matched update, matched delete, matched do-nothing, unmatched-by-target insert and unmatched-by-source update or delete. `WHEN NOT MATCHED` is equivalent to unmatched by target. Branch conditions shall be evaluated in source order within the applicable category. Only the first satisfied branch executes. A row lacking a satisfied branch contributes no action.

An unmatched-target branch may access source fields and permitted statement context. An unmatched-source branch may access target fields. References to the absent side shall fail during binding. Shorthand insert and update shall bind matching column names, reject ambiguity and follow ordinary default and conversion rules.

When more than one source row requests modification of one target, merge shall raise a cardinality error and publish nothing. A source row may match multiple distinct target rows when the predicate permits it. Inserted or updated rows shall not re-enter matching in the same statement. Source rows classified as matched shall not become insert candidates merely because all matched action predicates are false.

`RETURNING merge_action` shall provide `INSERT`, `UPDATE` or `DELETE`. Delete results use old target values. Update and insert results use final values. Do-nothing branches produce no result rows.

**DML-09** With target `(1,10),(2,20),(4,40)` and source `(1,0),(2,5),(3,30)`, this statement shall delete identifier 1, set identifier 2 to 25, insert identifier 3 with 30 and retain identifier 4 with 40. Returned actions shall identify exactly those three modified rows.

```sql
MERGE INTO t USING s ON t.id = s.id
WHEN MATCHED AND s.qty = 0 THEN DELETE
WHEN MATCHED THEN UPDATE SET qty = t.qty + s.qty
WHEN NOT MATCHED THEN INSERT (id, qty) VALUES (s.id, s.qty)
RETURNING merge_action, id, qty;
```

**DML-10** Replacing the source with two rows matching target identifier 2 and requesting updates shall raise a cardinality error. All target rows shall retain their statement-start values.

### 07.8 Integrity rules and referential actions

**Target** every mutation path, including bulk import and typed APIs, shall enforce the same catalog constraints. Primary keys require uniqueness and non-null values. Unique constraints shall use SQL null semantics and the declared type's equality and collation rules. Composite keys shall compare whole tuples. Check constraints reject false and accept true or unknown unless a separate not-null constraint rejects the value.

Foreign keys shall validate candidate references against visible parent keys. Composite foreign keys with any null component shall follow the supported match mode, with simple matching exempting that candidate from parent lookup. Parent key deletion and key updates shall inspect dependent references. Constraint diagnostics shall identify the relation, constraint and failure category without relying on parsing message text.

Compatibility support shall implement restrictive referential behavior. A referenced parent deletion shall fail and leave child and parent unchanged. Unsupported `CASCADE`, `SET NULL`, `SET DEFAULT`, deferred constraints and match modes shall be rejected at definition time with a capability diagnostic. They shall never be accepted and then ignored.

**Proposed** optional referential actions may extend compatibility behavior. Cascade execution would require a graph traversal over affected key transitions, cycle detection, deduplication of dependent row actions, complete constraint validation and one transaction publication. A cascade count would be reported separately from directly affected rows. This proposal does not authorize enabling cascade syntax before that behavior is complete.

Constraint timing shall be explicit. Binding failures occur before evaluation. Row-local conversion, nullability and checks occur during candidate construction. Uniqueness and reference checks occur before publication, with concurrency revalidation at the commit boundary. Compatibility profiles requiring eager index checks shall specify those checks separately from final-state validation. Key swaps and batch updates that temporarily collide shall have profile-specific acceptance tests, including execution across batch boundaries.

**DML-11** A table with `CHECK(qty > 0)` shall accept null quantity when nullable and reject quantity 0. Inserting two rows where only the second violates the check shall leave neither inserted.

**DML-12** Given parent identifier 1 and a child referencing 1, deleting parent 1 shall fail under restrictive behavior. Deleting the child and then the parent in an explicit transaction shall succeed. Rolling that transaction back shall restore both.

### 07.9 Returning, counts and observable effects

**Target** `RETURNING` shall support star expansion, target columns, scalar expressions and aliases. Aggregate expressions, unsupported window expressions and `DISTINCT` shall fail during binding. The result schema shall remain known for an empty result. Result ordering is unspecified unless a separate supported query operation orders materialized results.

Affected counts shall use a checked 64-bit representation. Inserts count inserted rows, updates count successfully selected update actions even when assigned values equal existing values, deletes count distinct removed targets and merges sum executed insert, update and delete actions. Ignored conflicts and false branch predicates count zero. Directly affected rows shall be separated from optional future cascade effects.

A mutation shall expose either a successful count and complete result or an error. No partial `RETURNING` stream shall imply committed partial success. **Proposed** bounded result buffering may spill to transaction-owned temporary storage when memory thresholds are exceeded. Spill cleanup shall occur on completion, rollback, cancellation and process recovery.

Committed reactive changes shall preserve logical action identity. An update produces one logical update with old and new images even if storage rewrites a row. Observers shall see the committed transaction consistently. Statement failure and rollback shall emit no committed mutation events. Equality-based notification coalescing shall not change SQL affected counts.

**DML-13** `UPDATE t SET qty = qty WHERE id = 1 RETURNING id` shall return one row and report one affected row when identifier 1 exists. A reactive implementation may avoid an unchanged-value notification according to its documented subscription policy.

### 07.10 Atomicity, durability and implementation checks

**Target** all statements shall maintain a private mutation set until validation succeeds. A failure after any candidate, including cancellation, shall discard that statement's changes. Explicit transactions shall preserve the transaction subsystem's documented error state and rollback policy. Savepoint rollback shall remove only effects after that savepoint. Validation shall cover both read dependencies and unique-key reservations when concurrent writers contend.

For `.dbrx` storage, a successful durable commit shall make data, indexes, constraint metadata effects and commit identity recoverable together. A crash during commit shall recover the pre-commit or committed state according to the transaction protocol. Recovery shall never reproduce half of a multi-action merge. Retrying an execution after an ambiguous client disconnect may repeat effects unless the caller uses a separately specified idempotency mechanism.

A practical execution pipeline shall bind, establish statement context, enumerate the source, construct candidates, resolve row identities, arbitrate conflicts, validate dependencies, stage index changes, produce result images and atomically publish. Composition shall keep expression evaluation, mutation planning, constraint validation, storage staging and notification publication independently testable. Cancellation shall be checked during long source scans and validation loops and immediately before irrevocable publication.

**DML-14** Inject failure after staging the second action of a three-action merge. After rollback and after reopen, the original table and index lookups shall agree and no committed observer event shall exist.

**DML-15** Two concurrent transactions inserting the same non-null unique key shall never both commit. The losing transaction shall receive a conflict diagnostic. Distinct keys shall remain eligible for independent commits subject to the documented isolation rules.

**DML-16** Execute insertion, joined update, joined delete, conflict update and merge through ordinary async execution and cold mutation signals. Their stored results, counts, constraint errors and returned row images shall agree. Repeating a cold subscription shall execute a new statement against its new snapshot.

Acceptance coverage shall use the TUnit test server and TUnit assertions. Required cases shall include empty inputs, nulls, duplicate source matches, multiple unique constraints, composite keys, sequence defaults, generated fields, self-reading sources, nested values, cancellation, rollback, reopen and concurrent conflicts. Documentation-only work does not claim those new cases have executed. Existing merge durability and binding cases are represented by `tests/ReactiveDB.Tests/SqlMergeDurableTests.cs` and `tests/ReactiveDB.Tests/SqlMergeBindingTests.cs`, whose coverage shall be extended alongside implementation changes.

## Chapter 08 Query blocks, subqueries and recursion

### 08.1 Scope and verified starting point

**Baseline** at `4285590` exposes statement execution through the current database snapshot. `src/ReactiveDB/SqlSequenceQuery.cs` recognizes SELECT, WITH and FROM statement starts and evaluates a narrowly defined scalar sequence projection. This recognition alone does not establish support for every query production. `tests/ReactiveDB.Tests/CurrentQueryTests.cs` demonstrates a scalar SELECT and a WITH query containing nested `current_query()` calls. `tests/ReactiveDB.Tests/ColumnSelectionTests.cs` demonstrates calculated COLUMNS projections, name and index lambda selectors, expansion into aggregate expressions and variadic arguments, star exclusion and rename, and DISTINCT ON selectors. These tests also establish rejection cases for malformed selectors. They are evidence for those cases, without establishing universal support for all combinations below.

**Target** covers all query forms in this chapter with one binding and execution model. A query has a typed ordered output schema even when it produces zero rows. Result order is guaranteed only by an applicable outer ORDER BY. SQL execution must work in pure C# under Native AOT on both target frameworks. Parsing, binding and execution must avoid runtime code generation. Query execution reads a consistent statement snapshot, including nested queries and materialized CTEs.

### 08.2 Query block structure

**Target** accepts SELECT with an optional source, FROM followed by SELECT, and FROM with an omitted SELECT. The omitted projection expands the visible source columns. A source-free projection has one implicit input row. Filtering that row can produce an empty result while preserving its output schema. VALUES relations retain their explicit row and column types and can be used wherever a derived table is allowed.

Clause processing must distinguish written syntax, name visibility and logical evaluation. The logical dataflow is source resolution, source sampling, filtering, grouping and aggregate filtering where present, window processing and its filter where present, projection, distinct selection, result ordering and result slicing. Optimizer transformations must preserve observable semantics, including volatile functions and errors. Grouping and windows have their detailed contracts in their respective chapters.

Parentheses establish a query scope. ORDER BY and LIMIT inside a derived relation apply within that scope. An outer ordering cannot be inferred from an inner ordering. Parenthesized expression lists and scalar subqueries must remain distinguishable through parsing. Trailing projection commas, prefix aliases and ordinary aliases must have explicit grammar productions so punctuation inside strings, comments or nested expressions cannot split a clause.

**SELECT-01** verifies equivalent source spellings.

```sql
SELECT a + 1 AS b FROM (VALUES (1),(2)) t(a) ORDER BY b
FROM (VALUES (1),(2)) t(a) SELECT a + 1 AS b ORDER BY b
FROM (VALUES (1),(2)) t(a) ORDER BY a
SELECT 42 AS answer WHERE false
```

The first two statements return b values 2 and 3. The third returns a values 1 and 2. The fourth returns zero rows with one integer column named answer.

### 08.3 Projection, names and selectors

#### 08.3.1 Scalar projection and aliases

**Target** evaluates each projected scalar expression for each surviving logical row. Output columns preserve select-list order. Explicit aliases define result names. An unaliased direct column reference preserves its column name. Computed expressions receive stable display names derived from the parsed expression rather than rewritten physical plans. Prefix alias syntax such as `SELECT answer: 42` has the same output binding as `SELECT 42 AS answer`.

Identifiers use the database identifier comparison rules. An unqualified reference must resolve to one visible binding or report ambiguity. A qualified source alias hides the original relation name within that scope. Correlation searches outward only after the current scope fails to supply a matching binding. A local column must never accidentally capture a reference already bound to an outer slot.

Reusable select aliases must bind in supported WHERE, GROUP BY, HAVING and ORDER BY positions according to clause type. Aggregate aliases cannot be used in WHERE. Window aliases cannot bypass the window evaluation phase. Alias dependencies must be acyclic. When an input column and a reusable alias have the same name, binding must follow a documented clause-specific precedence table, tested separately for each clause. The binder must never choose precedence based on row contents.

**Proposed** represents duplicate output labels using unique ordinal slots internally and applies deterministic suffixes only where a named relation or dictionary result requires unique names. That boundary must agree with existing suffix behavior in `ColumnSelectionTests.cs`. Resolving a duplicate label by silently overwriting an earlier projected value is forbidden.

#### 08.3.2 Star expansion

**Target** expands `*` to visible input columns in source schema order. A qualified star expands only that source. A struct star expands its fields in declared field order. Expansion must be based on bound schema, including zero-row relations, without inspecting data. Hidden implementation fields and row identifiers do not appear unless the SQL contract exposes them.

Support EXCLUDE, REPLACE and RENAME modifiers. Exclusion removes named columns. Replacement changes an existing column expression while retaining its position. Rename changes the output name while retaining value and position. Replacement expressions bind against the input namespace, so one replacement cannot observe another replacement from the same modifier list. Unknown names, ambiguous targets, duplicate targets, invalid modifier order and unsupported selector nesting must fail during binding. Pattern selection supports LIKE, ILIKE, GLOB and their supported negated forms against column names, using the matching rules from the string chapter.

**SELECT-02** defines ordered expansion.

```sql
SELECT * EXCLUDE c REPLACE (a + b AS a) RENAME b AS amount
FROM (VALUES (1,2,3)) t(a,b,c)
```

The schema is a, amount and the sole row is 3, 2. Running the same statement with `WHERE false` returns that same schema with no rows.

#### 08.3.3 COLUMNS and argument unpacking

**Target** supports COLUMNS with a star selector, constant regular expression, explicit list of names, or name predicate lambda. A supported two-argument lambda receives the column name and its one-based ordinal. Selection runs during binding. Regex compilation must be bounded and Native AOT compatible. Invalid regexes and nonexistent explicit names produce binding diagnostics. A selector that resolves to no columns must produce a defined empty-selection diagnostic where an expression is required.

`COLUMNS(*)` inside a scalar expression replicates that expression once per selected column. Compatible repeated selectors align by selected column slot. Incompatible selector shapes must fail rather than produce a Cartesian expansion. Name substitution such as `AS 'scaled_\0'` substitutes the selected source name. Regex capture substitutions must validate referenced capture groups. Explicit-list ordering and repeated requested names must have consistent schema behavior across SELECT, DISTINCT ON and other accepting clauses.

`*COLUMNS(...)` and `UNPACK(COLUMNS(...))` splice selected expressions into an accepting function argument list. This operation has different arity from expression replication and must be represented explicitly in the bound tree. A function must receive its complete expanded argument list before overload selection. Expansion inside a quoted string has no effect. COLUMNS used in a predicate combines the replicated predicates with logical AND. Users can express another reduction by unpacking arguments into an appropriate scalar function.

**SELECT-03** exercises replication and unpacking.

```sql
SELECT 2 * COLUMNS(*) AS 'twice_\0'
FROM (VALUES (1,2)) t(a,b)
SELECT coalesce(NULL, *COLUMNS(['b','a'])) AS v
FROM (VALUES (1,2)) t(a,b)
SELECT * FROM (VALUES (1,2),(1,NULL)) t(a,b)
WHERE COLUMNS(*) > 0
```

The first schema is twice_a, twice_b with row 2, 4. The second returns v equal to 2. The third retains only 1, 2 because UNKNOWN predicates do not pass WHERE.

### 08.4 Filtering and duplicate handling

**Target** WHERE retains exactly rows whose predicate evaluates to TRUE. FALSE and UNKNOWN are discarded. SQL boolean conversion rules apply before execution. Predicate pushdown must preserve outer reference binding, three-valued logic and volatility constraints. Neither scalar short-circuit evaluation nor a particular predicate evaluation order is a user guarantee unless explicitly specified for an expression construct.

SELECT ALL preserves multiplicity. SELECT DISTINCT removes duplicate complete projected rows using the SQL grouping equality relation, including equal null positions. Composite and nested values must follow their type equality contracts. Hash and sort implementations must agree for collations, decimals, floating values and nested nulls.

DISTINCT ON evaluates its key expressions over candidate rows and retains one representative for each key tuple. When ORDER BY supplies an ordering, the representative is the first candidate in that ordering. Ordering keys need not be projected or identical to the distinct keys. Without sufficient ordering to distinguish candidates, the chosen representative is unspecified. Null keys belong to one distinct group. DISTINCT ON expansion through COLUMNS must use the same binder as projection expansion.

**SELECT-04** specifies representative choice.

```sql
SELECT DISTINCT ON (k) k,v
FROM (VALUES (1,10),(1,20),(2,5)) t(k,v)
ORDER BY v DESC
```

The ordered output is 1,20 followed by 2,5. Replacing DISTINCT ON with DISTINCT returns all three source pairs under the requested order.

### 08.5 Ordering and slicing

#### 08.5.1 Order keys

**Target** ORDER BY accepts expressions, output names and positive one-based output ordinals. Out-of-range ordinals are binding errors. Constant expressions must remain distinguishable from ordinal syntax. ORDER BY ALL expands the final projection in ordinal order and supports the specified direction and null placement across those columns. It must reject syntactic combinations that imply incompatible ALL and individual keys.

Each order key has direction, null placement and collation. The default direction is ascending. The default null placement is last for both ascending and descending unless session configuration explicitly changes it. Explicit NULLS FIRST or NULLS LAST overrides that configuration. Null placement is independent of direction. Sorting must preserve comparison semantics for all orderable types. Equal sort keys do not imply stable input order. A user requiring a unique result order supplies a complete tie breaker.

#### 08.5.2 LIMIT, OFFSET and FETCH

**Target** supports LIMIT count, LIMIT ALL, OFFSET count and accepted FETCH FIRST or NEXT count ROW or ROWS ONLY forms. Counts must be scalar, nonnegative and representable by the row-count domain. Negative, fractional where an integer is required, overflow and unsupported correlated counts produce explicit diagnostics. Prepared parameters are validated when their values become known. OFFSET skips rows before LIMIT or FETCH takes rows. OFFSET beyond cardinality returns an empty relation with unchanged schema. A zero limit must not bypass syntax or binding errors elsewhere in the statement.

Percentage LIMIT computes the requested fraction of the logical input at that phase and rounds down to an integer row count. The implementation must establish cardinality before deciding the count and must enforce the documented interaction with OFFSET. Percentages outside 0 through 100 are errors. Unsatisfied ordering makes a bounded result nondeterministic.

FETCH WITH TIES is a target extension requiring ORDER BY. It retains all rows equal to the last included row across the entire ordering tuple. OFFSET is applied first. A count of zero returns no rows. Explicit null placement participates in boundary selection while null values compare as ties for equivalent keys. WITH TIES must never use only the first order key when several are present.

**SELECT-05** verifies defaults and boundaries.

```sql
SELECT x FROM (VALUES (NULL),(1),(2)) t(x) ORDER BY x DESC
SELECT x FROM (VALUES (1),(2),(2),(3)) t(x)
ORDER BY x FETCH FIRST 2 ROWS WITH TIES
SELECT x FROM (VALUES (1),(2),(3)) t(x) ORDER BY x LIMIT 1 OFFSET 1
```

Expected x sequences are 2,1,NULL and 1,2,2 and 2 respectively. A negative limit must fail before returning rows.

### 08.6 Sampling

**Baseline.** `TABLESAMPLE` follows the input alias. `USING SAMPLE` appears before ORDER BY, after any filtering and grouping clauses in the SQL text. Sampling logically precedes filtering and grouping at its chosen input. Without an explicit method, percentages use system sampling in blocks of 2,048 rows. A percentage reservoir rounds the requested cardinality to the nearest row and draws without replacement. Use a nonnegative 64-bit repeatability seed with a fixed input order. See `docs/Sampling.md`.

**Target** distinguishes sampling a FROM input from sampling the combined query input through USING SAMPLE. The plan must retain that attachment point through joins and filtering. Support reservoir sampling by row count, percentage forms and explicit reservoir, Bernoulli and system methods where accepted by the grammar. Bernoulli makes a decision per row. System sampling makes a decision per processing block. Reservoir sampling returns a bounded random subset and must not favor early input rows.

A requested fixed sample larger than the input returns all available rows. Zero rows or zero percent returns no rows. A hundred percent row sample includes every row. Invalid percentages and sizes fail before scanning. Seeded repeatability is guaranteed under the documented execution conditions. Parallel block assignment and changes in physical input layout must not be presented as universally reproducible. Sampling without a seed has no cross-run equality guarantee.

**Proposed** exposes a single-thread reproducibility mode and versioned random-generator algorithm for exact seeded fixtures. Statistical tests should assess aggregate distributions with tolerances rather than require one random output. Small fixed-input tests verify cardinality, uniqueness of sampled row identity and attachment-point behavior.

Capture the session setting `buffer_max_rows` at statement binding. Enforce the positive 32-bit row cap independently for each supported operator as described in [operator row limits](docs/BufferLimits.md). Reject additional retained positions before growing a buffer. A replacement within a full reservoir or top-N prefix costs no additional position. RESET restores the default of 2,147,483,647.

**SELECT-06** runs a reservoir sample of 2 rows from five distinct integers and verifies exactly two distinct members of the input. Sampling 100 percent verifies the complete five-row multiset. Sampling zero rows verifies an empty result with the original schema.

### 08.7 Subqueries and correlation

#### 08.7.1 Cardinality and quantified predicates

**Target** scalar subqueries have exactly one output column. Zero returned rows yields a typed NULL. One row yields its value. More than one row raises a scalar-cardinality error by default, even when duplicate values are equal. Any configurable permissive behavior must be explicit and cannot become the default through optimization. ARRAY subqueries collect one output column into a typed list, preserve duplicates and follow explicit internal ordering. Empty input produces an empty typed list.

EXISTS tests row existence independently of projected values. NOT EXISTS negates that result and never returns UNKNOWN. IN and NOT IN use SQL three-valued equality. ANY and SOME are equivalent existential comparisons. ALL is universal comparison. On empty input, ANY is FALSE and ALL is TRUE, including when the left value is NULL. Otherwise TRUE dominates ANY, FALSE dominates ALL, and an unresolved NULL comparison produces UNKNOWN when no decisive result exists. A quantified subquery must have the required number of columns for its comparison.

**SELECT-07** specifies observable results.

```sql
SELECT (SELECT x FROM (VALUES (1)) t(x) WHERE false) AS v
SELECT EXISTS (SELECT NULL) AS e
SELECT 2 IN (SELECT x FROM (VALUES (1),(NULL)) t(x)) AS p
SELECT 2 > ALL (SELECT x FROM (VALUES (1)) t(x) WHERE false) AS p
SELECT (SELECT x FROM (VALUES (1),(2)) t(x)) AS v
```

The first four results are NULL, TRUE, NULL and TRUE. The fifth raises a scalar-cardinality error.

#### 08.7.2 Correlated evaluation

**Target** correlated references bind to explicit outer slots with a scope depth. Multi-level references must remain valid through CTE expansion, aliases and nested subqueries. Conceptually a correlated subquery is evaluated for each outer binding. A physical dependent join, caching or decorrelation may implement that behavior when it preserves cardinality, null handling, duplicates, volatile expression behavior and snapshot visibility.

Scalar subquery decorrelation must preserve zero-row NULL extension and multiple-row errors. EXISTS decorrelation must preserve outer multiplicity. Quantified predicates require a marker capable of representing UNKNOWN. Cache keys must include every referenced outer value using appropriate null and collation semantics. A cache must not cross statement snapshots or incorrectly reuse a volatile computation.

**SELECT-08** returns 1,10 and 2,NULL.

```sql
SELECT o.k,
       (SELECT i.v FROM (VALUES (1,10)) i(k,v) WHERE i.k=o.k) AS v
FROM (VALUES (1),(2)) o(k) ORDER BY o.k
```

### 08.8 Common table expressions

**Target** WITH introduces named query relations scoped to one statement. Explicit column aliases replace the derived output names and must match output arity. CTE names hide catalog relation names in their scope. Duplicate names and invalid dependencies fail binding. Nested WITH scopes may shadow outer names without mutating outer bindings.

MATERIALIZED and NOT MATERIALIZED are planning directives with defined safety constraints. A materialized CTE is evaluated once per statement and shared by consumers. Inlining may duplicate work only where SQL expression semantics allow it. An optimizer must retain materialization when an expression with observable volatility, side effects or an incompatible operator cannot safely be duplicated. The same schema and row multiplicity must result across legal plans.

**SELECT-09** verifies reuse.

```sql
WITH q(a) AS MATERIALIZED (SELECT 7)
SELECT q.a, r.a FROM q CROSS JOIN q r
```

The result is one row containing 7,7. A column alias list with two names is an arity error.

### 08.9 Recursive fixed points and USING KEY

#### 08.9.1 Ordinary recursion

**Target** WITH RECURSIVE binds its anchor and recursive term to one common schema. Type and collation reconciliation occurs before any source is enumerated or iteration begins. Resolve each output ordinal independently across every seed and recursive branch. Propagate the resulting metadata through recursive references and repeat binding until the metadata reaches a fixed point. For mutually recursive members, propagate across all members and their references until the whole group reaches a fixed point. Incompatible explicit collation policies fail binding before enumeration, including when an anchor is empty. Every emitted row must convert to the common schema with checked conversions. The recursive relation reference reads the preceding iteration's working table. The anchor initializes both the working table and accumulated result. Both retain the resolved schema and collation metadata even when empty.

For UNION ALL, every recursive output row enters the next working table and accumulated result without deduplication. Schema and collation resolution still apply. For UNION, deduplication is against all previously admitted rows using full-row SQL distinct equality under the resolved collation for each ordinal. Iteration stops when the next working table is empty. An empty anchor therefore terminates immediately. A recursion limit is a resource safeguard that raises an explicit error, never a silent truncation. Cancellation and memory limits must be checked during each iteration and while processing large individual iterations.

**SELECT-10** returns integers 1 through 4 in order.

```sql
WITH RECURSIVE r(n) AS (
  SELECT 1
  UNION ALL
  SELECT n+1 FROM r WHERE n<4
)
SELECT n FROM r ORDER BY n
```

A UNION recursion that repeatedly emits the same row must terminate after admitting that row once. The corresponding UNION ALL recursion requires explicit termination or cancellation.

#### 08.9.2 Keyed recursion

**Target** `USING KEY (key_columns)` changes the accumulated relation into a map from a key tuple to a complete current row. Recursive candidates with new keys insert rows. Candidates with existing keys replace payloads under the selected conflict policy. `r` reads the immediately preceding iteration and `recurring.r` exposes accumulated state available to that recursive evaluation. Mutations become visible at iteration boundaries so scanning accumulated state cannot see a partially applied batch.

Key columns must exist and uniquely identify their slots in the recursive schema. Preserve the declared key-column order when constructing key tuples and select the resolved collation by each key's output ordinal, including when key order differs from output order. Composite keys and nullable keys follow the same grouping equality used by hash aggregation, with equality and hashing agreeing for every resolved collation. The working table and `recurring.r` history expose the same resolved column metadata as the final relation, so predicates and joins over either use the same policies. The final result contains one row per key. With keyed UNION, only new keys and changed records enter the next working table. Compare all columns under their resolved policies when detecting a change. With keyed UNION ALL, every candidate enters the next working table, including an unchanged replacement.

**Target** resolves multiple candidates for one key within an iteration by the compatibility conflict rule. Default last-candidate behavior is order-sensitive when candidate order is unspecified. A deterministic query must explicitly control candidate ordering or reduce candidates to one row per key before emission. Payload aggregation syntax supported by the chosen language version must be bound as a separate conflict policy, with aggregate initialization, NULL handling and merge rules shared with ordinary aggregates. Unsupported combinations must receive a precise diagnostic rather than an accidental fallback to ordinary UNION deduplication.

**Proposed** implements keyed state with an iteration-local candidate batch and a snapshot of accumulated rows, using a spill-capable hash map. Key identity and payload storage must remain separate so replacement cannot leak old payload references. Native AOT execution should compose typed comparers and row operators without generating CLR types for arbitrary recursive schemas.

**SELECT-11** returns one row 1,3.

```sql
WITH RECURSIVE r(k,v) USING KEY (k) AS (
  SELECT 1,1
  UNION ALL
  SELECT k,v+1 FROM r WHERE v<3
)
SELECT k,v FROM r
```

**SELECT-12** verifies accumulated-state visibility with a recursive query that joins `recurring.r` to the current iteration. Every iteration must observe the complete accumulated state from the previous boundary. Tests must also cover duplicate candidate keys, composite NULL keys, unchanged replacements, empty anchors, bounded cancellation and recursive payload conversion failures.

**SELECT-13** verifies fixed-point collation binding before enumeration. For a one-column ordinary `UNION` recursion seeded by `'a' COLLATE NOCASE`, have its step emit `'A'` only when the working value compares binary-equal to `'a'`. Expect exactly the seed row `'a'`; replace `UNION` with `UNION ALL` and expect the multiset `{'a','A'}`. Repeat with the explicit NOCASE policy supplied only by the step instead of the seed and expect the same results. Repeat with an empty seed and assert zero rows and NOCASE output metadata. In a mutually recursive group, place the explicit policy on one member and verify that references and corresponding output ordinals of the other member inherit it after fixed-point resolution. Conflicting explicit policies on corresponding seed and step ordinals, and across mutually recursive members, must produce binding errors before any source is enumerated. Verify distinct output ordinals retain their own policies.

**SELECT-14** verifies keyed collation and history. With output columns `(a,b,v)` and `USING KEY (b,a)`, use binary `a` and NOCASE `b`. Candidates `('x','a',1)` and `('x','A',2)` address one key, while `('X','a',3)` addresses a second key. Under last-candidate replacement with these candidates emitted in that order, expect the final multiset `{('x','A',2), ('X','a',3)}`. Verify comparisons through both the working relation and `recurring.r` honor those same ordinal policies. A collated equivalent replacement alone must terminate keyed UNION. Keyed UNION ALL forwards that candidate until the producer stops or the query is cancelled.

### 08.10 Execution and acceptance constraints

**Target** streaming operators must release enumerators and temporary buffers on completion, error and cancellation. Blocking DISTINCT, ordering, percentage limits, materialization and recursive state must account for retained memory and use the storage subsystem's spill mechanisms when allowed. Errors must include a useful SQL span or clause location and distinguish parsing, binding, cardinality, conversion, resource exhaustion and cancellation.

**SELECT-15** verifies [recursive work limits](docs/RecursiveLimits.md). Each enumeration captures the statement's session settings and starts fresh counters. The anchor is generation zero. Charge every candidate before deduplication, aggregate folding or replacement. Members of a mutually recursive group share counters and advance generations together. An empty final probe uses no budget. On excess, raise an error naming the setting before publishing the offending candidate. Earlier rows may already have streamed to the caller. A failed data modification must leave no partial writes from that statement.

All numbered criteria are required TUnit scenarios using TUnit assertions. Tests must compare ordered sequences only when SQL guarantees order and compare multisets otherwise. Empty-result schema tests, prepared-parameter tests and Native AOT execution fixtures must exercise the same bound query operators as normal execution. Optimization tests must compare a simple reference plan against transformed plans for null-containing, duplicate-rich and correlated inputs. Documentation-only work does not constitute evidence that these targets have been implemented or tested.

## Chapter 09 Joins, sets and reshaping

### 09.1 Scope and verified starting point

**Baseline** at `4285590` has substantial relational machinery. `src/ReactiveDB/CatalogQuery.cs` dispatches positional, lateral, ASOF, equality, predicate, semi and anti execution. `src/ReactiveDB/SqlJoinSchema.cs` binds joined columns. `src/ReactiveDB/SqlSet.cs`, `src/ReactiveDB/SqlSetPlan.cs` and `src/ReactiveDB/SqlUnion.cs` implement set processing. `src/ReactiveDB/SqlSeries.cs`, `src/ReactiveDB/SqlTemporalSeries.cs` and `src/ReactiveDB/SqlUnnest.cs` supply generated relations. `src/ReactiveDB/SqlPivot.cs` and `src/ReactiveDB/SqlUnpivot.cs` implement reshaping.

The existing tests include `tests/ReactiveDB.Tests/SqlAsOfJoinTests.cs`, `tests/ReactiveDB.Tests/SqlPositionalJoinTests.cs`, `tests/ReactiveDB.Tests/SqlSetTests.cs`, `tests/ReactiveDB.Tests/LateralCompositionTests.cs`, `tests/ReactiveDB.Tests/PivotFixedTests.cs` and `tests/ReactiveDB.Tests/UnpivotTests.cs`. The ASOF tests cover all four inequality directions, reversed operands, equality partitions and left preservation. The fixed pivot tests cover category sums, missing counts and aliases. These references establish concrete starting points. They do not establish every target below as implemented.

**Target** applies to the remaining sections. Every operator must compose with derived tables, CTEs, views, prepared parameters, aggregates and explicit ordering. SQL behavior must be identical through synchronous and asynchronous entry points and through pure C# Native AOT builds for net10.0 and net11.0. Physical operator selection must never change bag multiplicities, null semantics or bound schemas.

### 09.2 Join binding, schemas and cardinality

#### Names and predicates

Each table reference creates a distinct binding identity. Self joins require distinct aliases. Qualified references resolve against their alias, while ambiguous unqualified references fail during binding. A join predicate accepts Boolean expressions with SQL three valued evaluation. Only TRUE produces a match. FALSE and UNKNOWN do not match. `ON TRUE` forms a Cartesian product and `ON FALSE` forms no matches.

`USING (k1, k2)` requires each key exactly once on both sides, binds compatible comparison types and combines comparisons with AND. Unqualified `SELECT *` exposes one copy of each shared key, followed by remaining columns in the defined left and right schema order. Qualified stars retain each input's original columns. A full join shared key uses the available left or right value with the bound common type. Right joins expose the preserved right key when the left side is absent.

`NATURAL JOIN` derives keys from all shared column names after binding. No shared names produces a Cartesian product. Schema changes can change natural join predicates and therefore invalidate dependent prepared plans. Duplicate shared names, unknown keys, incompatible comparison types and duplicate aliases must produce binding errors before scanning rows.

#### Required join kinds

| Kind | Match output | Unmatched output | Multiplicity |
| --- | --- | --- | --- |
| CROSS | Every left and right pair | None | Left count multiplied by right count |
| INNER | Every TRUE pair | None | Product of duplicate groups |
| LEFT | Every TRUE pair | One null extended row per unmatched left row | At least left count |
| RIGHT | Every TRUE pair | One null extended row per unmatched right row | At least right count |
| FULL | Every TRUE pair | Both unmatched sides independently | Includes both unmatched sets |
| SEMI | Left rows having any TRUE match | None | Each qualifying left occurrence once |
| ANTI | None | Left rows having no TRUE match | Each qualifying left occurrence once |

Semi and anti schemas contain only left columns. Right columns remain usable inside their join predicates and cannot be projected afterward. Duplicate left rows remain duplicates. Duplicate right matches never multiply semi output. An anti join with ordinary equality retains a null left key because no comparison becomes TRUE, including when the right side contains null. `IS NOT DISTINCT FROM` explicitly enables null matching.

An outer join predicate runs before null extension. A subsequent WHERE predicate runs on the resulting joined row. Predicate pushdown must preserve that distinction. Empty inputs retain declared schemas and nullability metadata. Outer extension makes columns from the optional side nullable even if the source declares them nonnullable.

**RELATIONS-01** verifies duplicate expansion and unmatched preservation.

```sql
SELECT l.k, r.v
FROM (VALUES (1), (1), (2)) l(k)
LEFT JOIN (VALUES (1, 'a'), (1, 'b')) r(k,v) USING (k)
ORDER BY l.k, r.v
```

Expected rows are `(1,'a')` twice, `(1,'b')` twice and `(2,NULL)` once. Replacing LEFT with SEMI and projecting `l.k` returns two occurrences of `1`. Replacing LEFT with ANTI returns one occurrence of `2`.

**RELATIONS-02** verifies null comparison and filter position.

```sql
SELECT l.k
FROM (VALUES (NULL), (1)) l(k)
ANTI JOIN (VALUES (NULL), (1)) r(k) ON l.k = r.k
```

Expected output is one NULL. Changing the predicate to `l.k IS NOT DISTINCT FROM r.k` produces no rows. A LEFT join on FALSE produces one null extended right row for each left occurrence, and `WHERE r.k IS NOT NULL` subsequently removes all such rows.

### 09.3 Lateral relations and correlated table functions

A lateral right relation may reference earlier FROM bindings and produce zero, one or many rows per outer row. Explicit `LATERAL` and implicit lateral references in supported table functions must bind equivalently. Scope flows left to right. Forward references and cycles fail during binding. Scalar subqueries retain scalar cardinality rules and must not accidentally receive lateral table cardinality rules.

CROSS and INNER lateral joins discard outer rows whose dependent relation is empty. LEFT lateral joins emit one null extended row when no dependent row satisfies the ON predicate. Each outer row occurrence remains distinct even if correlation values repeat. A rewrite that caches repeated parameter tuples must reapply their original multiplicity. Volatile expressions, external side effects and cancellation prohibit unsafe reuse or movement.

Correlated table functions receive typed scalar arguments after outer binding. Their declared result schema must be available before row enumeration. A function that requires data dependent schema discovery must complete that discovery before publishing result metadata. Null arguments follow each function's declared null contract. Nested lateral relations must capture the correct outer binding identity through alias shadowing.

**RELATIONS-03** verifies dependent expansion.

```sql
SELECT t.n, g.i
FROM (VALUES (0), (2)) t(n)
LEFT JOIN LATERAL range(t.n) g(i) ON TRUE
ORDER BY t.n, g.i
```

Expected rows are `(0,NULL)`, `(2,0)` and `(2,1)`. CROSS JOIN LATERAL produces only the last two rows. A correlated filter inside the lateral relation is evaluated for each outer occurrence.

**Proposed** physical execution starts with a cancellation aware dependent nested loop and adds decorrelation into ordinary joins, grouping or parameterized scans where equivalence is proven. The optimizer must retain a dependent fallback for correlations it cannot decorrelate. Disposal must close the current inner enumerator before advancing or abandoning the outer enumerator.

### 09.4 Positional joins and ordering

`POSITIONAL JOIN` pairs input rows by zero based encounter position and emits a full outer result. Output length is the maximum of input lengths. Missing trailing rows are null extended. Both empty inputs produce an empty result with a bound schema. Duplicate values do not affect alignment.

Encounter order must derive from each input's logical ordered stream. A parallel exchange must carry sequence information or complete ordered merging before positional pairing. Storage layout and hash iteration are not stable logical ordering contracts. Callers requiring repeatable alignment must supply an ORDER BY with a complete tie breaker inside each operand. A final ORDER BY changes presentation after pairing and does not change which rows were paired.

**RELATIONS-04** verifies trailing extension.

```sql
SELECT a.x, b.y
FROM (VALUES (10), (20), (30)) a(x)
POSITIONAL JOIN (VALUES ('a'), ('b')) b(y)
```

Expected encounter sequence is `(10,'a')`, `(20,'b')`, `(30,NULL)`. Pairing must consume each input once and use bounded buffers. If one side completes, the other side continues with null extension. Cancellation must stop both streams.

### 09.5 ASOF nearest eligible matches

An ASOF join partitions candidates by zero or more equality conditions and uses one ordered comparison to select at most one right row for each left row. With `l.t >= r.t`, choose the largest eligible right time. Strict `>` excludes equal times. With `l.t <= r.t`, choose the smallest eligible right time. Strict `<` excludes equal times. Reversed operand spelling must normalize to the same comparison. ASOF INNER omits unmatched left rows and ASOF LEFT preserves them with null extension.

Additional partition predicates use equality or null safe equality. Ordinary null partition keys and null ordered keys cannot match. A null safe partition key may match another null partition key, while the ordered comparison still requires TRUE. Multiple ordering inequalities, absent ordering comparisons and unsupported residual predicates must fail with a diagnostic identifying the condition.

`USING (symbol, tick)` treats preceding keys as equality keys and the final key as the inclusive backward ordered comparison. Its shared tick projection comes from the left row. Qualified right tick remains separately accessible. Aliases and explicit projections must allow callers to observe both timestamps.

Ties among right rows with identical partition and ordering keys require an explicit contract. **Baseline** selects the first eligible right occurrence in the right input's encounter order for every direction. `AsOfLookup` breaks equal ordering values by encounter position on its linear and sorted index paths. `SqlAsOfJoinTests.EqualTimesSelectFirstEncounteredRightRow` covers forward, backward and strict directions over ascending, descending and unsorted VALUES inputs. `SqlAsOfJoinTests.OrderedRightInputBreaksTies` covers an ordered derived table over a base table with ON partitions and USING. This contract inherits only the encounter order the right input defines. Base tables, views and other inputs without ORDER BY promise no order, so the tied winner is unspecified for them. Storage layout, hash iteration and parallel execution must not be treated as a tie order. Applications needing a business tie breaker should order the right relation with a complete key, or deduplicate or rank it, before joining.

**RELATIONS-05** verifies direction and boundary behavior.

```sql
SELECT l.t, r.t AS matched
FROM (VALUES (0), (3), (4), (8)) l(t)
ASOF LEFT JOIN (VALUES (5), (1), (3)) r(t) ON l.t >= r.t
ORDER BY l.t
```

Expected rows are `(0,NULL)`, `(3,3)`, `(4,3)` and `(8,5)`. Replacing `>=` with `>` changes the match at 3 to 1. Replacing it with `<=` produces `(0,1)`, `(3,3)`, `(4,5)` and `(8,NULL)`.

**Proposed** execution sorts and partitions the right input once, then binary searches each partition, or performs a merge scan when both sides have suitable ordering. Repeatedly sorting the full right input for each left row is unacceptable. Index reuse must respect snapshot identity and collation.

### 09.6 Series, UNNEST and ordinality

`range(stop)`, `range(start,stop)` and `range(start,stop,step)` generate an exclusive upper boundary. `generate_series` includes the boundary when reachable. Default integer start is zero and default step is one. Negative steps descend. A zero step fails. A step pointing away from the stop produces no rows. Arithmetic must check overflow before advancing and must terminate without wrapping. Null arguments yield the function's documented empty or null scalar result according to table or scalar context.

Temporal series require explicit start, stop and interval. Calendar interval advancement follows temporal arithmetic rules, including month ends and timezone transitions. Infinite endpoints, zero effective advancement and incompatible temporal types fail. Generation must remain lazy and cancellation aware even when the mathematical cardinality exceeds memory capacity.

`UNNEST` expands list elements in element order and structures in declared field order. An empty list or null list generates no rows. A list containing NULL generates one null element row. Multiple UNNEST expressions in one SELECT expand side by side to the longest list, padding shorter lists with NULL. Separate lateral table expansions form products according to ordinary join rules. Scalar expressions in a SELECT repeat for each generated row.

Recursive unnest supports explicit recursion and maximum depth. It must preserve the documented distinction between list expansion and structure field expansion. Depth limits must be positive and invalid nested expansion combinations must fail before partial result publication.

`WITH ORDINALITY` adds a one based BIGINT column to table function output. Ordinality is assigned to generated rows before downstream joins and filters. For a correlated invocation it restarts at one for each outer row occurrence. It must remain continuous across internal batches and asynchronous suspension.

**RELATIONS-06** verifies boundaries and padded expansion.

```sql
SELECT * FROM range(1, 6, 2)
SELECT * FROM generate_series(1, 6, 2)
SELECT unnest([1,2,3]) AS a, unnest(['x']) AS b
```

The first two independent statements both yield 1, 3 and 5. A stop of 5 makes the exclusive range yield 1 and 3 while the inclusive series yields 1, 3 and 5. The third yields `(1,'x')`, `(2,NULL)` and `(3,NULL)`.

**RELATIONS-07** verifies table function ordinality.

```sql
SELECT x, ordinality
FROM unnest(['a','b','c']) WITH ORDINALITY AS u(x, ordinality)
WHERE x <> 'b'
ORDER BY ordinality
```

Expected rows are `('a',1)` and `('c',3)`. Filtering must not renumber retained rows.

### 09.7 Set operations

UNION, INTERSECT and EXCEPT bind compatible types by column position. Operand arities must match. Result names come from the first operand. Type unification occurs before duplicate comparison and includes nested values, decimal precision, collations and nullability. Failed conversions must identify the operand and column.

| Operator | Count of a row with left count m and right count n |
| --- | --- |
| UNION | One when m+n is positive |
| UNION ALL | m+n |
| INTERSECT | One when both counts are positive |
| INTERSECT ALL | Minimum of m and n |
| EXCEPT | One when m is positive and n is zero |
| EXCEPT ALL | Maximum of m-n and zero |

Duplicate comparison uses set equality, so corresponding NULL values compare equal for membership and counting. Nested values require the same recursively defined equality and hash rules as grouping. Floating exceptional values must follow the common scalar and grouping contract. A hash collision must always receive an equality check.

`UNION BY NAME` and `UNION ALL BY NAME` align columns by bound identifier names. Missing columns receive typed NULLs. Output begins with first operand names followed by previously unseen later names in encounter order. Ambiguous duplicate names in an operand fail. Alignment happens before type unification and duplicate elimination. BY NAME forms for other operators require an explicit grammar decision and must produce a clear unsupported syntax error until specified.

INTERSECT binds more tightly than UNION and EXCEPT. Equal precedence chains associate left to right. Parentheses override precedence. ORDER BY and LIMIT on the completed set operate on the combined result. Operand local ordering and limits require scoped parentheses. Set operations promise no output order without an applicable ORDER BY.

**RELATIONS-08** verifies counted bags and null equality. For left rows `[1,1,1,2,NULL,NULL]` and right rows `[1,1,3,NULL]`, UNION ALL has ten rows, INTERSECT ALL is `[1,1,NULL]` and EXCEPT ALL is `[1,2,NULL]`. DISTINCT INTERSECT contains 1 and NULL once each. Tests must compare bags unless SQL explicitly orders the result.

```sql
SELECT 1 AS a, 'x' AS b
UNION ALL BY NAME
SELECT 'y' AS b, 2 AS c
```

**RELATIONS-09** expects schema `(a,b,c)` and rows `(1,'x',NULL)` and `(NULL,'y',2)` without an ordering guarantee. Missing fields must have the same bound type as their populated counterpart.

### 09.8 PIVOT and UNPIVOT

PIVOT converts category values into generated columns while aggregating input rows by retained group keys. Support explicit category lists, category aliases, multiple ON expressions, multiple aggregates and explicit GROUP BY. Multiple independent category axes generate their category combinations. A combined category expression creates only categories produced by that expression. Category order and aggregate order determine generated schema order and must be stable.

Simplified PIVOT infers retained grouping columns from input columns not consumed by axes or aggregates. The omitted aggregate defaults to row count. Explicit SQL standard pivot forms must bind into the same logical operator with explicit grouping and category metadata. Missing category groups use each aggregate's empty input result, including NULL for SUM and zero for COUNT.

Dynamic category discovery observes the same statement snapshot as aggregation. Discovery completes before result metadata is exposed. Prepared plans must rebind when category dependent schemas change. Category values, aliases and generated names must obey identifier escaping and collision rules. Large category products must fail under a documented column limit with an actionable error before allocating an unbounded schema.

**RELATIONS-10** verifies fixed category aggregation.

```sql
PIVOT (VALUES ('x','a',2), ('x','a',3), ('x','b',4), ('y','b',2)) t(id,category,n)
ON category IN ('a','b') USING SUM(n) ORDER BY id
```

Expected schema is `(id,a,b)` and rows are `('x',5,4)` and `('y',NULL,2)`. Using COUNT(n) yields `('x',2,1)` and `('y',0,1)`.

UNPIVOT converts selected source columns into category and value columns while repeating retained columns. Support simplified syntax and standard syntax with INCLUDE NULLS and EXCLUDE NULLS. The default excludes null values. Grouped unpivot maps equally sized source column groups into multiple value columns. Every group must match the declared value arity. Each value position has its own common type.

Dynamic column selection resolves against the bound source schema and excludes retained or explicitly excluded columns. Expressions must have declared output types and unambiguous names. A malformed grouping, duplicate source selection or incompatible value type fails during binding. Output schema remains fixed regardless of whether the source has rows.

**RELATIONS-11** verifies excluded nulls.

```sql
UNPIVOT (VALUES (1,10,NULL), (2,20,30)) t(id,a,b)
ON a,b INTO NAME field VALUE amount
```

Expected bag is `(1,'a',10)`, `(2,'a',20)` and `(2,'b',30)`. The equivalent standard INCLUDE NULLS form additionally produces `(1,'b',NULL)`. Grouped two value unpivot must reject any source group with one or three columns.

### 09.9 Physical execution and verification obligations

**Current implementation** uses `VectorJoinIndex<long>` to index `int` and `long` keys for SQL inner, left, right and full equality joins. When another key value appears, including a null-safe null sentinel, the index switches to SQL-comparer-based lookup while retaining its existing duplicate links and without re-enumerating either input. Ordinary null keys do not match; for right and full joins, unmatched right rows with null keys are emitted before the remaining unmatched right rows grouped by key. SQL semi and anti equality joins continue to use hash sets.

**Proposed** equality joins use hash tables with duplicate chains, generic predicate joins use blocked nested loops, and inequality joins gain sorted merge strategies. Semi joins may use key membership sets when no residual predicate needs right payload. Full joins maintain matched build row flags by occurrence rather than by distinct key. Spill partitions must preserve duplicate counts and outer unmatched tracking.

Set DISTINCT operations may use hashing or sorting. ALL intersections and differences require checked occurrence counters. UNION ALL can stream operand batches after schema conversion. PIVOT can lower into grouped conditional aggregates and UNPIVOT can lower into vector expansion with retained row references. These are implementation choices subject to equivalent results and bounded resource behavior.

Every operator must propagate cancellation, release owned streams and temporary spill files, preserve snapshot consistency and report errors through the common query contract. Reactive invalidation must recompute dependent relational results after committed source changes. Incremental implementations must account for transition boundaries, including the first or last semi match and the creation or removal of an outer null extended row.

**RELATIONS-12** requires TUnit coverage with TUnit assertions for empty operands, all null keys, composite null safe keys, repeated left and right duplicates, alias shadowing, schema only queries, cancellation during each input, spilled execution and failed conversions. Run equivalent queries through buffered and streaming paths and compare schemas and bags. Ordered assertions require explicit SQL ordering except for operators whose positional contract itself defines encounter order. Native AOT acceptance must execute representative joins, counted sets, dependent series and dynamic reshaping without runtime code generation.

## Chapter 10 Data types, conversion and comparison

### 10.1 Contract and verified starting point

**Baseline** at `4285590` includes declaration normalization and catalog dimensions in `src/ReactiveDB/SqlTypeInfo.cs`, recursive implicit conversion checks in `src/ReactiveDB/SqlImplicitCast.cs`, and explicit conversion entry points in `src/ReactiveDB/SqlCast.cs`. `tests/ReactiveDB.Tests/SqlNumericCastTests.cs` verifies signed and unsigned CLR integer widths, decimal midpoint rounding away from zero, and null results for failed `TRY_CAST` conversions. `tests/ReactiveDB.Tests/ImplicitCastTests.cs`, `tests/ReactiveDB.Tests/ListCastTests.cs`, and `tests/ReactiveDB.Tests/SqlTemporalCastTests.cs` provide additional conversion coverage. These files establish existing behavior without establishing completeness of the target matrix.

**Target** requires a logical SQL type descriptor independent of CLR runtime values. Every expression, parameter, column, result field, nested child, persisted vector and reactive change record carries a descriptor. It includes identity, nullability, precision, scale, time unit, collation, child descriptors and extension identity where applicable. A boxed CLR value alone cannot determine a SQL type. Both supported target frameworks expose identical logical semantics.

### 10.2 Scalar type to CLR matrix

**Target** uses the following canonical mappings. Nullable value types use `Nullable<T>` at typed API boundaries and validity bitmaps in column buffers. Names described as carriers below define representation requirements rather than existing public classes.

| SQL type and aliases | CLR value or carrier | Domain and representation |
| --- | --- | --- |
| BOOLEAN, BOOL, LOGICAL | bool | False and true, separate null state |
| TINYINT, INT1 | sbyte | Signed 8 bits, -128 through 127 |
| SMALLINT, INT2, INT16, SHORT | short | Signed 16 bits, -32768 through 32767 |
| INTEGER, INT, INT4, INT32, SIGNED | int | Signed 32 bits, -2147483648 through 2147483647 |
| BIGINT, INT8, INT64, LONG | long | Signed 64 bits, -2^63 through 2^63-1 |
| HUGEINT, INT128 | Int128 | Signed 128 bits, -2^127 through 2^127-1 |
| UTINYINT, UINT8 | byte | Unsigned 8 bits, 0 through 255 |
| USMALLINT, UINT16 | ushort | Unsigned 16 bits, 0 through 65535 |
| UINTEGER, UINT32 | uint | Unsigned 32 bits, 0 through 2^32-1 |
| UBIGINT, UINT64 | ulong | Unsigned 64 bits, 0 through 2^64-1 |
| UHUGEINT | UInt128 | Unsigned 128 bits, 0 through 2^128-1 |
| BIGNUM | System.Numerics.BigInteger | Variable length signed integer, subject to the configured digit limit for new conversions and checked calculations |
| FLOAT, REAL, FLOAT4 | float | IEEE binary32, 24 significant binary digits |
| DOUBLE, FLOAT8 | double | IEEE binary64, 53 significant binary digits |
| DECIMAL(p,s), NUMERIC(p,s) | Exact coefficient and scale carrier | 1 <= p <= 38, 0 <= s <= p |
| VARCHAR, TEXT, STRING, CHAR, BPCHAR | string | Unicode text with UTF-8 persisted encoding |
| BLOB, BYTEA, BINARY, VARBINARY | ReadOnlyMemory<byte> | Arbitrary bytes including zero |
| BIT, BITSTRING | Packed bits plus logical length | Arbitrary bit count, distinct from BLOB |
| UUID | Guid | 128 bits with explicitly defined canonical byte ordering |
| DATE | DateOnly when representable, extended date carrier otherwise | Signed day count and infinity markers |
| TIME, TIME WITHOUT TIME ZONE | TimeOnly when representable, time carrier otherwise | Microseconds within a day, preserving accepted boundary values |
| TIME WITH TIME ZONE, TIMETZ | Time and offset carrier | Local time plus numeric UTC offset |
| TIMESTAMP, DATETIME, TIMESTAMP WITHOUT TIME ZONE | Timestamp carrier | Signed microseconds relative to epoch, no zone |
| TIMESTAMP_S | Timestamp carrier | Signed seconds relative to epoch |
| TIMESTAMP_MS | Timestamp carrier | Signed milliseconds relative to epoch |
| TIMESTAMP_NS | Timestamp carrier | Signed nanoseconds relative to epoch |
| TIMESTAMP WITH TIME ZONE, TIMESTAMPTZ | Instant carrier | Signed microseconds relative to epoch |
| INTERVAL | Months, days and microseconds carrier | Three signed independent components |
| ENUM | Enum descriptor and unsigned ordinal | Catalog-defined ordered distinct string labels |
| NULL | Untyped null marker during binding | Becomes contextual nullable type before execution |

`DECIMAL` without parameters means `DECIMAL(18,3)`. A single precision parameter implies scale zero. `CHAR(n)` and `VARCHAR(n)` accept the length annotation without imposing truncation, padding or a maximum character count. This behavior is explicit in catalog metadata and import documentation. Aliases normalize at binding, preserving original spelling only for source display.

The per-handle `bignum_max_digits` setting controls the decimal digit limit for new BIGNUM conversions and checked calculations. `SET bignum_max_digits = integer` and `SET bignum_max_digits TO integer` accept values from 1 through 100,000 inclusive. `RESET bignum_max_digits` restores the default of 100,000. `current_setting('bignum_max_digits')` returns the effective value as an INTEGER. Invalid settings leave the previous value unchanged. When converting decimal text, leading zeros count toward the limit. An optional sign is excluded. Lowering the limit does not prevent existing stored BIGNUM values from being read. The setting is not persisted, and a query captures its handle's value at creation so later changes do not alter that query's limit.

Dates and timestamps require extended carriers because CLR calendar types cannot express the complete SQL domain or infinity. CLR conversion APIs reject values outside their representable domains. They never clamp to `DateTime.MinValue` or silently remove precision. `DateTime.Kind` cannot determine whether an already bound expression is aware. `DateTimeOffset` conversion preserves the instant but does not imply preservation of its presentation offset in TIMESTAMPTZ storage.

#### 10.2.1 Decimal representation

Decimal values store an integer coefficient and descriptor scale. The value equals coefficient multiplied by 10^-s and absolute coefficient must be less than 10^p. Use signed 16-bit coefficients through precision 4, 32-bit through precision 9, 64-bit through precision 18, and 128-bit through precision 38. Intermediate arithmetic may use wider exact integer storage before checked final narrowing. `System.Decimal` is an optional conversion surface only, because its available precision cannot cover every valid 38-digit value.

Addition and subtraction align scales exactly. Multiplication computes an exact product before result precision rules apply. Division returns an approximate floating result under the numeric expression contract. Reducing scale rounds midpoint values away from zero, followed by a range check. Carry from rounding can overflow precision. Decimal metadata cannot be inferred from the shortest printed value, and trailing zeros retain declared scale.

#### 10.2.2 Text, bytes and bit strings

Text decoding rejects malformed UTF-8 unless the particular import operation explicitly requests a replacement policy. SQL text can contain embedded zero characters. Character positions and byte positions remain distinct. Binary-to-text conversions use an explicit documented escape encoding and never the current operating system code page. BLOB comparison uses unsigned lexicographic byte order. BIT persists both significant length and packed bytes, clears unused tail bits, and distinguishes a one-bit value from an eight-bit value with the same numeric magnitude.

UUID text uses canonical hexadecimal groups. Persisted UUID ordering is defined over the SQL logical value, with explicit byte permutation when reading or writing `Guid`. Neither `Guid.ToByteArray()` layout nor host endianness defines on-disk ordering.

### 10.3 Nested, dynamic and extension types

**Target** requires recursively typed nested values with independent validity at every level.

| SQL family | CLR carrier requirements | Constraints |
| --- | --- | --- |
| T[] or LIST(T) | Immutable typed sequence view | Variable length, nullable elements |
| T[n] or ARRAY | Fixed length typed sequence view | Dimension n belongs to the type |
| STRUCT(name T, ...) | Ordered named field carrier | Field names and child descriptors belong to type |
| TUPLE | Ordered positional field carrier | Positional access remains distinct from named binding |
| MAP(K,V) | Ordered entry sequence and key index | Keys unique and non-null, values nullable |
| UNION(name T, ...) | Explicit member tag and payload | Member tag survives a null payload |
| VARIANT | Recursive runtime type tag and payload | Distinguishes missing path, SQL null and present typed value |
| JSON | Validated JSON text or document carrier | Distinct logical identity and null semantics |
| User-defined alias | Underlying carrier and catalog identity | Alias expansion participates in binding |
| Extension type | Registered managed carrier and codec | Stable extension identity and version |

An empty list retains its element descriptor after binding. A null list differs from an empty list and from a list containing null. Struct parent null differs from a present struct whose fields are all null. A union whose selected member contains null retains its member identity. Null map keys and duplicate keys fail construction before publication. Maps cannot use CLR dictionary enumeration order as a persistence contract.

Extension descriptors cover spatial geometry, geographic coordinates, arbitrary precision decimals and future managed extension domains. Enabling an extension supplies its type names, parsers, cast graph, equality, hash, ordering where defined, vector layout and versioned storage codec. Unknown extension data remains identifiable during catalog inspection and fails value materialization with an extension-unavailable error. It cannot become BLOB implicitly. Native libraries and runtime code generation are outside the managed Native AOT implementation contract.

**Proposed** public carriers should use immutable composition with shared descriptor objects and read-only buffer views. Final names require API review. Carrier implementation must avoid reflection-based generic construction during query execution and avoid exposing mutable engine buffers to subscribers.

### 10.4 Conversion and type resolution

**Nested text conversion.** Casting LIST, fixed ARRAY, STRUCT or MAP values to VARCHAR preserves container order and recursively formats their contents. Lists use `[1, NULL]`. Structures and maps use `{'name': value}`. Text children and structure names use single quotes with doubled embedded quotes. SQL null children use `NULL`. Empty lists use `[]` and empty maps use `{}`. CAST, TRY_CAST, `::VARCHAR`, text concatenation and string aggregation share this representation. The list overload of `concat` still produces a list.

**Composite diagnostics.** A strict conversion failure identifies its declared target relative to `$`. Use canonical field names, active declared union members, one-based collection positions and map entry positions with `.key` or `.value`. When the source has no matching declared member, retain the containing target path and a fixed shape description. Never copy an unknown source label, map key, payload or arbitrary child exception text into the diagnostic. Reject extra structure fields in explicit casts while preserving name alignment for set operations. `TRY_CAST` returns SQL null for the entire failed conversion. See the [type and function inventory](docs/TypeFunctionConformanceInventory.md#nested-conversion-diagnostics).

**Target** separates explicit conversion, ordinary implicit conversion, assignment conversion and combination conversion. The binder records which rule selected a conversion, making diagnostics independent of row values.

Ordinary implicit conversion admits identity, untyped null to a contextual nullable target, signed integer widening, unsigned integer widening, unsigned to sufficiently wide signed integer, FLOAT to DOUBLE and compatible recursive widening. Integer or decimal conversion to floating point can lose precision and must be recorded as an allowed numeric promotion. Floating-to-integral conversion and arbitrary value-to-VARCHAR conversion require explicit syntax during ordinary function overload binding. A string literal can acquire a contextual type after validated parsing, while a VARCHAR column does not inherit literal privileges.

Combination conversion applies to comparison, set operations and nested constructors. It computes a common descriptor across every branch before reading rows. Signed and unsigned 64-bit operands combine as HUGEINT when an exact common integer is required. BOOLEAN can combine numerically in combination contexts where the compatibility operator permits it. Such permission does not make BOOLEAN an ordinary implicit argument for every numeric function. Incompatible families fail binding, with both types and the expression location included.

Resolve overloads by exact identity first, then registered conversion cost and specificity. Ties produce ambiguity errors. Parameter constraints accumulate across all uses before execution. A parameter used in incompatible typed contexts fails binding even when its current value is null. CASE, COALESCE, VALUES, UNION and list constructors use the same common-type service, with operator-specific permissions made explicit. Results cannot depend on which row happens to arrive first.

Explicit casts validate the target descriptor before evaluating the source. Invalid precision, unknown type names and invalid nested syntax are binding errors. `TRY_CAST` converts value conversion failures and overflow to a typed SQL null. It does not suppress cancellation, memory exhaustion, corrupt storage, invalid SQL or missing extensions. Recursive `TRY_CAST` failure nulls the entire cast value when any required child conversion fails. Normal CAST reports the failing nested path.

Integer narrowing rounds fractional inputs according to the source numeric rules, checks the rounded value against the destination domain and rejects overflow. String parsing uses invariant culture and consumes the complete token after permitted whitespace. Numeric casts never depend on current thread culture. Negative-to-unsigned conversion rejects negative values, and no integer conversion wraps modulo its width. NaN and infinities fail integral and fixed decimal conversions. FLOAT and DOUBLE retain signed zero and non-finite encodings through storage.

### 10.5 Temporal precision, zones and intervals

**Target** stores timestamp precision in the descriptor and performs unit conversion with checked arithmetic. Conversion from finer to coarser resolution applies the documented timestamp precision rule consistently for positive and negative epoch values. Nanoseconds cannot pass through `DateTime` ticks without an explicit precision-loss policy. Infinity is a logical marker excluded from ordinary epoch arithmetic.

A naive timestamp expresses calendar fields. An aware timestamp expresses an instant. Converting between them requires the session time zone unless the expression explicitly supplies a zone. The zone identifier and time zone data version are part of reproducibility metadata for functions involving civil-time interpretation. Numeric offsets alone cannot implement historical daylight saving rules. Aware comparison and hashing use the instant, while display uses the configured session zone.

Ambiguous and nonexistent civil times follow one consistent documented resolution policy, shared by casts, constructors and zone conversion functions. Parsing an explicit offset resolves an instant without an additional local-zone guess. Date-only conversion from an aware timestamp first computes the date in the applicable zone.

Intervals retain months, days and microseconds separately. Adding one month uses calendar arithmetic, and adding one day across a clock change can differ from adding 24 hours. Interval comparison uses the defined normalization of 30 days per month and 24 hours per day, while application retains original components. Equal comparison values therefore need not have identical effects when added to dates. Hashing follows comparison equality wherever intervals are grouping keys.

### 10.6 Equality, ordering and collations

**Target** implements SQL three-valued logic for scalar comparisons. Any ordinary comparison with SQL null yields unknown. WHERE and join predicates retain only true. `IS NOT DISTINCT FROM` treats two nulls as equal and always produces a non-null Boolean. GROUP BY, DISTINCT and set duplicate elimination group nulls consistently.

Floating equality treats NaN values as equal for SQL comparison and places NaN above all finite values and positive infinity. Positive and negative zero compare equal and hash identically. The same canonical equality must be used by scalar predicates, hash joins, ordered joins, indexes, aggregation and persisted statistics. Raw CLR floating equality helpers cannot define these semantics independently.

Lists and arrays compare lexicographically after child type resolution. When one sequence is an equal prefix, the shorter sorts first. Nested nulls follow the documented nested ordering with null above non-null. Struct comparison visits fields in bound descriptor order. Union ordering considers member order then payload. A type without a registered ordering implementation fails ordered comparison at binding. Equality-only types remain usable in equality contexts when they provide a coherent hash.

Default text comparison uses deterministic binary UTF-8 order. NOCASE, NOACCENT, NFC and registered locale collations carry explicit identities. Collation derivation propagates through expressions, detects conflicting explicit collations, and prevents implicit mixing of incompatible collations. Equal collation keys must produce equal hashes wherever that collation supports equality-based operators. Each operator declares whether it supports a collation, and unsupported combinations fail explicitly. Case folding, accent removal and Unicode normalization are distinct transforms. Persisted collation-dependent indexes include collation implementation versions and require rebuild when comparison behavior changes.

Comparison predicates, literal and subquery membership, simple `CASE`, `nullif`, `greatest`, `least`, extrema, `mode`, distinct aggregates, grouping, ordering, windows, joins and set operations use the collation of either operand. A quantified range, `= ALL` or `<> ANY` requires it on the subquery column because the retained endpoints depend on it. An expression that returns an operand unchanged keeps the collation of that operand, including through correlated references, scalar subqueries, list elements and struct fields. A scalar function that produces new text does not. The LIKE family, `contains`, prefix and suffix predicates match transformed characters and reject locale collations, which define no key for a single character. Operations over code-point classes, original text positions, edit distances, nested equality or value distributions reject every collation other than binary. A binary index cannot answer a collated comparison. `docs/explicit-collate.md` lists the declaration and reason of each operation.

### 10.7 Result schemas and persistence

**Target** binds result schemas before opening an execution cursor. `SELECT CAST(NULL AS DECIMAL(38,12)) WHERE FALSE` produces zero rows with a nullable DECIMAL(38,12) field. Empty and all-null results retain names, widths, scales, nested children and extension identities. Reactive snapshots and deltas share the same descriptor identity until an explicit schema version change.

The `.dbrx` format records logical type identifiers independently of physical encodings. Fixed values use explicitly specified byte order, validity buffers represent nulls separately, and variable values use checked offsets and lengths. Lists store child ranges, structs store child vectors, maps store entry vectors and unions store member tags. A zero-length payload never implies null. Readers validate offsets, tags, dimensions, decimal coefficients and codec versions before exposing values. Nested depth and allocation limits are enforced during decoding and conversion.

Dictionary compression, bit packing and constant vectors preserve logical equality and result metadata. Readers cannot infer ENUM identity from a dictionary compression table. Serialization round trips preserve NaN class semantics, signed zero, bit length, decimal scale, temporal unit, nested validity and extension identity. Framework-specific layout and CLR object serialization cannot become the persisted schema.

### 10.8 Acceptance criteria

**Target** acceptance tests use TUnit and TUnit assertions through the designated test MCP server. The following SQL is executable conformance input, with expected outcomes described after each example.

- **TYPES-01** `SELECT CAST('-128' AS TINYINT), TRY_CAST('128' AS TINYINT), TRY_CAST('-1' AS UTINYINT)` returns -128, null and null with the three declared output types retained.
- **TYPES-02** `SELECT CAST(2.5 AS INTEGER), CAST(-2.5 AS INTEGER)` returns 3 and -3. Repeat at every narrowing boundary and verify rounded overflow errors.
- **TYPES-03** `SELECT CAST('99999999999999999999999999999999999999' AS DECIMAL(38,0))` succeeds exactly. Adding one and narrowing back to DECIMAL(38,0) fails overflow.
- **TYPES-04** `SELECT TRY_CAST('9.995' AS DECIMAL(3,2))` returns typed null because rounding produces 10.00, exceeding precision.
- **TYPES-05** `SELECT CAST(NULL AS DECIMAL(38,12)) WHERE FALSE` returns no rows and a DECIMAL(38,12) descriptor before enumeration.
- **TYPES-06** `SELECT [1::BIGINT, 1::UBIGINT]` resolves its element type as HUGEINT. Verify empty set branches produce the same resolution.
- **TYPES-07** `SELECT CAST([1, NULL] AS BIGINT[])` returns a present two-element list whose second element is null. Persist and reopen it alongside a null list and an empty list.
- **TYPES-08** `SELECT NULL = NULL, NULL IS NOT DISTINCT FROM NULL` returns unknown and true. Grouping two null rows yields one group.
- **TYPES-09** `SELECT 'NaN'::DOUBLE = 'NaN'::DOUBLE, 'NaN'::DOUBLE > 'Infinity'::DOUBLE` returns true and true. Hash grouping and ordered grouping agree.
- **TYPES-10** `SELECT CAST('a' AS VARCHAR(1)), CAST('abc' AS VARCHAR(1))` returns a and abc without padding or truncation.
- **TYPES-11** `SELECT TRY_CAST(['1','bad'] AS INTEGER[])` returns a null list. Normal CAST fails and reports the child position.
- **TYPES-12** `SELECT CAST('00000000-0000-0000-0000-000000000001' AS UUID)` round trips through text, parameters and `.dbrx` without byte permutation errors.
- **TYPES-13** `SELECT TIMESTAMPTZ '2024-01-01 00:00:00+00' = TIMESTAMPTZ '2024-01-01 01:00:00+01'` returns true in every session zone. The equal values hash identically.
- **TYPES-14** `SELECT 'a' COLLATE NOCASE = 'A'` returns true. Exercise every supported collation operator with matching equality and hash behavior, and verify rejected operators report unsupported collation.
- **TYPES-15** `SELECT CAST(NULL AS INTEGER), CAST(NULL AS VARCHAR)` retains different field descriptors despite identical null payloads. Repeat through prepared parameters and reactive subscriptions.
- **TYPES-16** Round trip every type in both matrices through a table, query result and `.dbrx`, including extrema, empty values, null parents, null children and extension-unavailable reads. Run identical fixtures on net10.0 and net11.0 Native AOT builds.

## Chapter 11 Numeric, bit, logical and utility functions

### 11.1 Contract and verified starting point

**Baseline** at `4285590`. `src/ReactiveDB/SqlMath.cs` implements null propagation, numeric promotion and checked integer paths. `src/ReactiveDB/SqlIntegerMath.cs` implements factorial through 33 and gcd/lcm aliases. `src/ReactiveDB/SqlRandom.cs` binds zero-argument random generation. `src/ReactiveDB/SqlUuid.cs` generates versions 4 and 7 and extracts version-7 timestamps. `tests/ReactiveDB.Tests/IntegerMathTests.cs` checks integer domains and overflow. `tests/ReactiveDB.Tests/BitwiseTests.cs` checks precedence, null propagation and shifts. These establish partial coverage. The following catalog is **Target** behavior and requires explicit conformance coverage before implementation status changes.

**Target.** Every overload has a catalog entry with SQL argument types, result type, null policy, volatility, accepted arity and error category. `N` below means a bound numeric type, `I` an integral type and `T` a common bound SQL type. Repeated arguments are resolved once by the binder. Functions reject unsupported types at binding. Numeric strings require the documented conversion rules rather than arbitrary culture-dependent CLR conversion.

Ordinary arithmetic and mathematical functions propagate null. A null argument prevents evaluation of that row's strict kernel. Arity, unresolved-name and incompatible-type errors remain binding errors even when arguments are null. Computation errors identify the expression and retain their SQL error category. Integer arithmetic checks bounds. Floating evaluation preserves signed zero, infinities and NaN where the operation permits them. Decimal operations preserve coefficient precision without a binary floating intermediate.

### 11.2 Arithmetic and decimal calculation

#### 11.2.1 Operator catalog

| Signature | Result and semantics |
| --- | --- |
| `+N`, `-N` | Unary identity and checked negation in the bound numeric domain. Negation of the minimum signed integer overflows. |
| `N + N`, `add(N,N)` | Addition with bound promotion and overflow checks. |
| `N - N`, `subtract(N,N)` | Subtraction with identical operator and function behavior. |
| `N * N`, `multiply(N,N)` | Multiplication with checked exact intermediates. |
| `N / N` | Floating quotient, including integer and decimal arguments. |
| `I // I`, `divide(I,I)` | Integral quotient truncated toward zero. Minimum signed value divided by minus one overflows. |
| `N // N`, `divide(N,N)` | Floating quotient when either input is nonintegral. A zero divisor raises an invalid-input error. |
| `N % N`, `mod(N,N)` | Remainder with the dividend's sign. Exact zero divisors raise invalid-input errors. Floating zero divisors produce NaN under IEEE mode. |
| `N ** N`, `N ^ N`, `pow(N,N)`, `power(N,N)` | Exponentiation yielding DOUBLE. The caret denotes exponentiation. |
| `decimal_division(DECIMAL,DECIMAL[,INTEGER])` | Exact coefficient division with half-even rounding and an optional output scale. |

**Baseline.** As recorded in `docs/Quotients.md`, exact zero divisors for `//` and `%` return SQL null at the reference revision. Keep this behavior for the legacy profile. Introduce the invalid-input behavior in the preceding table through an explicitly versioned arithmetic profile.

**Target.** Default floating `/` produces signed infinity for nonzero divided by zero and NaN for zero divided by zero. Disabling IEEE floating operations makes those cases errors. Integer-division configuration rewrites `/` through the `//` rules before execution. `TRY(expression)` converts eligible row computation errors to null and preserves binding failures.

Decimal addition and subtraction align scales and reserve carry capacity. Multiplication combines coefficient products and scales. Supported precision reaches 38 digits. Overflow occurs when the declared result cannot represent the rounded coefficient. Decimal rounding uses quotient and remainder over powers of ten. CLR `decimal` alone cannot represent the complete domain and must not silently narrow values. Division must explicitly distinguish ordinary floating `/` from `decimal_division`.

**Proposed.** Use `Int128` coefficients with checked wider managed intermediates or `BigInteger` for decimal kernels, cached powers of ten and explicit result metadata. Use precision 38 and a default scale of six for the proposed two-argument overload. The explicit output scale must be a constant between zero and 38. Multiply or divide by the exact required power of ten before the single rounding step. Reject a coefficient that exceeds the result precision. Confirm the metadata against compatibility fixtures before freezing the signature. The required simple default example is `decimal_division(10.00,4.00)` yielding `2.500000`.

#### 11.2.2 Rounding and classification

| Signature | Individual semantics |
| --- | --- |
| `abs(N)`, `@(N)` | Magnitude, preserving the bound domain and rejecting unrepresentable signed minima. |
| `ceil(N)`, `ceiling(N)` | Smallest integral value greater than or equal to the input. |
| `floor(N)` | Greatest integral value less than or equal to the input. |
| `trunc(N)` | Remove the fractional part toward zero. |
| `round(N[,INTEGER])` | Round to the requested decimal position, default zero, with exact ties away from zero. Negative positions round tens, hundreds and larger units. |
| `round_even(N,INTEGER)`, `roundbankers(N,INTEGER)` | Round ties to an even retained digit, accepting negative positions. |
| `even(N)` | Move away from zero to an even integer, retaining an already even integer. |
| `sign(N)` | Return -1, 0 or 1 for negative, zero or positive input. |
| `signbit(FLOAT/DOUBLE)` | Return BOOLEAN reflecting the actual sign bit, including negative zero. |
| `isfinite(FLOAT/DOUBLE)` | True exactly for finite values. |
| `isinf(FLOAT/DOUBLE)` | True for either infinity. |
| `isnan(FLOAT/DOUBLE)` | True exactly for NaN. |
| `nextafter(FLOAT,FLOAT)` | Adjacent representable FLOAT toward the second argument. |
| `nextafter(DOUBLE,DOUBLE)` | Adjacent representable DOUBLE toward the second argument. |

**Extended integer behavior.** For UHUGEINT and BIGNUM, `abs`, `ceil`/`ceiling`, `floor`, `trunc`, `round`, `round_even`/`roundbankers` and `even` operate on the exact integer and preserve its type. Rounding at nonnegative positions leaves the value unchanged; negative positions round exact decimal digits with the specified tie rule. `even` moves an odd value away from zero and checks the result against the domain. `sign` returns -1, 0 or 1 without converting through floating point. These integer values are finite: `isfinite` returns true, and `isinf` and `isnan` return false. All remain strict for null inputs.

`nextafter(x,x)` returns the target value, including its zero sign. NaN input produces NaN. Stepping from zero toward a positive value yields the smallest positive subnormal. Decimal rounding derives ties from exact coefficients. Floating rounding operates on the represented binary value and documents the distinction for inputs such as `2.675`.

### 11.3 Mathematical scalar catalog

**Target.** Unless a FLOAT overload is explicitly cataloged, transcendental numeric inputs convert to DOUBLE and return DOUBLE. Trigonometric inputs and inverse outputs use radians. Nulls propagate for every row in this catalog.

| Signature | Required calculation and boundary |
| --- | --- |
| `sqrt(N)` | Nonnegative square root. Negative finite input is a domain error. |
| `cbrt(N)` | Real cube root including negative inputs. |
| `exp(N)` | Exponential with base e. |
| `ln(N)` | Natural logarithm of a positive value. |
| `log(N)`, `log10(N)` | Base-ten logarithm of a positive value. |
| `log2(N)` | Base-two logarithm of a positive value. |
| `sin(N)` | Sine. |
| `cos(N)` | Cosine. |
| `tan(N)` | Tangent. |
| `cot(N)` | Cotangent computed with explicit pole handling. |
| `asin(N)` | Inverse sine for inputs in [-1,1]. |
| `acos(N)` | Inverse cosine for inputs in [-1,1]. |
| `atan(N)` | Inverse tangent over the real line. |
| `atan2(y N,x N)` | Quadrant-aware angle using the stated argument order and signed-zero handling. |
| `sinh(N)` | Hyperbolic sine. |
| `cosh(N)` | Hyperbolic cosine. |
| `tanh(N)` | Hyperbolic tangent. |
| `asinh(N)` | Inverse hyperbolic sine. |
| `acosh(N)` | Inverse hyperbolic cosine for values at least one. |
| `atanh(N)` | Inverse hyperbolic tangent with explicit endpoint and outside-domain handling. |
| `radians(N)` | Convert degrees by multiplication by pi/180. |
| `degrees(N)` | Convert radians by multiplication by 180/pi. |
| `pi()` | DOUBLE approximation `3.141592653589793`. |
| `gamma(N)` | Gamma extension of factorial with poles at nonpositive integers. |
| `lgamma(N)` | Logarithmic gamma magnitude with explicit pole handling. |
| `factorial(I)`, `I!` | Factorial, with zero factorial one and negative input invalid. Ordinary integer inputs use the existing HUGEINT result and limit of 33; extended integer inputs follow the BIGNUM rules below. |
| `binom(I,I)` | Exact binomial coefficient with checked final range; extended integer inputs follow the BIGNUM rules below. |
| `gcd(I,I)`, `greatest_common_divisor(I,I)` | Nonnegative greatest common divisor, including `gcd(0,0)=0`. |
| `lcm(I,I)`, `least_common_multiple(I,I)` | Nonnegative least common multiple, zero when either input is zero. |
| `fdiv(N,N)` | Floor of the quotient, FLOAT when a FLOAT input occurs without DOUBLE, otherwise DOUBLE. |
| `fmod(N,N)` | Floor-division remainder with the divisor's sign and the same floating result selection as `fdiv`. |

**Extended integer behavior.** When both GCD or LCM operands are UHUGEINT, the result is UHUGEINT and LCM multiplication is checked against the UInt128 range. If either operand is BIGNUM or UHUGEINT is mixed with another integral type, use exact BigInteger magnitudes and return BIGNUM, subject to the 100,000-decimal-digit result ceiling. When any input to `binom` or `factorial`, including postfix `!`, is UHUGEINT or BIGNUM, return a BIGNUM result. Extended factorial accepts nonnegative arguments through 25,205; larger arguments overflow. Extended binomial retains exact cancellation, rejects negative operands and returns zero when k exceeds n. Its result must also fit the 100,000-digit BIGNUM ceiling. No extended integer path converts through floating point.

Factorial postfix binding must be defined in the grammar and tested independently from multiplication. Gcd/lcm compute unsigned magnitudes safely for minimum signed inputs. Lcm divides before multiplying to reduce intermediate overflow. Binomial rejects negative operands, returns zero for `k > n`, uses `min(k,n-k)` when `k <= n` and avoids factorial intermediates. Mathematical domain errors, floating overflow, poles and NaN propagation require individual vectors per overload. Gamma algorithms must include accuracy bounds and reference vectors near poles and large positive arguments.

### 11.4 Integral bit operations

#### 11.4.1 Packed BIT operands

The packed overloads preserve the left operand's logical bit length. Position zero is the most significant bit of the first byte. The final byte uses its high bits first. Clear unused low bits before a result can be compared, hashed or persisted. A zero-length BIT value is valid. A null scalar operand makes the result null.

For `a & b`, `a | b` and `xor(a,b)`, require two BIT operands with equal logical lengths. Equal storage byte counts alone are insufficient. Apply conjunction, inclusive disjunction or exclusive disjunction to each corresponding bit. Reject mixed BIT and integer operands. The unary operator `~a` inverts every logical bit.

For an integral shift count `k`, the bit at output index `i` comes from index `i + k` for `a << k` and `i - k` for `a >> k`. Fill out-of-range positions with zero. Reject negative counts. Compare the original count with the logical width before narrowing it to an index. A shift by at least the width produces an all-zero value of the original length. For example, shifting `101` left by one yields `010`.

#### 11.4.2 Integer operands

**Target.** `I & I`, `I \| I`, `xor(I,I)` and `~I` operate over the bound integral width. Signed values use two's-complement representation. The binary operators first resolve a common integral type. Fractional operands fail binding. `I << I` shifts left with checked representability and `I >> I` performs arithmetic right shift for signed inputs and logical right shift for unsigned inputs. Counts outside the usable width require explicit SQL handling and must never inherit CLR shift-count masking. Preserve baseline boundary vectors when defining the compatibility profile.

`bit_count(I)` counts set bits in fixed-width operands, including sign bits. Thus `bit_count(-1::TINYINT)` is 8 and `bit_count(-1::BIGINT)` is 64. For UHUGEINT it counts the 128-bit unsigned value and returns a SMALLINT (`short`); for BIGNUM it counts bits in the absolute magnitude and returns an INTEGER (`int`). BIT overloads belong to the bit-string type contract and share the name through normal overload resolution. A null input to a binary bit operator yields null.

For binary `&`, `|` and `xor`, UHUGEINT combined with an unsigned integral operand uses UInt128 and returns UHUGEINT. UHUGEINT combined with a signed integral operand, or any operation with a BIGNUM operand, uses BigInteger and returns BIGNUM. BIGNUM results are subject to the 100,000-decimal-digit limit.

When either operand of an integer shift is UHUGEINT or BIGNUM, preserve the left operand's carrier as the result type. A left shift with a negative left operand or negative count overflows. An oversized left shift of a nonzero value overflows, while shifting zero yields zero. A right shift with a negative count yields zero. A fixed-width right shift by at least the carrier width yields zero. BIGNUM right shifts sign-extend. Check counts at their full width before conversion and enforce the 100,000-decimal-digit BIGNUM result limit. Packed BIT shifts continue to reject negative counts as specified in §11.4.1.

For `bitstring_agg`, compare integral values and explicit bounds at their full width, including UHUGEINT and BIGNUM, before deriving positions or checking the output allocation. Reject out-of-range values and ranges that cannot be represented or allocated without narrowing or wrapping their positions.

### 11.5 Comparisons, logic and conditional expressions

**Target.** `=`, `==`, `<>`, `!=`, `<`, `<=`, `>` and `>=` yield nullable BOOLEAN after common-type comparison. Ordinary comparisons involving null yield null. `IS NULL`, `IS NOT NULL`, `IS DISTINCT FROM` and `IS NOT DISTINCT FROM` yield nonnull BOOLEAN. Distinctness considers two nulls equal. Numeric comparisons preserve exact integer and decimal values without converting all keys to DOUBLE. NaNs compare equal to each other and sort above all finite values and infinities. Positive and negative zero compare equal.

`AND`, `OR` and `NOT` implement three-valued logic. False AND unknown is false, true OR unknown is true and NOT unknown remains unknown. `BETWEEN` includes both endpoints and `NOT BETWEEN` applies three-valued negation. `IN` returns true on any match, null when no match exists and a null comparison was encountered, otherwise false. `NOT IN` negates that result. Tuple and nested comparisons use the type chapter's ordering contract.

`CASE WHEN predicate THEN value ... ELSE value END` selects the first true branch. Unknown predicates do not match. Simple `CASE operand WHEN value` uses ordinary equality. `if(BOOLEAN,T,T)` selects its second argument only for true. `ifnull(T,T)` is the two-input `coalesce(T,...)` form. `coalesce` returns the first nonnull argument and requires at least one argument. `nullif(T,T)` returns null for equality and otherwise the first value. `constant_or_null(T,ANY)` returns its first argument unless the second is null. `greatest(T,...)` and `least(T,...)` ignore null arguments and return null when all arguments are null. Both require at least one argument and return the common type.

Conditional branches and coalesce arguments evaluate lazily per selected row after all branches have passed binding. Optimizer folding must preserve guarded errors. `TRY(ANY)` catches eligible conversion, arithmetic and domain errors per row. Its use with volatile expressions or unsupported subqueries must produce the documented binding error. Errors are never swallowed globally.

### 11.6 Random numbers, hashes and identifiers

**Target.** `random() -> DOUBLE` returns a fresh value in [0,1) for each evaluated row. `setseed(DOUBLE) -> NULL` accepts a finite seed in [-1,1] and resets connection-local generator state. Identical seeds and ordered execution produce identical sequences within the documented algorithm version. Random expressions are volatile and cannot be folded, reused between independent calls or reevaluated merely to render a result. Reactive recomputation defines the execution boundary explicitly so subscriptions do not accidentally regenerate unrelated rows.

`hash(ANY,...) -> UBIGINT` hashes typed values with deterministic combination inside a declared engine version. Equal grouping keys must hash equally, including NaNs and signed zeros. Null participates as a typed sentinel. Hash results are not a persistent file-format key unless the algorithm version is stored.

`md5(VARCHAR) -> VARCHAR`, `sha1(VARCHAR) -> VARCHAR` and `sha256(VARCHAR) -> VARCHAR` consume UTF-8 bytes and return lowercase hexadecimal digests. BLOB overloads consume exact bytes. `md5_number(VARCHAR) -> UHUGEINT` exposes the documented 128-bit digest interpretation. `md5_number_lower(VARCHAR)` and `md5_number_upper(VARCHAR)` return the documented lower and upper UBIGINT halves. Endianness must be specified by byte vectors before releasing these numeric overloads. Digests propagate null and must agree across platforms and AOT builds.

Use `sha256()` for new SQL digest comparisons. ReactiveDB supports `sha1()` solely for compatibility with third-party SQL and externally generated digests. Never use SHA-1 for authentication, storage integrity, signing or other security decisions. The two functions produce different values. When migrating a comparison to SHA-256, recompute both sides from the original inputs.

`uuid()`, `uuidv4()` and `gen_random_uuid()` return UUID values with version 4 and RFC variant bits. `uuidv7()` returns version 7 with UTC Unix-millisecond time in its first 48 bits and correctly generated remaining bits. `uuid_extract_version(UUID)` returns the encoded version. `uuid_extract_timestamp(UUID)` returns TIMESTAMP WITH TIME ZONE for version 7 and rejects incompatible versions. Generation is volatile. UUID comparison and serialization use canonical UUID byte order and must not inherit mixed-endian in-memory `Guid` layout.

### 11.7 Type and general utility catalog

**Target.** These signatures compose with the catalog, transaction, settings and I/O chapters.

| Signature | Required behavior |
| --- | --- |
| `typeof(ANY) -> VARCHAR` | Canonical bound SQL type name including decimal and nested parameters, even for a typed null. |
| `pg_typeof(ANY) -> VARCHAR` | Compatibility spelling of the bound type in lowercase. |
| `can_cast_implicitly(ANY,ANY) -> BOOLEAN` | Inspect bound source and target types without attempting a value conversion. |
| `cast_to_type(ANY,ANY) -> T` | Cast the first value to the second expression's bound type. |
| `replace_type(ANY,ANY,ANY)` | Recursively replace matching source field types with the target type, performing required casts. |
| `alias(expression) -> VARCHAR` | Bound alias or expression name without evaluating the expression for its value. |
| `error(VARCHAR)` | Raise an invalid-input error containing the supplied message when evaluated. |
| `stats(expression)` | Structured statistics for the bound expression with explicit unknown fields. |
| `equi_width_bins(N,N,INTEGER,BOOLEAN)` | Ascending equal-width histogram boundaries, optionally adjusted to convenient display boundaries. |
| `is_histogram_other_bin(ANY) -> BOOLEAN` | Identify the type's histogram catch-all boundary. |
| `create_sort_key(ANY,VARCHAR,...) -> BLOB` | Encode values with explicit direction and null-order specifiers for lexicographic ordering. |
| `icu_sort_key(VARCHAR,VARCHAR) -> BLOB` | Collation key for the requested locale under a versioned managed collation contract. |
| `format_bytes(BIGINT)`, `formatReadableSize(BIGINT)` | Human-readable binary byte size. |
| `formatReadableDecimalSize(BIGINT)` | Human-readable decimal byte size. |
| `parse_formatted_bytes(VARCHAR) -> UBIGINT` | Parse supported unit suffixes and reject overflow or malformed quantities. |
| `checkpoint([VARCHAR])`, `force_checkpoint([VARCHAR])` | Invoke the storage chapter's checkpoint and coordination rules. |
| `nextval(VARCHAR)`, `currval(VARCHAR)` | Advance or read sequence state under the sequence contract. |
| `current_query() -> VARCHAR` | Return the currently executing SQL text. |
| `txid_current() -> UBIGINT` | Obtain the current transaction identifier, allocating one if necessary. |
| `version() -> VARCHAR` | Return the ReactiveDB engine version. |
| `sleep_ms(BIGINT) -> NULL` | Delay by nonnegative milliseconds with cancellation support. |

Session setting accessors, variables, dynamic query execution and environment identity functions use the dedicated operational chapter. Utility registration must make ownership explicit so aliases and overloads cannot be omitted between chapters. Managed sort-key composition must preserve nested type ordering, null positions, descending order and decimal precision. Locale support requires a managed, deployment-stable data source compatible with Native AOT.

### 11.8 Acceptance criteria

**Target.** Execute the following as SQL conformance cases using TUnit through the required test MCP server and only TUnit assertions. Validate SQL result types separately from displayed values. No test execution is claimed by this specification.

- **MATH-01** `SELECT 5/2, -7//2, -7%2, pow(3,4)` yields `2.5, -3, -1, 81.0`, with the last result DOUBLE.
- **MATH-02** `SELECT TRY(5//0), TRY(5%0), NULL+1` yields three nulls. `SELECT 1.0/0.0` yields positive infinity under default IEEE mode.
- **MATH-03** `SELECT round(2.5,0), round(-2.5,0), round_even(2.5,0), round(125,-1)` yields `3, -3, 2, 130`.
- **MATH-04** `SELECT factorial(0), factorial(5), gcd(-12,18), lcm(0,7), binom(5,2)` yields `1,120,6,0,10`. `factorial(34)` overflows.
- **MATH-05** `SELECT cbrt(-8), sqrt(9), log(100), log2(8), ln(1)` yields `-2,3,2,3,0` within the documented floating tolerance.
- **MATH-06** `SELECT 6&3, 6\|3, xor(6,3), bit_count(-1::TINYINT)` yields `2,7,5,8`. Remove the Markdown escape before executing the OR expression.
- **MATH-07** `SELECT FALSE AND NULL, TRUE OR NULL, NOT NULL, NULL IS NOT DISTINCT FROM NULL` yields `false,true,NULL,true`.
- **MATH-08** `SELECT coalesce(NULL,7), nullif(7,7), greatest(NULL,4,2), if(NULL,1,2)` yields `7,NULL,4,2`.
- **MATH-09** `SELECT CASE WHEN TRUE THEN 1 ELSE error('unselected') END` yields 1 without invoking the error branch.
- **MATH-10** `SELECT md5(''), sha256('')` yields `d41d8cd98f00b204e9800998ecf8427e` and `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`.
- **MATH-11** `SELECT uuid_extract_version(uuidv4()), uuid_extract_version(uuidv7())` yields `4,7`. Generated version-7 timestamps lie inside the measured execution interval at millisecond precision.
- **MATH-12** `SELECT typeof(NULL::DECIMAL(18,4)), can_cast_implicitly(1::INTEGER,1::BIGINT)` yields `DECIMAL(18,4),true`.
- **MATH-13** Repeating seed initialization and an ordered random query reproduces the sequence, every sample satisfies `0 <= x AND x < 1`, and independent connections have isolated state.
- **MATH-14** Execute exact arithmetic, signed-zero, NaN, decimal overflow, hash and UUID vectors on net10.0 and net11.0 Native AOT builds. Persisted `.dbrx` values round-trip without losing decimal coefficients or UUID byte order.

- **MATH-15** Exercise extended `abs`, rounding, `even`, `sign` and finite predicates on values above 2^53, negative BIGNUM values and UHUGEINT boundaries. Check exact results, preserved types, null propagation and checked UHUGEINT overflow.
- **MATH-16** Verify `bit_count` for the UHUGEINT maximum and positive and negative BIGNUM magnitudes, including result types. Check UHUGEINT GCD/LCM result types and LCM overflow, mixed integral promotion to BIGNUM, and exact extended binomial and factorial results. Test factorial 25,205 and 25,206, postfix `!`, and the 100,000-digit BIGNUM ceiling.
- **MATH-17** Check extended bitwise promotion for UHUGEINT with unsigned and signed operands and for BIGNUM. Verify shift result carriers, negative and oversized counts, left-shift overflow, sign-extending BIGNUM right shifts, packed BIT negative-count rejection and the BIGNUM digit limit. Exercise `bitstring_agg` with full-width values and bounds, including ranges and positions that cannot be allocated.

## Chapter 12 Text, binary, regex and path functions

### 12.1 Contract and verified starting point

**Baseline** at `4285590` includes text slicing, Unicode helpers, concatenation, padding, trimming and splitting in `src/ReactiveDB/SqlText.cs`, `src/ReactiveDB/SqlTextSlice.cs`, `src/ReactiveDB/SqlTextCode.cs`, `src/ReactiveDB/SqlTextConcat.cs`, `src/ReactiveDB/SqlTextPadding.cs`, `src/ReactiveDB/SqlTextTrim.cs` and `src/ReactiveDB/SqlTextSplit.cs`. `docs/TextFunctions.md` describes scalar indexing and grapheme variants. `tests/ReactiveDB.Tests/BlobFunctionTests.cs` verifies UTF-8 and Base64 round trips, detached binary concatenation and strict decoding failures. `tests/ReactiveDB.Tests/RegexFunctionTests.cs` verifies search, full matching, literal and case options, nulls and invalid-pattern errors. Portable path binding exists in `src/ReactiveDB/SqlPathFunctions.cs`. Formatting exists in `src/ReactiveDB/SqlStringFormat.cs`, with coverage in `tests/ReactiveDB.Tests/StringFormatTests.cs` and `tests/ReactiveDB.Tests/StringFormatExpansionTests.cs`. These observations establish function families, without asserting complete conformance for every overload below.

**Target** applies throughout the remaining chapter. `S` denotes VARCHAR, `B` denotes BLOB and `I` denotes an integral SQL argument. Counts and positions return BIGINT unless an explicit return type is specified. Aliases share binding, coercion, null handling and diagnostics. Function names bind without case sensitivity. Invalid arity and incompatible types fail during binding. Malformed data and invalid dynamic options fail during evaluation with a stable SQL error category and expression context.

Ordinary scalar functions propagate any null required argument. An omitted optional argument receives its documented default. An explicitly null optional argument propagates null. Exceptions are concatenation and extrema as specified below. No function silently substitutes an empty value for null. Embedded U+0000 is ordinary text and must survive storage and parameter round trips.

Text uses valid Unicode scalar sequences and canonical UTF-8 for byte-oriented operations. Scalar indexing must never expose half a surrogate pair. Grapheme operations use extended grapheme clusters with a declared Unicode version. Normalization is explicit. Binary comparison, replacement and search do not normalize text. Each function declares whether a collation is supported or rejected. A function whose result does not depend on text comparison accepts any collation and does not pass it to its result. No comparison silently discards a collation. Section 10.6 defines the groups. Result sizes use checked arithmetic and configured allocation limits.

### 12.2 Scalar and grapheme addressing

| Signatures and aliases | Required result |
| --- | --- |
| `length(S)`, `len`, `char_length`, `character_length` | Scalar count |
| `length_grapheme(S)` | Extended grapheme count |
| `strlen(S)` | UTF-8 byte count |
| `bit_length(S)` | Eight times UTF-8 byte count |
| `ascii(S)`, `unicode(S)`, `ord(S)` | INTEGER code point of first scalar, with `ord` sharing `unicode` semantics |
| `chr(I)` | One scalar encoded as S |
| `array_extract(S,I)`, `S[I]` | Single scalar using one-based addressing |
| `substring(S,I[,I])`, `substr` | Scalar substring |
| `substring_grapheme(S,I[,I])` | Grapheme substring |
| `left(S,I)`, `right(S,I)` | Prefix or suffix by scalar count |
| `left_grapheme(S,I)`, `right_grapheme(S,I)` | Prefix or suffix by grapheme count |
| `array_slice(S,I,I[,I])`, `list_slice`, `S[begin:end:step]` | Inclusive slice with optional nonzero stride |
| `reverse(S)` | Reverse scalar order |

Negative substring starts count backwards from the end. A positive length reads forward. A negative length reads the preceding units and retains their original order. Start zero has the compatibility offset immediately before position one, so `substring('abc',0,2)` yields `a`. Missing length reads to the end. Clip bounds before materializing output. Zero count produces empty text. Negative `left` count removes units from the right and negative `right` removes units from the left. Excessive removal produces empty text. Reject the minimum signed integer only if its required conversion cannot be represented, without overflowing while negating it.

Index zero and out-of-range extraction return null. Negative extraction addresses from the end. Slices support omitted endpoints, negative endpoints and negative stride, retain the slice convention defined for nested values, and return empty text for empty ranges. Explicit null endpoints in function syntax yield null. A zero stride is an error. `chr` rejects negative values, surrogate code points and values greater than U+10FFFF. Empty input to `unicode` and `ascii` returns -1.

### 12.3 Editing, joining and comparisons

| Signatures | Semantics |
| --- | --- |
| `lower(S)`, `lcase(S)`, `upper(S)`, `ucase(S)` | Declared Unicode case mapping independent of process culture |
| `nfc_normalize(S)` | Canonical composition, idempotent |
| `strip_accents(S)` | Accent removal under a versioned mapping |
| `concat(value,...)` | Bind a homogeneous text or list family and skip null operands |
| `concat_ws(S,value,...)` | Join non-null text operands with the separator |
| `S \|\| S`, `B \|\| B` | Strict binary concatenation preserving operand order |
| `repeat(S,I)` | Concatenate count copies |
| `replace(S,S,S)` | Left-to-right non-overlapping literal replacement |
| `translate(S,from,to)` | Per-scalar positional mapping and deletion |
| `trim(S[,S])`, `ltrim(S[,S])`, `rtrim(S[,S])` | Remove members of a scalar set from the selected ends |
| `lpad(S,I,S)`, `rpad(S,I,S)` | Reach target scalar width by cycling the pad string |
| `contains(S,S)` | Ordinal substring predicate |
| `starts_with(S,S)`, `prefix(S,S)`, `S ^@ S` | Ordinal prefix predicate |
| `ends_with(S,S)`, `suffix(S,S)` | Ordinal suffix predicate |
| `instr(S,S)`, `strpos(S,S)`, `position(S,S)` | First scalar position, zero if absent |
| `position(needle IN haystack)` | Same search with syntactic operand reordering |
| `least(S,...)`, `greatest(S,...)` | Binary lexicographic extrema, skip nulls and return null if all null |

An empty search string matches at position one and satisfies all three predicates. `concat(NULL,NULL)` produces empty text after overload resolution. A null separator makes `concat_ws` null. Empty non-null operands still participate in separator placement. Text concatenation accepts values only through documented binder casts, without calling arbitrary object formatting methods.

`replace` with empty source leaves input unchanged. `translate` examines the original scalar once, uses the first mapping for repeated source characters, and deletes characters whose source position exceeds the destination length. The default trim set is U+0020. An empty trim set leaves input unchanged. Padding truncates excess input from the right, including for left padding. Zero or negative target width produces empty text. Empty padding is an error when expansion is needed. Nonpositive repeat count produces empty text. Accent removal requires conformance fixtures for combining marks, precomposed letters and letters without canonical decompositions.

### 12.4 Tokenization

`string_split(S,S) -> LIST<VARCHAR>` has aliases `split`, `str_split` and `string_to_array`. Literal delimiters may contain multiple scalars. Preserve leading, adjacent and trailing empty fields. An empty delimiter splits into scalars. Null input or delimiter returns null. `split_part(S,S,I) -> S` selects a one-based field, supports negative indices from the end, returns empty text outside the field range and rejects zero.

`string_split_regex(S,S[,options]) -> LIST<VARCHAR>` has aliases `str_split_regex` and `regexp_split_to_array`. `regexp_split_to_table(S,S[,options])` emits each field as a row in source order. Capturing delimiters do not become output fields. Empty-match handling must use scalar-safe progress, avoid infinite loops and have independent fixtures for empty input, anchors and boundaries. Correlated table splitting inherits the enclosing query's ordering guarantees and cancellation behavior.

### 12.5 Pattern operators

`LIKE`, `NOT LIKE`, `ILIKE` and `NOT ILIKE` match the whole input. Percent matches any scalar sequence, including empty text, and underscore matches one scalar. Ordinary newline is eligible for both wildcards. `ESCAPE` selects either one scalar or the empty escape designation. Reject a multi-scalar escape and a dangling active escape. The functions `like_escape(S,S,S)`, `not_like_escape(S,S,S)`, `ilike_escape(S,S,S)` and `not_ilike_escape(S,S,S)` have identical behavior to their operator forms. Null remains unknown through negation. An explicit collation transforms the text and the pattern before matching, so underscore matches one transformed scalar. The escape operand cannot have a collation. Case-insensitive matching follows the declared collation or locale contract and must be reproducible in persisted query plans.

`GLOB` and its operator spelling `~~~` match whole inputs with star, question mark and bracket classes. Support class negation, ranges and literal escaping through bracket syntax. Filesystem glob expansion uses the file provider contract and does not inherit scalar path traversal authority from a successful match. `SIMILAR TO` and `NOT SIMILAR TO` use whole-input regular-expression matching. These functions and operators reject every collation other than binary. Operator aliases `~~`, `!~~`, `~~*` and `!~~*` bind to LIKE family semantics. Regex operators `~` and `!~` use whole-input matching where exposed.

### 12.6 Regular expressions

#### 12.6.1 Surface and result shapes

| Signature | Result |
| --- | --- |
| `regexp_matches(S,pattern[,options])` | BOOLEAN existence of a matching subsequence |
| `regexp_full_match(S,pattern[,options])` | BOOLEAN match covering the entire input |
| `regexp_extract(S,pattern[,group=0][,options])` | S selected capture from first match |
| `regexp_extract(S,pattern,name_list[,options])` | STRUCT of captures in supplied field order |
| `regexp_extract_all(S,pattern[,group=0][,options])` | LIST of selected captures from non-overlapping matches |
| `regexp_extract_all(S,pattern,name_list[,options])` | LIST of capture structs |
| `regexp_replace(S,pattern,replacement[,options])` | S after replacement |
| `regexp_escape(S)` | S usable as a literal pattern |

Numeric capture selectors and name lists are bind-time constants. Group zero means the entire match. Validate capture range, duplicate struct field names and insufficient capture count before evaluating rows. No match produces empty text for scalar extraction, a struct containing empty fields for struct extraction, and an empty list for extraction-all. An unmatched optional capture produces empty text. Null input produces a null result of the bound shape.

#### 12.6.2 Grammar, options and execution

Provide a pure C# expression engine with bounded execution, ordinary groups, alternation, character classes, Unicode properties, anchors, greedy and lazy repetition and bounded repeats. Reject unsupported backreferences and lookaround in patterns with explicit diagnostics. Do not silently accept additional constructs because a platform regex library accepts them. Pattern matching must preserve scalar boundaries while returning capture text exactly as originally encoded.

Options are a compact string. `c` enables case-sensitive matching, `i` enables insensitive matching and the last of these wins. `l` treats the pattern literally. `s` permits dot to match newline. `m`, `n` and `p` select compatibility newline-sensitive modes with separate anchor and dot fixtures. Default dot excludes newline. `g` enables global replacement and is rejected where the function does not support it. Unknown options fail. Replacement defaults to the first match and recognizes backslash capture references one through nine. Literal backslashes require replacement escaping. Invalid replacement references fail deterministically.

Global matching advances at least one scalar after an empty match while preserving the characters passed during advancement. Cancellation checks apply during compilation and scanning, including repeated searches for a single row. Cache keys include pattern, options, Unicode version and semantic mode. Bound cache memory and do not retain query inputs. Prefix extraction and literal rewrites are permitted only when options and anchor semantics prove equivalence.

**Proposed** implementation uses a tagged finite-state matcher with capture tracking and a bounded compiled-pattern cache. This choice requires benchmarking against adversarial alternation, large repetitions and many distinct row-dependent patterns before adoption.

### 12.7 Binary conversion, encoding and digests

| Signatures | Required behavior |
| --- | --- |
| `encode(S) -> B` | UTF-8 without a byte-order marker |
| `decode(B[,on_error]) -> S` | UTF-8 decoding with explicit invalid-byte policy |
| `octet_length(B) -> BIGINT` | Exact byte count |
| `to_base64(B) -> S`, `base64` | Standard padded Base64 without line breaks |
| `from_base64(S) -> B` | Decode standard Base64, reject malformed input |
| `hex(S or B or integer) -> S`, `to_hex` | Uppercase hexadecimal representation |
| `bin(S or B or integer) -> S`, `to_binary` | Binary representation |
| `unhex(S) -> B`, `from_hex` | Decode hexadecimal, accepting either letter case |
| `unbin(S) -> B`, `from_binary` | Decode binary digits |
| `url_encode(S) -> S` | Percent-encode UTF-8 bytes with uppercase hexadecimal escapes |
| `url_decode(S) -> S` | Decode percent bytes then validate UTF-8 |
| `to_base(integer,radix[,min_length]) -> S` | Radix conversion with optional leading zero padding |
| `md5(S or B) -> S` | 32 lowercase hexadecimal digest digits |
| `sha1(S or B) -> S` | 40 lowercase hexadecimal digest digits for third-party SQL compatibility only |
| `sha256(S or B) -> S` | 64 lowercase hexadecimal digest digits |
| `md5_number(S or B) -> UHUGEINT` | Digest bytes interpreted as an unsigned little-endian integer |
| `md5_number_lower(S or B) -> UBIGINT` | Final eight digest bytes interpreted little-endian |
| `md5_number_upper(S or B) -> UBIGINT` | First eight digest bytes interpreted little-endian |
| `hash(value,...) -> UBIGINT` | Typed noncryptographic combination under a versioned algorithm |

`decode` defaults to `strict`, which rejects invalid UTF-8. `replace` substitutes a question mark for each invalid sequence and `ignore` discards invalid sequences. Reject unknown policies. Binary results own immutable detached buffers. Encoding functions preserve zero bytes. Hexadecimal decoding accepts an odd leading nibble by treating it as zero-prefixed. Binary decoding similarly zero-pads the leading partial byte. Invalid digits fail. Text hex and binary conversions use UTF-8 bytes, while integer variants follow signed-width compatibility rules and require fixtures for every integer width.

URL encoding preserves unreserved ASCII and encodes spaces as `%20`. URL decoding does not convert a literal plus to a space. Reject truncated escapes, nonhex escapes and invalid resulting UTF-8. No URL parser, network access or normalization is involved. `to_base` supports radices 2 through 36 and uppercase digits, rejects invalid radices and checks output width. Digest text overloads hash UTF-8 bytes without normalization. Digest null propagates. `hash` includes typed nulls and cannot serve as a persisted format identity unless its version is recorded.

### 12.8 Formatting and path parsing

`format(template,...) -> S` supports automatic or explicit positional brace fields, escaped braces, fill, alignment, sign, alternate form, zero padding, width, precision and compatible numeric presentation codes. Reject mixed numbering styles, missing arguments, malformed braces and incompatible presentation types. `printf(template,...) -> S` supports percent escaping, flags, widths, precision, positional selectors and supported integer, floating-point and string conversions. Reject pointer dereference and output-count conversion. Implement formatting directly in managed code with invariant numeric behavior and bounded width and precision. Check cancellation and the total text length before each field is appended. A width or precision outside the integer range is an invalid specification.

`format_bytes(I) -> S` has aliases `formatReadableSize` and `pg_size_pretty` and uses powers of 1024 with IEC unit suffixes. `formatReadableDecimalSize(I) -> S` uses powers of 1000 with decimal suffixes. Values that are not numeric fail with a conversion error. Specify rounding consistently at unit boundaries and include negative and maximum-width integers. `bar(x,min,max[,width=80]) -> S` renders a clamped fractional Unicode bar and validates finite bounds, positive range and bounded nonnegative width.

`parse_dirname(S[,separator]) -> S` returns the first directory component or a root marker. `parse_dirpath(S[,separator]) -> S` returns the prefix preceding the final separator. `parse_filename(S[,trim_extension=false][,separator]) -> S` returns the final component and optionally removes its final extension. `parse_path(S[,separator]) -> LIST<VARCHAR>` returns ordered components with a root marker where applicable. Separator values are `both_slash`, the default, `forward_slash`, `backslash` and `system`. Explicit modes behave identically across operating systems. `system` uses the host's declared path separator behavior. Unknown values fail. Parsing is lexical and performs no filesystem access, symlink resolution, dot-segment normalization or environment expansion. Preserve drive and network-root information according to explicit fixtures. Trailing separators produce an empty filename. Extension removal uses the final dot and requires fixtures for hidden names and trailing dots.

`read_text(source)` and `read_blob(source)` expose file content through the external I/O provider. Scalar and relation overloads must remain distinct in the catalog. Text reading validates UTF-8 before returning data. File listing, access policy, metadata columns, glob expansion, missing-file behavior and cancellation follow the external I/O chapter. Persisted `.dbrx` values retain exact text or binary content and do not preserve an implicit connection to a source file.

### 12.9 Acceptance criteria

All examples are SQL expressions executable as a `SELECT` projection. Conformance tests use TUnit assertions and the configured test MCP runner.

- **STRINGS-01** `length('é😀')`, `strlen('é😀')`, `bit_length('é😀')` return `2`, `6`, `48` respectively.
- **STRINGS-02** `length('é')` returns `2`, `length_grapheme('é')` returns `1` and `nfc_normalize('é')` returns `é`.
- **STRINGS-03** `substring('abcdef',4,-2)` returns `bc`, `left('😀cat',1)` returns `😀` and `right_grapheme('a👩‍💻',1)` returns `👩‍💻`.
- **STRINGS-04** `concat('a',NULL,'b')` returns `ab`, `concat_ws(',', 'a',NULL,'')` returns `a,`, and `'a' || NULL` returns null.
- **STRINGS-05** `translate('abcaba','ab','X')` returns `XcXX`, `replace('aaaa','aa','b')` returns `bb`, and `lpad('ab',5,'xy')` returns `xyxab`.
- **STRINGS-06** `string_split(',a,,',',')` returns `['','a','','']`, `split_part('a,b',',',-1)` returns `b` and index zero raises an invalid-argument error.
- **STRINGS-07** `like_escape('a%c','a$%c','$')` returns true, `'😀' LIKE '_'` returns true and `NULL NOT LIKE '%'` returns null.
- **STRINGS-08** `regexp_matches('abc123','[0-9]+')` returns true and `regexp_full_match('abc123','[0-9]+')` returns false.
- **STRINGS-09** `regexp_extract('a1b2','([0-9])',1)` returns `1`, the corresponding `regexp_extract_all` returns `['1','2']`, and extracting from `abc` returns empty text.
- **STRINGS-10** `regexp_replace('aba','a','x')` returns `xba` and the same call with option `g` returns `xbx`. An invalid pattern `[` and unknown option `z` raise errors.
- **STRINGS-11** `decode(encode('é😀'))` returns `é😀`, `base64(encode('hi'))` returns `aGk=` and strict `decode(from_base64('/w=='))` raises an invalid-encoding error.
- **STRINGS-12** `hex(encode('é'))` returns `C3A9`, `decode(unhex('6869'))` returns `hi` and `decode(unbin('01101000'))` returns `h`.
- **STRINGS-13** `url_encode('a b+')` returns `a%20b%2B`, `url_decode('a+b')` returns `a+b` and `url_decode('%GG')` raises an invalid-encoding error.
- **STRINGS-14** `md5('abc')` returns `900150983cd24fb0d6963f7d28e17f72`. `md5_number('abc')` returns `152195979970564155685860391459828531600`.
- **STRINGS-15** `format('{}-{}','x',2)` returns `x-2`, `printf('%04d',7)` returns `0007` and malformed templates raise errors without partial output.
- **STRINGS-16** `parse_filename('/a/b.txt',true,'forward_slash')` returns `b`, `parse_dirpath('/a/b.txt','forward_slash')` returns `/a` and `parse_filename('/a/','forward_slash')` must be rejected if the selected overload expects a Boolean second argument.
- **STRINGS-17** Every alias produces the same result and SQL type as its canonical function for empty input, null, astral text and malformed arguments. Repeat under Native AOT on both target frameworks and under at least two process cultures.
- **STRINGS-18** Cancel adversarial regex and oversized formatting requests within configured budgets. Verify immutable binary ownership by mutating caller-owned input buffers after evaluation, and verify exact Unicode and BLOB round trips through `.dbrx` reopen.

## Chapter 13 Temporal and interval functions

### 13.1 Contract and verified starting point

**Baseline** at `4285590` includes ISO conversions in `src/ReactiveDB/SqlTemporal.cs`, named-zone conversion through `TimeZoneInfo` in `src/ReactiveDB/SqlTimezone.cs`, and a three-component `Interval` in `src/ReactiveDB/Interval.cs`. That interval already compares and hashes using a 30-day month comparison magnitude. Calendar arithmetic, extraction, parsing, formatting, buckets, constructors and series have dedicated source files including `SqlCalendarMath.cs`, `SqlDateParts.cs`, `SqlDateParse.cs`, `SqlDateFormat.cs`, `SqlTimeBucket.cs` and `SqlTemporalSeries.cs` under `src/ReactiveDB`. Focused test evidence exists in `tests/ReactiveDB.Tests/CalendarMathTests.cs`, `DateFormatTests.cs`, `TimezoneTests.cs`, `TimeBucketTests.cs` and `SqlTemporalSeriesTests.cs`. These establish feature footholds. They do not establish complete range, calendar or zone compatibility.

**Target** throughout the remaining chapter is required behavior. All signatures are SQL signatures. `T` denotes a supported temporal type, `I` an interval, and `Z` a timestamp with time zone. A function family must publish individual overloads and reject unsupported combinations during binding. Null inputs propagate except explicitly documented selection functions. Invalid fields, dates, formats and zones raise typed conversion or binding errors. Overflow raises a range error and never wraps. Try variants return null for input conversion failures while retaining binding errors.

Temporal evaluation must be identical on net10.0 and net11.0 under Native AOT. Storage in `.dbrx` must retain type, precision, interval components and infinity tags. Host locale and host local zone must not silently influence results. A reactive query captures its transaction clock and temporal settings with its evaluation context. Subscription notifications cannot change `now()` without a new evaluation transaction.

### 13.2 Calendar, clock and precision model

Dates use the proleptic Gregorian calendar with leap years divisible by four except centuries indivisible by 400. Historical calendar cutovers are absent. ISO week one contains January 4 and weeks start Monday. BC input and output must map consistently to the internal astronomical year representation, including arithmetic through the era boundary. Exposed SQL year labels must follow the selected compatibility convention. No algorithm may depend on the year 1 through 9999 restriction of `DateTime`.

`DATE` denotes a calendar day. `TIME` denotes a microsecond clock value. `TIMESTAMP_S`, `TIMESTAMP_MS`, `TIMESTAMP` and `TIMESTAMP_NS` use seconds, milliseconds, microseconds and nanoseconds respectively since the Unix epoch on an unzoned civil timeline. `TIMESTAMPTZ` stores an absolute microsecond instant. A zone identifier is evaluation context and is not embedded in that scalar. `TIMETZ` retains clock and numeric offset and requires a deterministic total comparison key. A date promotes to midnight when required by an overload. Converting a zoned instant to a date uses the session zone.

Positive and negative infinity must be supported for dates and timestamps. `isfinite(T)` and `isinf(T)` return booleans. Ordering places negative infinity before finite values and positive infinity after them. Adding a finite interval preserves an infinite timestamp. Field extraction and constructors requiring finite decompositions return null or raise their documented conversion error rather than inventing a year. Finite range limits and sentinel encodings must be published in the type catalog and checked before narrowing integer arithmetic.

Leap seconds do not create an additional representable epoch second. Parsing second 60 must follow a documented normalization or rejection rule consistently across casts and format parsing. Fractional precision loss must have one explicit conversion rule per source and destination pair. Nanosecond arithmetic cannot pass through a microsecond intermediate. Negative epoch conversion must use mathematical floor when locating a containing second or day.

Extended ISO casts use the proleptic Gregorian calendar. They accept signed astronomical years and a trailing ` BC` era label; year zero denotes 1 BC. Canonical display uses an unsigned year and appends ` BC` where applicable. DATE permits Unix epoch day counts from -2147483647 through 2147483646. Timestamp units permit signed 64-bit counts from -9223372036854775807 through 9223372036854775806. The signed extrema of each logical domain are reserved for the two infinity markers, not accepted as finite epoch constructor inputs. The SQL journal and checkpoint encode these markers as `-infinity` and `infinity` under the declared column type; finite timestamps round-trip via invariant ISO text, retaining up to nine fractional digits.

ISO casts reject second 60. Timestamp casts to coarser units floor toward the containing unit, including before the epoch. This is distinct from `epoch_ms(timestamp)`, which rounds to the nearest millisecond with midpoint ties away from the epoch, and `to_timestamp(seconds)`, which rounds fractional seconds to microseconds with midpoint ties to even.

### 13.3 Constructors and clocks

| Signature | Required result |
|---|---|
| `make_date(year, month, day)` | Validated date with integral calendar fields |
| `make_time(hour, minute, seconds)` | Clock with fractional seconds preserved to microseconds |
| `make_timestamp(year, month, day, hour, minute, seconds)` | Unzoned microsecond timestamp |
| `make_timestamp(microseconds)` | Timestamp from signed epoch microseconds |
| `make_timestamp_ms(milliseconds)` | Millisecond timestamp construction |
| `make_timestamp_ns(nanoseconds)` | Nanosecond timestamp construction |
| `make_timestamptz(microseconds)` | Absolute microsecond instant |
| `make_timestamptz(year, month, day, hour, minute, seconds[, zone])` | Local fields resolved in explicit or session zone |
| `to_timestamp(seconds)` | Absolute instant from epoch seconds, including fractional seconds |
| `epoch(T)` | Floating epoch seconds for a date or timestamp |
| `epoch_ms(T)`, `epoch_us(T)`, `epoch_ns(T)` | Checked integral epoch conversion in the named unit |
| `epoch_ms(milliseconds)` | Unzoned timestamp from epoch milliseconds |
| `current_date`, `today()` | Transaction-start date in session zone |
| `current_time` | Transaction-start time with offset |
| `localtime`, `localtimestamp` | Transaction-start local clock or timestamp |
| `current_timestamp`, `now()`, `transaction_timestamp()`, `get_current_timestamp()` | Same transaction-start absolute instant |

Constructor fields must be checked as a whole before producing a value. `make_date(2023,2,29)` fails. Fractional seconds carry only through explicitly permitted constructor normalization. Epoch overload resolution must distinguish extraction from construction by argument type. Epoch values must never be interpreted as .NET ticks. Infinity cannot convert into a finite integer count.

### 13.4 Operators and interval semantics

`DATE + INTEGER`, `INTEGER + DATE` and `DATE - INTEGER` operate in days and return dates. `DATE - DATE` returns an integral day count. `DATE + I`, `I + DATE`, and `DATE - I` return timestamps. `TIMESTAMP + I`, `I + TIMESTAMP`, and `TIMESTAMP - I` preserve timestamp kind and required precision. Timestamp subtraction returns an interval derived from elapsed time with zero months. `DATE + TIME` and `TIME + DATE` construct a timestamp. Comparisons, `least(T,T)` and `greatest(T,T)` must use type-directed temporal ordering and the general null-selection contract.

Intervals retain independent signed months, days and microseconds. Years become twelve months and weeks become seven days. Hours, minutes, seconds, milliseconds and microseconds become the microsecond component. Mixed signs are legal. Calendar addition applies months with end-of-month clamping, then calendar days, then the sub-day component. January 31 plus one month can become February 28 or 29. The inverse subtraction need not restore January 31. `TIME + I` and `TIME - I` use the microsecond component modulo one day and ignore calendar months and days.

`I + I`, `I - I` and unary `-I` operate componentwise with checked arithmetic. `I * numeric`, `numeric * I` and `I / numeric` require defined fractional distribution and truncation rules. Division by zero fails. No operation may collapse months to days for subsequent calendar addition. Comparison and equality use the compatibility magnitude of thirty days per month and twenty-four hours per day. Hash grouping and joins must use the same equivalence relation. Thus equal comparison magnitudes can yield different dates when added to an anchor.

| Constructor family | Component mapping |
|---|---|
| `to_years(n)`, `to_months(n)` | Months using multiplier twelve or one |
| `to_quarters(n)`, `to_decades(n)`, `to_centuries(n)`, `to_millennia(n)` | Months using multiplier three, 120, 1200 or 12000 |
| `to_weeks(n)`, `to_days(n)` | Days using multiplier seven or one |
| `to_hours(n)`, `to_minutes(n)`, `to_seconds(n)` | Microseconds using 3600000000, 60000000 or 1000000 |
| `to_milliseconds(n)`, `to_microseconds(n)` | Microseconds using 1000 or one |

Literal syntax supports unit-qualified numeric intervals and compound strings including signed fields and clock components. Decimal unit literals and decimal fields inside interval strings require separate documented truncation rules. `INTERVAL '1.5 seconds'` preserves half a second. Interval text round trips must preserve the component tuple, including mixed signs. `epoch(I)` provides a compatibility duration conversion and must document its year and month approximation independently from comparison magnitude.

### 13.5 Parts, labels and calendar difference

`date_part(part,T)` and `extract(part FROM T)` expose equivalent fields. `datepart` aliases `date_part`. `date_part([constant parts],timestamp)` returns a typed struct whose field names follow requested parts. Duplicate names and unknown parts fail during binding. Direct field functions must resolve to the same extraction kernel.

| Canonical parts and direct functions | Semantics |
|---|---|
| `year`, `month`, `day`, `quarter` | Gregorian calendar fields, quarter numbered one through four |
| `decade`, `century`, `millennium`, `era` | Calendar numbering with tested BC boundaries |
| `dayofweek`, `dow`, `weekday` | Sunday zero through Saturday six |
| `isodow` | Monday one through Sunday seven |
| `dayofyear`, `doy` | January 1 is one |
| `week`, `weekofyear`, `isoyear`, `yearweek` | ISO week, ISO year, combined ISO year and two-digit week |
| `hour`, `minute`, `second` | Clock fields, second excludes its fractional remainder |
| `millisecond`, `microsecond` | Seconds within the minute expressed in the named unit, including fraction |
| `epoch`, `julian` | Epoch seconds and fractional Julian day |
| `timezone`, `timezone_hour`, `timezone_minute` | UTC offset in seconds or signed offset components |

Singular, plural and supported abbreviations must be accepted case insensitively. The alias catalog must cover `yr`, `yrs`, `mon`, `mons`, `d`, `h`, `hr`, `hrs`, `m`, `min`, `mins`, `s`, `sec`, `secs`, `ms`, `msec`, `us`, `usec`, and published long forms. Ambiguous aliases must have one stable meaning. Applicability is type checked. Unzoned values have no inferred host offset.

Interval extraction splits months into years and residual months and splits microseconds into hours, minutes and subminute values. Days remain independent. An interval hour field may exceed 23. Reconstructing from years, residual months, days, hours, minutes and microseconds must preserve the original tuple without double-counting seconds.

`dayname(T)` and `monthname(T)` produce English labels. `last_day(T)` returns the last date of its Gregorian month. `days_in_month(T)` returns 28 through 31. `julian(T)` returns a floating day number with timestamp fraction. `age(end,start)` returns a symbolic calendar difference and `age(start)` uses the transaction date reference. Month and day borrowing must be deterministic, with leap-day and month-end cases covered independently of elapsed subtraction.

`date_diff(part,start,end)` counts crossed field boundaries with a signed result. `datediff` is an alias. `date_sub(part,start,end)` measures complete units and truncates toward zero, with alias `datesub`. Both must reverse sign when operands reverse. Whole-month calculation must consider days and clock fields. A month boundary can be crossed without a complete month elapsing.

### 13.6 Truncation and buckets

`date_trunc(part,T)` and alias `datetrunc` clear lower fields to their first valid values. Year truncation returns January 1 midnight and month truncation returns the first day midnight. Week truncation returns Monday midnight. Microsecond truncation preserves a microsecond timestamp. Negative epoch values require floor-based truncation. Date input return typing must be specified by unit so that static result metadata remains stable.

`time_bucket(width,T[,offset])` places values into a grid shifted by an interval. `time_bucket(width,T,origin)` anchors the grid to a temporal origin. Width must be finite, positive and nonzero. Mixed month and submonth widths require explicit rejection or a documented calendar-grid algorithm. For month-sized and coarser grids the default origin is January 1, 2000. For finer grids the default origin is Monday January 3, 2000. Values before the origin use floor division. A zoned overload accepts a zone and computes calendar boundaries in that zone. Origin and offset overloads must resolve by type.

No generic temporal round function may be silently substituted for truncation. Rounding performed by casts or format fraction reduction must explicitly define halfway handling and carries across seconds, days, years and eras.

### 13.7 Formatting and parsing

`strftime(T,format)` and the supported reversed-argument overload format invariant temporal values. `strptime(text,format)` returns a timestamp and raises a conversion error on failure. `strptime(text,[formats])` tries formats in order and returns the first success. `try_strptime` has both forms and returns null if every format fails. The parser consumes the complete input except explicitly permitted whitespace. Format compilation must be bounded and reusable under AOT without generated runtime code.

| Codes | Meaning |
|---|---|
| `%Y`, `%y` | Full year and two-digit year with a fixed documented pivot |
| `%m`, `%B`, `%b`, `%h` | Numeric, full-name and abbreviated month |
| `%d`, `%e`, `%j` | Day of month, space-padded day and day of year |
| `%A`, `%a`, `%w`, `%u` | Weekday name, abbreviation, Sunday-based and ISO weekday number |
| `%H`, `%I`, `%p`, `%M`, `%S` | 24-hour hour, 12-hour hour, AM/PM, minute and second |
| `%f`, `%g`, `%n` | Microsecond, millisecond and nanosecond fraction |
| `%U`, `%W` | Sunday-based and Monday-based week numbering |
| `%V`, `%G` | ISO week and ISO week-year |
| `%z`, `%Z` | Numeric offset and time-zone name |
| `%c`, `%x`, `%X` | Fixed documented composite date-time, date and clock formats |
| `%%`, `%t`, `%N` | Literal percent, tab and newline |

Unpadded `%-d`, `%-m`, `%-H`, `%-I`, `%-M`, `%-S`, `%-j`, `%-U` and `%-W` require explicit support. Unknown directives fail rather than printing altered text. Gregorian year with day-of-year and ISO year with ISO week and weekday must construct dates consistently. Incompatible field combinations fail when they disagree. `%G` pairs with `%V`. An ISO week 53 is legal only in an ISO year containing it. Named months and weekdays use invariant English matching. Offsets parsed with `%z` produce an absolute timestamp result through a documented overload and must not be discarded.

### 13.8 Time zones and calendars

`timezone(zone,TIMESTAMP)` interprets local fields and returns `TIMESTAMPTZ`. `timezone(zone,TIMESTAMPTZ)` renders an instant and returns an unzoned timestamp. `value AT TIME ZONE zone` desugars to the corresponding overload. Unknown identifiers fail. A numeric-looking zone string must not silently become a named zone. Explicit offsets in timestamp literals determine their instant independently of the session zone.

DST gaps and folds must have published resolution rules shared by parsing, constructors, arithmetic, casts and zone conversion. The required deterministic Gregorian default resolves a repeated local time using the standard-time occurrence and resolves a skipped local time using the pre-transition offset, shifting the resulting rendered wall time forward by the gap. Tests must cover transitions of thirty minutes and an entire skipped date in addition to one-hour changes. Zoned calendar-day addition preserves the local clock where possible. Elapsed-hour addition follows the precise selected compatibility algorithm and must be tested separately across transitions.

Time-zone extraction, formatting, binning and calendar functions must use one pinned zone database version per evaluation context. Windows and Unix deployments must agree for the same database version. `.dbrx` metadata must retain the version needed for reproducible materialized temporal expressions. Zone aliases and historical transitions require catalog inspection facilities. Pure C# deployment must bundle or generate the required data and algorithms without native globalization dependencies.

**Proposed** calendar-provider composition supplies Gregorian, ISO week and additional selected calendars through immutable data and AOT-safe dispatch. A session calendar setting must affect every documented calendar-sensitive operation consistently. Enabling a calendar requires specified eras, year numbering, leap-month rules, month arithmetic and formatting. Unsupported calendars fail explicitly. This provider design remains an implementation choice and does not relax the required SQL behavior.

### 13.9 Temporal series and execution

`generate_series(start,stop,step)` accepts timestamp or zoned timestamp endpoints and an interval step and includes a reachable stop. `range(start,stop,step)` excludes stop. Date endpoints promote to timestamps. Scalar forms return typed lists and table forms stream rows with identical values. Positive steps require ascending bounds and negative steps require descending bounds. Opposite-direction bounds yield an empty sequence. Null bounds or step follow the scalar-versus-table null contract. Zero steps, infinite bounds, nonprogressing steps and overflow fail deterministically.

Each next value is computed using calendar addition from the previously emitted value. Month-end clamping therefore affects later rows. Zoned series retain instant identity through folds even when displayed local labels repeat. A descending series must terminate using the actual resulting instant order. Cancellation, row limits and memory limits apply between emissions. Table generation must not allocate the entire range. Reactive replay uses captured settings and must reproduce the same sequence.

### 13.10 Acceptance examples

Each criterion requires SQL execution and TUnit assertions for values, SQL types and nullability. Zone-sensitive examples explicitly set the session zone through the configuration contract.

- **TIME-01** `SELECT DATE '2024-01-31' + INTERVAL '1 month'` returns timestamp `2024-02-29 00:00:00`. Replacing 2024 with 2023 returns `2023-02-28 00:00:00`.
- **TIME-02** `SELECT TIME '23:30:00' + INTERVAL '2 hours'` returns `01:30:00`. `SELECT TIME '12:00:00' + INTERVAL '1 month 1 day'` returns `12:00:00`.
- **TIME-03** `SELECT date_diff('month', DATE '2024-01-31', DATE '2024-02-01'), date_sub('month', DATE '2024-01-31', DATE '2024-02-01')` returns `1, 0`.
- **TIME-04** `SELECT isoyear(DATE '2021-01-01'), week(DATE '2021-01-01'), isodow(DATE '2021-01-01')` returns `2020, 53, 5`.
- **TIME-05** `SELECT date_trunc('week', TIMESTAMP '2024-01-07 12:34:56')` returns `2024-01-01 00:00:00`.
- **TIME-06** `SELECT epoch_us(TIMESTAMP '1969-12-31 23:59:59.999999')` returns `-1`. Conversion through milliseconds must follow the published negative-rounding rule.
- **TIME-07** `SELECT strptime('2024-060','%Y-%j')` returns `2024-02-29 00:00:00`. `SELECT try_strptime('2023-02-29','%Y-%m-%d')` returns null.
- **TIME-08** `SELECT strftime(TIMESTAMP '2024-02-29 13:04:05.123456','%Y-%m-%d %H:%M:%S.%f')` returns `2024-02-29 13:04:05.123456`.
- **TIME-09** `SELECT time_bucket(INTERVAL '2 days', TIMESTAMP '2000-01-02 12:00:00')` returns `2000-01-01 00:00:00`, proving floor behavior before the default fine-grid origin.
- **TIME-10** `SELECT INTERVAL '1 month' = INTERVAL '30 days'` returns true. Adding these two intervals separately to `DATE '2024-02-01'` produces March 1 and March 2 respectively.
- **TIME-11** `SELECT timezone('America/New_York', TIMESTAMP '2024-11-03 01:30:00')` represents `2024-11-03 06:30:00+00`. The skipped wall time `2024-03-10 02:30:00` resolves to `2024-03-10 07:30:00+00` under the stated default.
- **TIME-12** `SELECT count(*) FROM generate_series(TIMESTAMP '2024-01-01', TIMESTAMP '2024-01-03', INTERVAL '1 day')` returns `3`. The corresponding `range` returns `2`.
- **TIME-13** `SELECT make_date(2023,2,29)` raises conversion failure. `SELECT * FROM generate_series(TIMESTAMP '2024-01-01', TIMESTAMP '2024-01-02', INTERVAL '0 seconds')` raises invalid-step failure.
- **TIME-14** `SELECT isinf(DATE 'infinity'), isfinite(TIMESTAMP '-infinity'), date_part('year', TIMESTAMP 'infinity')` returns `true, false, NULL`.
- **TIME-15** `SELECT now() = transaction_timestamp(), current_timestamp = get_current_timestamp()` returns `true, true` throughout one transaction even after elapsed wall-clock time.
- **TIME-16** `.dbrx` round trips of a nanosecond timestamp and `INTERVAL '-2 months 3 days -4 microseconds'` retain their exact precision and component tuple. Reopened queries, scalar kernels, vector kernels and reactive replay produce identical temporal results.

## Chapter 14 Nested values, lambdas and JSON

### 14.1 Scope and baseline

**Baseline** at `4285590` includes nested SQL values and substantial JSON support. Verified evidence includes `src/ReactiveDB/SqlStruct.cs`, `src/ReactiveDB/SqlStructEdit.cs`, `src/ReactiveDB/SqlMap.cs`, `src/ReactiveDB/SqlUnion.cs`, `src/ReactiveDB/SqlListSlices.cs`, `src/ReactiveDB/SqlListSets.cs` and `src/ReactiveDB/SqlListZip.cs`. `tests/ReactiveDB.Tests/ArrayValueTests.cs` exercises numeric promotion and nested fixed arrays. `tests/ReactiveDB.Tests/ListLambdaTests.cs` exercises arrow and explicit lambda forms, aliases, positional parameters and explicit null seeds. `tests/ReactiveDB.Tests/JsonTransformTests.cs` verifies recursive conversion, missing fields, permissive failures and strict conversion errors. These files establish specific behavior covered by their cases. They do not establish completion of the catalog below.

**Target** defines the complete required surface in this chapter. Every alias shall share binding, evaluation, diagnostics and result typing with its canonical function. SQL names are case insensitive. Nested values shall survive parameters, expressions, grouping, joins, sorting, materialization and `.dbrx` persistence without conversion to display strings.

### 14.2 Common representation and evaluation

**Target** lists contain a variable number of elements of one logical type. Arrays carry an element type and fixed length in their logical type. Structs carry ordered named fields. Maps carry separately typed keys and values. Unions carry a declared member set, active tag and member value. Container validity and child validity are independent. A null container, an empty container and a container with null elements shall remain distinguishable.

Construction shall find a common element type using the shared cast rules. An empty list needs context or an unresolved null element type that the binder resolves before storage. Fixed arrays require at least one constructor argument and rectangular dimensions wherever nested array types demand a fixed shape. Ragged lists remain valid. Incompatible element types fail during binding where detectable.

List and array positions are one based. Negative extraction positions count from the end. Zero and out of range extraction return SQL null. JSON array positions are zero based. Struct positional extraction is one based and requires a constant index. Named struct extraction requires a bindable field name. These rules shall not depend on the host collection indexer.

Container equality, hashing and ordering shall recurse using the SQL type comparator. Map key uniqueness shall use that same equality. Hash collisions shall be resolved by equality. Execution shall check cancellation during long child scans, sorting and JSON traversal. Results shall own or safely retain their child buffers beyond the lifetime of an input batch.

### 14.3 Lists and fixed arrays

#### 14.3.1 Construction, extraction and rearrangement

**Target** signatures use `L` for a list, `x` for an element, `n` for an integer and `T` for the element type.

| Function and aliases | Required behavior |
| --- | --- |
| `list_value(x, ...)`, `list_pack(x, ...)` | Build a common typed list in argument order. Zero arguments produce an empty list. |
| `array_value(x, ...)` | Build a fixed array whose length equals the nonzero argument count. |
| `list_extract(L,n)`, `array_extract(L,n)`, `L[n]` | Return the indexed element with negative index support. |
| `list_slice(L,begin,end[,step])`, `array_slice`, `L[begin:end:step]` | Inclusive endpoints, omitted bounds, negative positions and clipped bounds. A negative step reverses traversal. Zero step is an error. Empty selected ranges return an empty list. |
| `length(L)`, `len(L)`, `array_length(L)` | Return element count, including null children. |
| `list_concat(L,...)`, `list_cat`, `array_concat`, `array_cat` | Append in argument order, skipping null list arguments. All null arguments produce an empty result with the bound element type. |
| `L1 \|\| L2` | Concatenate with null propagation. |
| `list_append(L,x)`, `array_append`, `array_push_back` | Append one element including a null element. |
| `list_prepend(x,L)`, `array_prepend`, `array_push_front` | Prepend one element including a null element. |
| `list_resize(L,n[,x])`, `array_resize` | Truncate or extend with `x`, defaulting to null. Reject negative size and allocation overflow. |
| `list_reverse(L)`, `array_reverse` | Reverse element order and preserve child validity. |
| `flatten(L)` | Remove exactly one list nesting level. Skip null child lists and preserve null elements inside nonnull children. |
| `list_zip(L, ...[,truncate])`, `array_zip` | Produce a list of unnamed structs. Default length is the longest input with null padding. `truncate=true` uses the shortest input. |
| `list_select(L,positions)`, `array_select` | Gather positions in supplied order, including repeats, using the extraction indexing rules. |
| `list_where(L,mask)`, `array_where` | Keep elements whose corresponding mask is true. Reject null mask elements. False or missing mask entries do not select an element. A true mask position beyond the values produces null. |
| `range(stop)`, `range(start,stop[,step])` | Produce an exclusive-stop arithmetic sequence. Default start is zero and step is one. |
| `generate_series(stop)`, `generate_series(start,stop[,step])` | Produce an inclusive-stop sequence. |
| `generate_subscripts(array,dimension)` | Produce valid one based positions for the selected dimension. |

Sequence functions shall reject zero steps and checked arithmetic overflow. A step pointing away from the stop produces an empty sequence. Temporal overloads require explicit start, stop and interval and use the temporal chapter's calendar arithmetic. Scalar sequence results and table sequence invocations shall share values and boundary semantics.

#### 14.3.2 Membership, sets and ordering

| Function and aliases | Required behavior |
| --- | --- |
| `list_contains(L,x)`, `list_has`, `array_contains`, `array_has` | Test SQL equality membership. Null list returns null. Empty list returns false even for a null search element. A null search element against a nonempty list returns null. |
| `list_position(L,x)`, `list_indexof`, `array_position`, `array_indexof` | Return first matching one based position, or null when no element matches. |
| `list_has_all(a,b)`, `array_has_all`, `a @> b`, `b <@ a` | Check that each nonnull element in `b` occurs in `a`. Ignore multiplicity and null children. |
| `list_has_any(a,b)`, `array_has_any`, `a && b` | Check for at least one shared nonnull element. |
| `list_distinct(L)`, `array_distinct` | Remove duplicates and null children. Output order is unspecified. |
| `list_unique(L)`, `array_unique` | Count distinct nonnull elements. |
| `list_intersect(a,b)`, `array_intersect` | Return distinct shared nonnull values. Output order is unspecified. |
| `list_sort(L[,direction[,null_order]])`, `array_sort` | Sort recursively comparable elements. Accept `ASC` or `DESC` and `NULLS FIRST` or `NULLS LAST`. |
| `list_reverse_sort(L[,null_order])`, `array_reverse_sort` | Descending sort with explicit or configured null placement. |
| `list_grade_up(L[,direction[,null_order]])`, `grade_up`, `array_grade_up` | Return one based positions in sorted order. Preserve original position as the tie breaker. |

Null container arguments propagate for set predicates and set operations. Distinct operations shall not promise a hash iteration order. Tests requiring order shall explicitly sort their result. Sorting shall reject unsupported collations or incompatible nested comparisons through ordinary binding diagnostics.

#### 14.3.3 Numeric vectors and list aggregates

| Function | Required behavior |
| --- | --- |
| `list_inner_product(a,b)`, `list_dot_product(a,b)` | Sum paired products. |
| `list_negative_inner_product(a,b)`, `list_negative_dot_product(a,b)` | Negate the inner product. |
| `list_distance(a,b)`, `a <-> b` | Square root of the sum of squared paired differences. |
| `list_cosine_similarity(a,b)` | Inner product divided by the product of vector norms. |
| `list_cosine_distance(a,b)`, `a <=> b` | One minus cosine similarity. |
| `array_inner_product`, `array_dot_product`, `array_negative_inner_product`, `array_negative_dot_product`, `array_distance`, `array_cosine_similarity`, `array_cosine_distance` | Corresponding fixed-array overloads with the same formulas. |
| `array_cross_product(a,b)` | Three-dimensional cross product with three-element result. |

Vector functions require numeric inputs of equal length and no null children. Null vectors propagate. Unequal dimensions and cross products of another dimension fail. Floating evaluation shall follow the numeric chapter for NaN, infinities and zero-norm division. Implementations shall not silently replace undefined cosine results with zero.

`list_aggregate(L,name,extra...)` and aliases `list_aggr`, `array_aggregate` and `array_aggr` bind a named aggregate with optional aggregate arguments. The aggregate name shall resolve during binding. Each list becomes one independent aggregate input preserving list order for order-sensitive aggregates. Aggregate-local `ORDER BY`, `DISTINCT` and `FILTER` syntax is not accepted inside this scalar wrapper.

Provide the following unary wrappers with the corresponding aggregate semantics and result types. `list_any_value`, `list_approx_count_distinct`, `list_avg`, `list_bit_and`, `list_bit_or`, `list_bit_xor`, `list_bitstring`, `list_bool_and`, `list_bool_or`, `list_count`, `list_entropy`, `list_first`, `list_histogram`, `list_kurtosis`, `list_kurtosis_pop`, `list_last`, `list_max`, `list_median`, `list_min`, `list_mode`, `list_product`, `list_sem`, `list_skewness`, `list_stddev_pop`, `list_stddev_samp`, `list_string_agg`, `list_sum`, `list_var_pop` and `list_var_samp`. `list_string_agg` uses comma separation. `array_to_string(L,delimiter)` and `list_to_string` expose explicit joining, omitting null children. Empty and all-null inputs shall inherit aggregate-specific empty-state behavior.

### 14.4 Lambdas and comprehensions

**Target** `list_transform(L,lambda)` has aliases `list_apply`, `array_transform`, `array_apply` and `apply`. Bind one element parameter and optional second one based position parameter. Evaluate once per child including null children and preserve length. Its result element type is the bound body type.

`list_filter(L,lambda)` and `array_filter` accept an element and optional index. The body must cast to Boolean. Keep true predicates and discard false or null predicates. Filtering preserves relative order and the input element type.

`list_reduce(L,lambda[,initial])` and `array_reduce` perform a left fold. The lambda receives accumulator, child and optional one based source position. Without an initial value, seed with the first element and start reduction at the second. Empty unseeded reduction fails. An explicit null initial value is a supplied seed. Empty seeded reduction returns that seed. Bind accumulator and child conversions before evaluation and reject incompatible result recurrence types.

Accept both `lambda x: expression` and `x -> expression`, with parenthesized parameter lists where needed. Resolve the innermost lambda or comprehension variable before enclosing lexical scopes, including macro parameters, then query columns and parameters according to the SQL binder rules. Reject duplicate parameter names case insensitively. A lambda is a bound SQL expression and shall not require runtime C# compilation, reflection emit or dynamic invocation.

`[expression FOR x IN L IF predicate]` filters then transforms. `[expression FOR x,i IN L]` exposes the original one based position. Null list input returns null and an empty list returns an empty list. Nested comprehensions establish independent lexical scopes. Correlated columns remain dependencies of the containing expression and shall participate in reactive invalidation.

### 14.5 Structs, maps and tagged unions

#### 14.5.1 Struct catalog

**Target** `struct_pack(name := expression,...)` constructs named fields. `row(expression,...)` constructs unnamed positional fields. Struct literals shall bind to the same value model. Duplicate named fields are errors under case insensitive matching.

`struct_extract(s,'field')`, `s.field` and `s['field']` return a named field. `struct_extract(s,index)` extracts an unnamed field by constant position. `struct_extract_at(s,index)` supports positional access independently of field names. Unknown fields and invalid constant positions fail binding. Null structs return typed null fields.

`struct_insert(s,name := value,...)` adds fields and rejects existing names. `struct_update(s,name := value,...)` replaces existing fields or adds new fields. `struct_concat(s,...)` combines fields in argument order with later duplicate names taking precedence. The binder determines the full resulting schema before execution. `s.*` expands fields into projection columns. `unnest(s)` performs struct projection and preserves typed field validity.

#### 14.5.2 Map catalog

| Function | Required behavior |
| --- | --- |
| `map()` | Construct an empty map with context-resolved key and value types. |
| `map(keys,values)` | Pair equal-length lists in input order. Reject null keys and duplicate keys. Null values are allowed. |
| `map_from_entries(entries)` | Construct from a list of key/value structs with the same validation. |
| `map_extract(m,k)`, `element_at(m,k)` | Return a zero-or-one-element list. A present null value produces `[NULL]`. |
| `map_extract_value(m,k)`, `m[k]` | Return scalar mapped value or null when absent. |
| `map_contains(m,k)` | Test key presence independently of value validity. |
| `map_keys(m)` | Return keys in map iteration order. |
| `map_values(m)` | Return values in matching key order. |
| `map_entries(m)` | Return a list of structs named `key` and `value`. |
| `map_concat(m,...)` | Merge maps, taking the value from the last map for repeated keys. |
| `cardinality(m)` | Count entries including entries with null values. |

Map access shall cast lookup keys to the declared key type or report a binding/conversion error. A null map propagates null. An absent key and a present null value are distinguishable with `map_contains` and `map_extract`. Map construction shall never overwrite a duplicate silently. Map concatenation deliberately applies its documented last-value rule.

#### 14.5.3 Union catalog

`union_value(member := expression)` constructs a tagged value. `union_tag(u)` returns its active member name using a bound enumeration over the member set. `union_extract(u,'member')` and `u.member` return the member value when active and typed null otherwise. Unknown member names fail binding. A union whose active member contains null remains distinct from a SQL null union. Casts between unions require compatible named members and conversions. Persist the tag and member validity independently.

#### 14.5.4 Durable tuple and union columns

The durable SQL column contract supports declarations such as `TUPLE(INTEGER, VARCHAR)` and `UNION(i INTEGER, s VARCHAR)`,
including nested declarations and `[]` suffixes. `ROW(1, 'a')` supplies an ordered tuple and `union_value(s := 'a')`
supplies a tagged union. Tuple positions follow declaration order and must match its arity. Union labels match declared
members case insensitively; the resulting value retains the spelling of the declared label. A SQL null column is distinct
from a present union whose active member is null.

Each tuple element or active union payload is converted using its declared child column conversion rules. The same recursive
conversion applies to nested values, list elements and casts. Unknown runtime tags, incompatible child values and incorrect
tuple lengths raise `FormatException`. Conversion and constraint validation complete before publication, so a failing row in
a multirow mutation leaves no partial effects. Normal column constraints, defaults and mutation rules apply to these types.
`CAST` uses the same validation and conversion; `TRY_CAST` returns SQL null when conversion fails. Existing `union_extract`
behavior for a known but inactive tag is unchanged by durable column support; the broader catalog above remains a target.

For current SQL table storage, tuple values are JSON arrays in position order and union values are single-property JSON
objects containing the active label and payload. SQL null remains JSON null, distinct from an object with a null payload.
The cell reader materializes arrays as `object?[]` and objects as dictionaries; declared column converters rebuild typed
immutable tuple and union values recursively. Malformed shapes, multiple or missing union properties, unknown labels,
incorrect tuple arity and invalid payloads fail conversion rather than yielding partial values. This encoding requires no
schema or file format version change. The future physical encoding and safety requirements in the type and storage chapters
remain targets.

### 14.6 JSON scalar and transformation catalog

#### 14.6.1 Values, paths and extraction

**Target** JSON is a validated logical type. `json(text)` validates and removes insignificant whitespace. `json_valid(text)` returns false for malformed text without raising a parse error. Other JSON functions shall report malformed input, invalid paths and invalid structures. SQL null input propagates unless a constructor explicitly creates JSON null or the merge-family contract in [§23.3](#section-233-json-editing-and-canonicalization) specifies otherwise.

Support JSON Pointer escaping `~0` and `~1`, JSONPath root `$`, dotted names, quoted member names, zero based array subscripts, backward indexes `[#-1]` and array/object wildcards. A list of paths returns one result per supplied path in that order. Preserve the distinction between a list of paths and a wildcard yielding multiple matches. Missing paths yield SQL null extraction. JSON `null` remains a JSON value for JSON extraction and becomes SQL null for scalar conversion.

| Function and aliases | Required behavior |
| --- | --- |
| `json_exists(j,path)` | Report whether a path resolves, including an explicit JSON null. |
| `json_extract(j,path)`, `json_extract_path`, `j -> path` | Return JSON value or a list of JSON values for a list of paths. |
| `json_extract_string(j,path)`, `json_extract_path_text`, `j ->> path` | Return unquoted scalar text and serialized object/array text. JSON null maps to SQL null. |
| `json_value(j,path)` | Return a JSON scalar and SQL null for an object or array. |
| `json_array_length(j[,path])` | Return array size and zero for a selected non-array. |
| `json_type(j[,path])` | Return `OBJECT`, `ARRAY`, `VARCHAR`, `BOOLEAN`, `BIGINT`, `UBIGINT`, `DOUBLE` or `NULL` according to the selected JSON token. |
| `json_keys(j[,path])` | Return object member names in document order. Non-object selections produce an empty list. |
| `json_structure(j)` | Infer nested type descriptors. Incompatible array element shapes widen to a JSON descriptor. |
| `json_contains(haystack,needle)` | Test recursive JSON containment. String needles must be valid quoted JSON. |

Arrow extraction has low precedence because arrow syntax also introduces lambdas. Parenthesized extraction shall bind predictably in comparisons. Paths shall be parsed once per constant expression and reused across a vector. Multiple paths on one document shall share its validated parse representation. JSON numeric classification shall avoid loss of integral precision through an unconditional double conversion.

#### 14.6.2 Construction and conversion

`to_json(value)` and `json_quote(value)` serialize SQL values. `array_to_json(list_or_array)` requires a sequence and `row_to_json(struct)` requires a struct. SQL null becomes JSON null, structs become objects, sequences become arrays, strings receive JSON escaping and numeric serialization follows invariant culture. Map serialization shall use a defined string conversion for object keys and detect collisions introduced by that conversion.

`json_array(value,...)` builds an array retaining null arguments as JSON null. `json_object(key,value,...)` requires an even argument count and nonnull keys. `json_merge_patch(j,...)` applies object merge patches left to right. A null patch field removes that member. A non-object patch replaces the entire current value and arrays are replaced atomically.

`json_transform(j,structure)` and `from_json(j,structure)` recursively create typed SQL values. Structure objects declare struct fields, one-element structure arrays declare list element types and string leaves declare SQL types. Missing members become typed null and unrequested members are ignored. Failed scalar conversions become null. `json_transform_strict` and `from_json_strict` raise conversion errors instead. Malformed structure JSON, empty or multi-element list descriptors and unknown SQL type names are errors in both modes. Structure must resolve during binding so result metadata is stable before rows are read.

JSON aggregation belongs to the aggregate catalog and shall include `json_group_array`, `json_group_object` and `json_group_structure` using this chapter's serialization and shape inference. JSON file readers and writers belong to the I/O chapter.

### 14.7 JSON tables and nested expansion

**Target** `json_each(j[,path])` emits immediate object members or array elements. `json_tree(j[,path])` emits the selected root and all descendants in depth-first document order. A selected scalar emits one row. Empty containers emit no immediate-child rows and one root row in tree traversal.

Both expose `key VARCHAR`, `value JSON`, `type VARCHAR`, `atom JSON`, `id UBIGINT`, `parent UBIGINT`, `fullkey VARCHAR` and `path VARCHAR`. `key` is the parent-relative object name or textual array position. `atom` is null for containers. `id` is unique within one parsed input and follows parse order. `parent` references the containing node and is null for the traversal root. `fullkey` identifies the current node and `path` identifies its parent. Virtual columns expose original `json`, original `root` path and per-invocation `rowid`. Correlated input makes these functions lateral. Identifiers shall never join nodes from different input documents accidentally.

`unnest(L)` emits one row per child. Null and empty lists emit zero rows. Multiple list unnests in one projection advance side by side and pad shorter inputs with null. Scalar projection expressions repeat for each emitted row. `recursive := true` recursively expands lists and structs. `max_depth := n` limits recursive expansion and requires a positive constant. Expansion shall retain a deterministic output schema even for null inputs. Recursive list expansion shall not implicitly recurse into list fields discovered inside structs without an explicitly specified expansion rule.

### 14.8 Execution constraints and acceptance

**Proposed** use shared typed child buffers with validity bitmaps and offset/length pairs for variable lists, fixed strides for arrays, field vectors for structs and explicit tag vectors for unions. JSON parsing can use a bounded token tape over owned UTF-8 storage. This representation remains an implementation choice. Observable behavior, AOT compatibility and ownership are requirements. No generated IL or runtime compiler is permitted. Reactive results shall use the shared primitives and asynchronous primitives contracts. Large nested results shall support cancellation and memory accounting before allocation.

**Target** all acceptance cases become TUnit tests using only TUnit assertions through the designated test server. Errors shall include function name and the failing argument, field or path without dumping an entire document. Persisted round trips shall preserve null-container and child-null distinctions.

- **NESTED-01** `SELECT [10,20][-1], [10,20][0], [10,20][3]` returns `(20,NULL,NULL)`.
- **NESTED-02** `SELECT list_slice([1,2,3,4],4,1,-1)` returns `[4,3,2,1]`. A zero step raises an error.
- **NESTED-03** `SELECT list_concat([1],NULL,[2]), [1] || NULL` returns `([1,2],NULL)`.
- **NESTED-04** `SELECT list_resize([1],3,9), flatten([[1,NULL],NULL,[2]])` returns `([1,9,9],[1,NULL,2])`.
- **NESTED-05** `SELECT list_sort(list_distinct([2,NULL,1,2])), list_unique([2,NULL,2])` returns `([1,2],1)`.
- **NESTED-06** `SELECT list_transform([2,4],lambda x,i: x+i), list_filter([1,2,3],lambda x: x>1)` returns `([3,6],[2,3])`.
- **NESTED-07** `SELECT list_reduce([1,2,3],lambda a,x: a+x), list_reduce([],lambda a,x: a+x,10)` returns `(6,10)`. Omitting the seed for the empty list raises an error.
- **NESTED-08** `SELECT [x*2 FOR x IN [1,2,3] IF x>1]` returns `[4,6]`.
- **NESTED-09** `SELECT struct_extract(struct_pack(a := 1),'a'), struct_extract_at(struct_pack(a := 1,b := 2),2)` returns `(1,2)`.
- **NESTED-10** `SELECT map_extract(map(['a'],[NULL]),'a'), map_extract(map(['a'],[NULL]),'b')` returns `([NULL],[])`. `SELECT map(['a','a'],[1,2])` raises a duplicate-key error.
- **NESTED-11** `SELECT union_tag(union_value(n := 7)), union_extract(union_value(n := 7),'n')` returns `('n',7)`.
- **NESTED-12** `SELECT json_extract('[10,20]','$[0]'), json_extract_string('{"a":"b"}','$.a')` returns JSON `10` and text `b`.
- **NESTED-13** `SELECT json_exists('{"a":null}','$.a'), json_exists('{}','$.a'), json_valid('{')` returns `(true,false,false)`.
- **NESTED-14** `SELECT to_json(json_transform('{"a":[1,"2",null]}','{"a":["INTEGER"],"b":"VARCHAR"}'))` returns JSON `{"a":[1,2,null],"b":null}`. Strict conversion of `"bad"` to `INTEGER` raises an error.
- **NESTED-15** `SELECT key,type FROM json_each('{"a":1,"b":true}')` returns `('a','UBIGINT')` then `('b','BOOLEAN')`. `SELECT count(*) FROM json_tree('{"a":[1]}')` returns `3`.
- **NESTED-16** `SELECT unnest([1,2]),unnest([9])` returns `(1,9)` and `(2,NULL)`. `SELECT unnest([])` emits zero rows.
- **NESTED-17** `SELECT array_inner_product(array_value(1,2),array_value(3,4)), array_cross_product(array_value(1,0,0),array_value(0,1,0))` returns `11` and `[0,0,1]`.
- **NESTED-18** `SELECT range(1,5,2),generate_series(1,5,2)` returns `([1,3],[1,3,5])`. Persist nested structs containing null lists, empty lists and `[NULL]` into a `.dbrx` table and require identical typed values after reopen.

- **NESTED-19** Create `t(id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR), choice UNION(i INTEGER, s VARCHAR))`.
  Insert `ROW(1,'a')`, `union_value(S := 'a')`, a SQL null union and an active null member. Reopen the database and verify
  tuple positions, payloads, declared tag spelling and the distinction between null union and active null. Repeat with nested
  tuples, unions and `[]` suffixes.
- **NESTED-20** Exercise declared child coercions through insertion, update, `CAST` and `TRY_CAST`. Wrong tuple arity,
  unknown tags and invalid nested values fail with `FormatException`, while `TRY_CAST` returns SQL null. A multirow mutation
  with an invalid later value and a constraint failure each leave the table unchanged.
- **NESTED-21** Reopen fixtures with malformed tuple arrays or union objects, including wrong arity, zero or multiple
  properties, unknown tags and invalid child values. Recovery or conversion rejects each without exposing a partial typed
  value. Check existing inactive-tag `union_extract` behavior independently.

## Chapter 15 Grouping, aggregates and windows

### 15.1 Scope and verified baseline

**Baseline** at `4285590` contains substantive aggregation and window machinery. `src/ReactiveDB/SqlAggregate.cs` binds grouping keys, grouping alternatives, aggregate projections and HAVING predicates. Its operation constants explicitly include count, first, last, string aggregation, lists, mode, median and product. `src/ReactiveDB/SqlWindow.cs` binds partitions, ordering, frame bounds, aggregate windows, null treatment and interpolation factories. It rejects offset RANGE frames without exactly one ordering key. `tests/ReactiveDB.Tests/GroupingSetTests.cs` covers real null keys, generated subtotal nulls and repeated grouping sets. Additional evidence is organized in `tests/ReactiveDB.Tests/SqlWindowFrameTests.cs`, `tests/ReactiveDB.Tests/SqlWindowExclusionTests.cs`, `tests/ReactiveDB.Tests/SqlWindowNullTests.cs`, `tests/ReactiveDB.Tests/QuantileTests.cs` and `tests/ReactiveDB.Tests/HistogramTests.cs`. These files establish existing implementation areas. They do not establish exhaustive compatibility of every overload below.

**Target** defines the complete required contract in this chapter. All functions must bind and execute through pure C# implementations under Native AOT on net10.0 and net11.0. SQL nulls, collations, decimal precision and temporal arithmetic follow the common type system. Function registration must expose aliases, argument types, result types, aggregate capabilities and ordering sensitivity without runtime code generation.

### 15.2 Group construction and logical processing

**Target** evaluates FROM and WHERE before grouping, HAVING after grouped expressions, windows after HAVING, QUALIFY after windows, then final DISTINCT, ordering and limiting. Window evaluation preserves the number of input groups or rows until QUALIFY removes them. A window inside an aggregate argument and an aggregate nested directly within another aggregate are binding errors. A grouped aggregate inside a window argument is valid when evaluated at the earlier grouped stage.

`GROUP BY expression [, ...]` creates one group per SQL not-distinct key tuple. Null keys coalesce. Composite lists and structs use recursive equality consistent with their hash implementation. Collated strings use the selected collation for both hashing and equality. Expressions in grouped projections must resolve to grouping expressions, constants or aggregate results. An arbitrary ungrouped column is an error even when observed data happens to contain one value per group.

`GROUP BY ALL` derives keys from selected expressions outside aggregate calls after star expansion. Expressions containing aggregate calls are not grouping keys. Aliases must resolve without capturing an identically named source expression incorrectly. Combining ALL with explicit grouping sets is an error.

`GROUPING SETS ((a,b),(a),())` independently evaluates each listed grouping alternative. `ROLLUP(a,b,c)` expands to `(a,b,c),(a,b),(a),()`. `CUBE(a,b,c)` expands to every subset. Multiple grouping items form the Cartesian product of their expansions. Repeated grouping sets preserve repeated output groups. Expansion must enforce a documented resource limit before allocating exponentially many states and report a resource error when exceeded.

Omitted dimensions produce typed nulls. `grouping(e1,...,en)` and `grouping_id(e1,...,en)` return the same signed 64-bit bitmask, with the last argument in the least significant bit. A bit is one when its expression is absent from that row's grouping set. Argument expressions must be grouping expressions. Reject excessive argument counts rather than truncate the mask. Data nulls never set a bit by themselves.

A global aggregate produces one result row on empty input. An ordinary keyed grouping produces no rows on empty input. An empty grouping set produces one row even when no source rows exist. HAVING retains groups only when its predicate is true, with false and null both excluded.

### 15.3 Shared aggregate call rules

**Target** supports `f([DISTINCT] args [ORDER BY keys]) FILTER (WHERE predicate)`. A filter accepts only rows where its predicate is true. Each aggregate has an independent filter. DISTINCT uses the complete argument tuple and SQL not-distinct equality. Duplicate insensitive aggregates may elide duplicate tracking. For DISTINCT with aggregate ordering, ordering expressions must be expressible from the distinct arguments so that a surviving value has an unambiguous ordering key.

Aggregate ORDER BY orders the values consumed by that aggregate and does not order result groups. Each key accepts ASC, DESC and explicit NULLS FIRST or NULLS LAST. Equal sort keys leave order-sensitive results unspecified unless additional keys establish a total order. A reproducibility mode may provide stable physical tie handling, but SQL callers must supply a tie breaker for portable deterministic results.

Most aggregates skip null input values. `list`, `array_agg`, `first`, `arbitrary` and `last` retain nulls. `count(*)` includes every accepted row. Binary statistical functions accept only pairs where both inputs are non-null. Unless explicitly stated otherwise, an empty accepted input returns null. `count` returns zero. No aggregate may substitute numeric zero, an empty string or an empty list for a null empty-state result.

Overflow follows the result type contract and raises an error when a widened exact result still cannot be represented. Floating accumulation is order sensitive. Decimal and integer reductions must not silently pass through double. Cancellation, spill failure and resource exhaustion must release all execution-owned state.

### 15.4 General and ordered aggregate catalog

**Target** uses `T` for a supported SQL input type, `N` for numeric input and `K` for an orderable key. Result widening follows the numeric type chapter. Integer sums widen to a sufficiently wide exact integer, decimal sums preserve an exact declared scale, and floating sums return a floating result.

| Signature | Required semantics |
| --- | --- |
| `count(*) -> BIGINT`, `count(T) -> BIGINT` | Count rows or non-null values. |
| `countif(BOOLEAN) -> BIGINT` | Count true values only. |
| `sum(N)`, `sum_no_overflow(N)` | Exact or widened sum according to the declared overload. Internal unchecked helpers must never become an accidental public overflow policy. |
| `avg(N)`, `mean(N)` | Sum divided by accepted count, with declared decimal or floating result rules. |
| `fsum(N)`, `kahan_sum(N)`, `sumkahan(N)` | Compensated floating sum. |
| `favg(N)` | Compensated floating sum divided by count. |
| `weighted_avg(N,N)`, `wavg(N,N)` | Divide the compensated sum of weighted values by the compensated sum of weights over complete pairs. No complete pairs returns null. With complete pairs, zero total weight follows IEEE division and yields NaN or signed infinity. |
| `product(N) -> DOUBLE` | Product of accepted values. Include zero and signed inputs using ordinary floating arithmetic. |
| `min(T) -> T`, `max(T) -> T` | Lowest or highest non-null value under SQL ordering. |
| `min(T,n) -> LIST<T>`, `max(T,n) -> LIST<T>` | Up to n extremal non-null values in ascending or descending order respectively, retaining duplicates. |
| `first(T)`, `arbitrary(T)`, `last(T)` | First or last accepted value including null. `arbitrary` aliases first. |
| `any_value(T) -> T` | First non-null accepted value. |
| `arg_min(T,K)`, `argmin(T,K)`, `min_by(T,K)` | Value associated with the smallest key, skipping pairs with either member null. |
| `arg_max(T,K)`, `argmax(T,K)`, `max_by(T,K)` | Corresponding largest-key selection. |
| `arg_min_null(T,K)`, `arg_max_null(T,K)` | Skip null keys while allowing a null returned argument. |
| `arg_min(T,K,n)`, `arg_max(T,K,n)` | Return up to n associated values in extremal-key order with the binary variants' null rules. |
| `bool_and(BOOLEAN)`, `bool_or(BOOLEAN)` | Reduce non-null booleans. All-null input returns null. |
| `bit_and(INTEGER)`, `bit_or(INTEGER)`, `bit_xor(INTEGER)` | Reduce fixed-width bit patterns, preserving the declared integer width. |
| `bit_and(BIT)`, `bit_or(BIT)`, `bit_xor(BIT)` | Initialize each group, list or window frame from its first non-null input. Skip nulls and return null when no value contributes. Apply the corresponding packed operator from §11.4.1 to each later input. Reject unequal lengths within one reduction. Preserve published results when a frame advances or the accumulator changes. |
| `bitstring_agg(INTEGER [, min, max]) -> BIT` | One bit per integer in the inclusive range, with duplicates setting the same bit. Explicit bounds determine output range and must reject out-of-range values. |
| `list(T)`, `array_agg(T) -> LIST<T>` | Collect accepted values including nulls. |
| `string_agg(VARCHAR [, delimiter])`, `group_concat(...)`, `listagg(...)` | Join non-null strings in consumption order, defaulting to comma. Delimiter is a query-level scalar argument with explicit null propagation. |
| `geometric_mean(N)`, `geomean(N) -> DOUBLE` | Exponential of the mean logarithm for positive inputs. Reject negative inputs and define zero handling through numeric domain rules. |

For bounded list selectors, n must be a positive non-null integral scalar within resource limits. Reject negative, zero and oversized values during binding when constant. Equal extremum keys require aggregate ORDER BY for a prescribed winner. Top-n state should use bounded heaps rather than sort all rows when the required semantics permit it.

### 15.5 Exact statistics and quantiles

**Target** statistical functions use numerically stable centered moments. Let n be the valid count, Sxx the sum of squared centered x values, Syy the corresponding y quantity and Sxy the cross product. Mergeable parallel states must preserve valid counts, means and these centered moments.

| Signature | Required semantics |
| --- | --- |
| `var_pop(N)`, `variance_pop(N)` | Sxx divided by n, null for n = 0. |
| `var_samp(N)`, `variance(N)`, `var_sample(N)` | Sxx divided by n minus one, null for n < 2. |
| `stddev_pop(N)`, `stddev_samp(N)`, `stddev(N)` | Square root of corresponding population or sample variance. |
| `sem(N)` | Sample standard deviation divided by square root of n. |
| `covar_pop(y,x)`, `covar_samp(y,x)` | Sxy divided by n or n minus one over complete pairs. |
| `corr(y,x)` | Sxy divided by square root of Sxx times Syy. No complete pairs yields SQL null. A nonempty sample with a zero denominator produces NaN. |
| `regr_count(y,x)` | Number of complete pairs, including zero on empty input. |
| `regr_avgx(y,x)`, `regr_avgy(y,x)` | Complete-pair means. |
| `regr_sxx(y,x)`, `regr_syy(y,x)`, `regr_sxy(y,x)` | Complete-pair centered sums. |
| `regr_slope(y,x)`, `regr_intercept(y,x)` | Sxy/Sxx and mean y minus slope times mean x. For a nonempty sample with constant x, return NaN for slope and null for intercept. |
| `regr_r2(y,x)` | Squared correlation. Return null for constant x and one for constant y when x varies. |
| `skewness(N)`, `kurtosis(N)`, `kurtosis_pop(N)` | Bias-corrected sample skewness, sample excess kurtosis and population excess kurtosis. Require respectively three, four and two non-null values. Insufficient samples and constant inputs return SQL null. |
| `entropy(T) -> DOUBLE` | Negative sum of p times log2(p) over non-null frequencies. |
| `mode(T [ORDER BY keys]) -> T` | Most frequent non-null value with consumption order deciding equal frequencies. |
| `quantile_disc(T,p)`, `quantile(T,p)` | Sorted accepted value at max(ceil(p*n)-1,0), using zero-based indexing. |
| `quantile_cont(N,p)` | Linear interpolation at index p*(n-1). Temporal overloads interpolate in their declared precision. |
| `quantile_disc(T,LIST<DOUBLE>)`, `quantile_cont(N,LIST<DOUBLE>)` | Evaluate each requested fraction and preserve fraction-list order and duplicates. |
| `median(T)` | Continuous middle value for interpolatable numeric and temporal inputs, discrete middle for other supported orderable types. |
| `mad(N)` | Median of absolute deviations from the median. Temporal results use the corresponding interval type. |

Fractions must be non-null scalars or non-null list elements within [0,1]. Empty fraction lists produce empty lists for nonempty groups. Invalid fractions are errors. Exact quantiles must support bounded-memory external selection or sorting and must never quietly switch to approximation.

`percentile_cont(p) WITHIN GROUP (ORDER BY x)` and `percentile_disc(p) WITHIN GROUP (ORDER BY x)` normalize to continuous and discrete quantiles. DESC reverses the value ordering. Ordered-set `mode() WITHIN GROUP (ORDER BY x)` normalizes to the mode aggregate with ordering. Reject unsupported multi-key percentile ordering.

### 15.6 Approximation, histograms and shape summaries

**Target** `approx_count_distinct(T) -> BIGINT` uses a mergeable cardinality sketch over non-null values. `approx_quantile(N,p)` and its list-fraction overload use a mergeable quantile digest. `reservoir_quantile(N,p[,sample_size])` and its list-fraction overload sample accepted values with default sample size 8192. `approx_top_k(T,k) -> LIST<T>` estimates the k most frequent non-null values with bounded state. Inputs, fraction constraints and empty-state behavior follow their exact counterparts. Validate positive k and sample size and reject allocation sizes exceeding query limits.

Approximate functions must publish algorithm version, accuracy parameters, merge rules and reproducibility constraints. Accuracy is a distributional promise and must be verified across monotone, duplicate-heavy, skewed and adversarial inputs. Small exact data sets must not be used as the only accuracy evidence. Sketch serialization must include its version if persisted into `.dbrx` materialized state.

`histogram(T) -> MAP<T,BIGINT>` counts distinct non-null values. `histogram(T,boundaries) -> MAP<T,BIGINT>` counts intervals ending at the supplied boundaries, with the first interval extending below the first boundary. Boundaries are normalized into ascending unique keys. Bins are right-closed and later bins exclude their lower boundary. A catch-all bin is added when observations exceed the greatest boundary. `histogram_exact(T,elements)` counts the requested elements with an additional catch-all bucket for other values. `is_histogram_other_bin(T)` identifies the type-specific catch-all key. Catch-all representation and collisions with valid extremal domain values must follow a single type-wide contract.

`histogram_values(source,column[,bin_count[,technique]])` and `histogram(source,column[,bin_count[,technique]])` are table-level conveniences producing boundary/count rows and any declared visualization column. Their source binding and execution belong to the table-function layer. They must share the aggregate bin implementation. `equi_width_bins(min,max,count,nice)` supplies normalized boundaries and validates ordered finite endpoints and positive count.

`lttb(x,y,n [ORDER BY x]) -> LIST<STRUCT<x,y>>` performs largest-triangle-three-buckets downsampling. Preserve endpoints, use x ordering, reject n below the algorithm's supported minimum, and return all valid points when n exceeds input count. Tie handling, null pairs and repeated x coordinates require explicit catalog documentation and golden examples before release.

### 15.7 Window definitions and navigation

**Target** accepts inline `OVER (...)`, named `WINDOW w AS (...)`, and legal named-window inheritance. Reject cycles, undefined names and conflicting partition, order or frame replacement. Shared definitions may reuse partition sorting while retaining separate frame and function state. Window expressions are legal in SELECT, ORDER BY and QUALIFY and are illegal in WHERE, GROUP BY and HAVING at the same query level.

| Signature | Required semantics |
| --- | --- |
| `row_number() -> BIGINT` | One-based ordinal within partition order. |
| `rank() -> BIGINT` | One-based first ordinal of the peer group, with gaps. |
| `dense_rank() -> BIGINT` | One-based peer-group ordinal without gaps. |
| `percent_rank() -> DOUBLE` | (rank-1)/(partition_count-1), zero for a singleton. |
| `cume_dist() -> DOUBLE` | Number of rows through the final peer divided by partition count. |
| `ntile(buckets) -> BIGINT` | For each row, evaluate the bucket count in that row's context and assign its partition ordinal using that count. Buckets differ in size by at most one, with larger buckets first. |
| `lag(T[,offset[,default]])`, `lead(T[,offset[,default]])` | Value offset rows before or after current row, default offset one and default result null. Default and offset expressions evaluate in the current row context. |
| `first_value(T)`, `last_value(T)` | First or last frame value. |
| `nth_value(T,n)` | Evaluate n in the current row's context and return the one-based nth eligible frame value, or null when absent. |
| `fill(N ORDER BY K)` | Replace nulls by linear interpolation along one arithmetic ordering key, extrapolating using the nearest usable pair at the ends. |

Navigation accepts IGNORE NULLS and RESPECT NULLS, defaulting to respect. IGNORE NULLS counts only non-null values for navigation. It does not change the ordering or partition membership of other functions. Aggregate windows retain their aggregate null policy. All aggregate functions support OVER, including DISTINCT, FILTER and argument ORDER BY where meaningful. `first` and `last` in window position resolve to value-function behavior, and unsupported aggregate-only syntax on those spellings must receive a binding error.

For `ntile(buckets)` and `nth_value(T,n)`, the current row's argument must evaluate to a non-null positive integral value within the signed 32-bit range. Null, fractional, non-positive and out-of-range values are errors. Without an argument ordering, apply the bucket count independently to each row's ordinal and the full partition size, regardless of the frame or exclusion. Bucket sizes may vary across the result.

`first_value`, `last_value` and `nth_value` accept an argument `ORDER BY` after their operands and before an optional null treatment, for example `nth_value(v, n ORDER BY k DESC IGNORE NULLS) OVER (...)`. Determine the frame using the window ordering and bounds, apply its exclusion, then order the remaining rows by the argument ordering. Ties in that ordering retain their window order. Without an argument ordering, use window order. Apply `IGNORE NULLS` to the ordered eligible values before selecting the first, last or nth value. `RESPECT NULLS` retains them. An empty eligible frame yields null. The argument ordering does not change partition membership, frame bounds, peers or exclusions.

For `lag` and `lead`, accept an argument ordering after the final operand and before null treatment. Find the current row in the stable secondary ordering, then count eligible preceding or following values within the frame. Preserve the insertion position of an excluded row or skipped null. A zero offset returns the current value. Evaluate the default only when the requested neighbor is absent. A null neighbor under `RESPECT NULLS` remains null.

For `row_number(ORDER BY ...)`, `rank(ORDER BY ...)`, `percent_rank(ORDER BY ...)`, `cume_dist(ORDER BY ...)` and `ntile(n ORDER BY ...)`, determine the eligible rows after frame exclusion. Return null on an empty frame. Count eligible keys strictly before the current key to compute zero-based rank. Add one for `rank`. Divide the zero-based rank by the eligible count minus one for `percent_rank`, returning zero for a singleton. For `cume_dist`, divide the number of keys preceding or tied with the current key by the eligible count. Break ties in window order for `row_number` and `ntile`. Distribute remainder rows among the first buckets. Keep all partition indexes local to the enumeration.

Function-local ordering is distinct from partition peer ordering. Support local ORDER BY for navigation and ranking overloads where declared by the compatibility catalog, excluding dense_rank. Evaluate that ordering over the function's eligible frame. Do not silently ignore unsupported modifiers. Final result ordering still requires an outer ORDER BY.

Interpolation requires exactly one ordering expression and arithmetic-compatible value/key types. With known points (0,0) and (2,10), x=1 becomes 5 and x=3 becomes 15. If insufficient distinct-key anchors exist, retain null. Exact decimal interpolation must use defined scale and rounding. An all-null partition remains null. Duplicate anchor positions must not cause division by zero.

### 15.8 Frames, peers and exclusion

**Target** supports ROWS, RANGE and GROUPS with bounds UNBOUNDED PRECEDING, n PRECEDING, CURRENT ROW, n FOLLOWING and UNBOUNDED FOLLOWING. A single bound abbreviates a frame ending at CURRENT ROW. Bounds must not specify a start after its end category. Negative or null offsets are errors. ROWS and GROUPS require integral offsets. Partition boundaries crop frames.

Without ORDER BY the default frame is the entire partition. With ORDER BY the default is RANGE BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW. ROWS CURRENT ROW selects only the physical current row. RANGE and GROUPS CURRENT ROW include the current peer group. Peers compare equal on all partition ordering expressions, including null placement and collation.

ROWS offsets count rows. GROUPS offsets count peer groups. RANGE offsets compare ordering values using addition/subtraction in the key domain and require exactly one arithmetic ordering expression. Numeric keys accept compatible numeric offsets and temporal keys accept compatible intervals. Descending order reverses the direction of PRECEDING and FOLLOWING in value space. Null current keys use peer semantics rather than perform arithmetic on null. Unbounded and peer-only RANGE frames permit multiple ordering keys.

EXCLUDE NO OTHERS retains the computed frame. EXCLUDE CURRENT ROW removes the current physical row. EXCLUDE GROUP removes the current row and all its peers. EXCLUDE TIES removes other peers while retaining the current row when it belongs to the frame. Exclusion is applied after frame bounds and may create a noncontiguous frame. Empty-frame count returns zero and other reductions follow empty-input rules. Ranking and navigation functions must use the function-specific applicability of frames and exclusion and must not accidentally adopt aggregate-only behavior.

QUALIFY predicates may reference selected window aliases or contain their own window calls. Boolean null is rejected in the same way as WHERE. A query must contain a window expression in SELECT or QUALIFY. QUALIFY must be evaluated once per computed output row before limiting.

### 15.9 Execution and acceptance criteria

**Proposed** implements composable aggregate descriptors with initialize, add, merge and finalize operations, plus optional remove and ordered-state capabilities. The runtime chooses hash grouping, streaming grouping, segmented window reduction or spillable sorting from capabilities. Exact sliding windows may use inverse updates only where numerically and semantically safe. DISTINCT sliding frames need reference counts. Ordered lists, quantiles and exclusions require order-aware state. A segment tree can combine disjoint included ranges without recomputing every aggregate from every frame. These choices remain implementation options and must preserve the target results.

Window execution must observe cancellation during partition processing and potentially long frame scans and ordering operations, propagating cancellation rather than returning partial results.

**Target** reactive execution must retract or recompute affected groups and partitions after inserts, deletes and key updates. Updates moving a row between partitions affect both partitions. No intermediate half-updated ranking or subtotal set may escape the transaction snapshot. Incremental approximation must declare whether deletions cause state rebuild. Snapshot and asynchronous observation paths must produce equivalent final results. Acceptance tests use TUnit assertions and the required test MCP server when implemented. The SQL below defines normative test vectors and has not been executed as part of this documentation work.

**AGGREGATE-01** Empty-state semantics.

```sql
SELECT count(*), sum(x), list(x)
FROM (SELECT 1 AS x WHERE false) t
```

Expected one row `(0,NULL,NULL)`. Adding `GROUP BY x` produces no rows.

**AGGREGATE-02** Independent filters and null retention.

```sql
SELECT count(x), count(*), list(x ORDER BY id),
       sum(x) FILTER (WHERE id > 1)
FROM (VALUES (1,NULL),(2,2),(3,4)) t(id,x)
```

Expected `(2,3,[NULL,2,4],6)`.

**AGGREGATE-03** Subtotal null identity.

```sql
SELECT a, sum(v), grouping_id(a) AS g
FROM (VALUES (NULL,2),('x',3)) t(a,v)
GROUP BY GROUPING SETS ((a),())
ORDER BY g,a NULLS FIRST
```

Expected `(NULL,2,0)`, `('x',3,0)`, `(NULL,5,1)`. Repeating `(a)` repeats both detail rows.

**AGGREGATE-04** Exact quantile selection.

```sql
SELECT quantile_disc(x,0.5), quantile_cont(x,0.5),
       quantile_cont(x,[0.0,0.5,1.0])
FROM (VALUES (1),(2),(9),(10)) t(x)
```

Expected `(2,5.5,[1,5.5,10])` with type-appropriate numeric representation. A fraction of 1.1 raises a binding or execution argument error.

**AGGREGATE-05** Peer-sensitive default framing.

```sql
SELECT id, sum(v) OVER (ORDER BY k) AS s,
       sum(v) OVER (ORDER BY k,id ROWS UNBOUNDED PRECEDING) AS r
FROM (VALUES (1,1,10),(2,1,20),(3,2,30)) t(id,k,v)
ORDER BY id
```

Expected `(1,30,10)`, `(2,30,30)`, `(3,60,60)`.

**AGGREGATE-06** Exclusion and GROUPS.

```sql
SELECT id,
 count(*) OVER (ORDER BY k GROUPS BETWEEN CURRENT ROW AND CURRENT ROW
                EXCLUDE CURRENT ROW) AS peers,
 count(*) OVER (ORDER BY k GROUPS BETWEEN CURRENT ROW AND CURRENT ROW
                EXCLUDE TIES) AS self
FROM (VALUES (1,1),(2,1),(3,2)) t(id,k)
ORDER BY id
```

Expected `(1,1,1)`, `(2,1,1)`, `(3,0,1)`.

**AGGREGATE-07** Navigation with null skipping.

```sql
SELECT id, lag(v IGNORE NULLS) OVER (ORDER BY id) AS prev,
 last_value(v IGNORE NULLS) OVER
   (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS seen
FROM (VALUES (1,10),(2,NULL),(3,30)) t(id,v)
ORDER BY id
```

Expected `(1,NULL,10)`, `(2,10,10)`, `(3,10,30)`.

**AGGREGATE-08** Grouping followed by ranking and qualification.

```sql
SELECT region, category, sum(v) AS total,
 row_number() OVER
   (PARTITION BY region ORDER BY sum(v) DESC,category) AS position
FROM (VALUES ('n','a',2),('n','a',3),('n','b',4),('s','b',7))
 t(region,category,v)
GROUP BY ALL
QUALIFY position = 1
ORDER BY region
```

Expected `('n','a',5,1)` and `('s','b',7,1)`. GROUP BY ALL must derive region and category without treating the window projection as an ordinary grouping expression.

**AGGREGATE-09** RANGE differs from physical row counting.

```sql
SELECT k, sum(v) OVER
 (ORDER BY k RANGE BETWEEN 2 PRECEDING AND CURRENT ROW) AS s
FROM (VALUES (1,10),(2,20),(5,50)) t(k,v)
ORDER BY k
```

Expected `(1,10)`, `(2,30)`, `(5,50)`. Adding another ordering key to this offset RANGE specification raises a binding error.

**AGGREGATE-10** Reactive and bounded execution.

Using the AGGREGATE-08 input, update category b in region n from 4 to 8 in one transaction. The next committed observation must select `('n','b',8,1)` and retain the south result. Repeat under forced spill, cancellation during sorting, and both target frameworks. Validate one complete result snapshot per committed observation, no leaked temporary runs, and equality between batch and reactive final results. Approximate functions additionally require seeded distributional accuracy suites and merge-order variation tests.

## Chapter 16 Planning, execution and performance

### 16.1 Verified baseline and implementation boundary

**Baseline** at 4285590 includes binding-time execution decisions and asynchronous row pipelines. `src/ReactiveDB/SqlExplain.cs` captures projection, filter, ordering, limit, offset, aggregation, window and scan decisions through an isolated `AsyncLocal` capture. It returns `explain_key` and `explain_value` rows for `EXPLAIN SELECT`. It invokes query binding without enumerating result rows. `tests/ReactiveDB.Tests/SqlExplainTests.cs` verifies indexed scan diagnostics, binding failures and a division expression that is never evaluated by explanation. The same tests require `EXPLAIN ANALYZE` to throw `FormatException`.

`src/ReactiveDB/SqlIndexScan.cs` recognizes a restricted conjunction of column-to-literal equalities. It selects captured primary, unique or lookup index candidates and retains normal predicate evaluation. Index extraction falls back when sampling is requested, terms repeat, expressions exceed the recognized grammar or an index key is incompletely constrained. Its key matcher requires the equality term count to equal the index column count. `tests/ReactiveDB.Tests/SqlIndexScanTests.cs` covers composite keys, disjunction fallback, incompatible literals, nulls, linked cancellation and captured transaction versions.

`src/ReactiveDB/SqlExtensions.cs` caches ordering keys and retains a bounded heap when limit plus offset fits its bounded path. Original input positions break ordering ties. `src/ReactiveDB/SqlJoinChain.cs` binds left-associative join chains. These files establish concrete optimizations without establishing a general cost based optimizer. `src/ReactiveDB/SqlVector.cs` implements numeric list vector metrics. Its vectors do not establish a columnar batch execution engine. `src/ReactiveDB/SqlSummary.cs`, `tests/ReactiveDB.Tests/SummaryExecutionTests.cs` and `benchmarks/ReactiveDB.Benchmarks/ExplainBenchmarks.cs` establish summary execution, cancellation coverage and an explanation benchmark.

**Target** requires a separately inspectable bound representation, logical plan, optimized logical plan and physical plan. General cardinality statistics, resource accounting, external algorithms, runtime profiling and parallel pipelines specified below are required work. Existing summary statistics do not constitute optimizer catalog statistics.

### 16.2 Binding and plan contracts

**Target** binding resolves catalog and schema identities, table versions, aliases, correlated scope depth, column identities, function overloads, collations, parameter types and result nullability before choosing algorithms. Bound column references use stable relation and column identities. Physical lowering replaces them with checked batch slots. Projection pruning must retain hidden columns needed by ordering, grouping, partitioning, joins, residual predicates and row identity.

Logical operators express relational meaning independently of execution algorithms. Each records output schema, required ordering, available ordering, estimated cardinality, unique keys, functional dependencies, correlation and effect properties. Physical operators add algorithm, partitioning, memory reservation, spill capability, pipeline dependencies and cancellation checkpoints. Composition supplies reusable expression, comparison, allocation and diagnostics services.

Binding captures the transaction snapshot and catalog dependencies. Prepared plan reuse validates catalog versions, function definitions, collation definitions, relevant settings and parameter type signatures. A changed statistics version can trigger replanning without changing the captured data visibility rules. A plan for one transaction cannot read indexes belonging to a later table version. Parameter specialization may choose different algorithms for different selectivities while preserving parameter conversion and error semantics.

Every expression carries determinism, volatility, side effect, null propagation and possible failure properties. Statement-stable expressions capture one execution value. Volatile expressions retain their required evaluation multiplicity. Sequence advancement and writes cannot be duplicated or removed by expression optimization.

Planning limits cover expression depth, logical nodes, joins considered, rewrite iterations, optimization work and prepared cache memory. Exceeding a structural limit produces a diagnostic identifying the limit before execution begins. Exceeding an optional search budget selects the best valid plan already found and records the fallback. An invalid binding cannot become valid because an empty-input rewrite removes its operator.

### 16.3 Statistics and selectivity

**Target** maintains versioned row counts, null counts, distinct count estimates, min/max summaries, average encoded widths and optional distributions. Exact metadata is distinguished from sampled or estimated metadata. Statistics include collection snapshot, sample size, algorithm and freshness. Distribution estimates must never be used as proof that an operator is empty.

`ANALYZE` collects eligible table statistics and `ANALYZE table_name` limits collection to one table. Collection observes one consistent snapshot. Publication is atomic and does not replace newer table statistics with statistics computed from an older version without recording their staleness. Cancellation leaves the previous published version intact. Large mutations mark affected distributions stale. Constraint-derived bounds and exact row counts remain separately identifiable.

Column statistics handle all-null and empty columns, repeated values, skew, signed zero, nonfinite floating values, collated text and nested values. Min/max pruning uses the same comparison semantics as execution. An unsupported summary type disables that pruning. External metadata is trusted only to the extent guaranteed by its reader and validated file identity.

The estimator propagates equality classes, null rejection, uniqueness and join key information. It models filter conjunction correlation conservatively, disjunction overlap, semi and anti joins, outer join preserved rows, grouping cardinality and limits. Foreign key assumptions require validated constraints visible in the snapshot. Unknown estimates remain explicitly unknown or carry a documented fallback. Estimate arithmetic uses saturating wide counters.

**Proposed** equi-depth histograms, bounded heavy hitter sketches and multicolumn distinct sketches supplement base summaries. Their sizes, error bounds and collection thresholds require measured selection. These choices cannot alter query answers.

### 16.4 Rewrite rules and equivalence

**Target** assigns each rule a stable diagnostic identifier, preconditions and an equivalence contract. A bounded fixed point pass applies local simplification. Exploration of join alternatives has a separate budget. Debug settings can disable individual optimizer rules for differential verification without changing SQL language semantics.

| Rule family | Required semantic checks |
| --- | --- |
| Constant folding | Fold deterministic expressions using execution casts, overflow, collation and null rules |
| Predicate simplification | Preserve three valued logic and evaluation obligations of effectful expressions |
| Filter pushdown | Respect outer joins, lateral dependencies, windows, grouping and sampling boundaries |
| Projection pruning | Preserve hidden keys and expression effects |
| Equality propagation | Respect null-safe equality, type conversion and collation |
| Join elimination | Prove multiplicity and required output preservation from validated constraints |
| Subquery decorrelation | Preserve correlation scope, scalar cardinality failures and null-aware membership |
| Aggregate pushdown | Preserve empty input, distinctness, overflow and aggregate merge semantics |
| Common expressions | Share only expressions with compatible lifetime and evaluation count |
| Top N replacement | Preserve complete ordering, null placement, offset and tie semantics |

Integer arithmetic cannot be reassociated across possible overflow. Floating point associativity cannot be assumed. Decimal scale reduction cannot be moved across rounding boundaries. Text comparison rewrites preserve explicit and inherited collations. `NOT IN` cannot become a plain anti join when a null on either side affects the result.

A filter on the nullable side of an outer join may justify conversion to an inner join only when it provably rejects the introduced null row. Moving an `ON` predicate into `WHERE` requires the same proof. A limit cannot cross a filter, distinct, grouping or join unless a proof preserves the requested page. Sampling and volatile ordering create explicit optimization barriers.

Constant folding does not evaluate expressions in unreachable conditional branches. Execution must respect the language's branch evaluation contract for `CASE`, `COALESCE` and short circuit forms. Error timing may move from execution to binding only where the SQL expression contract permits it and the same failure is inevitable.

### 16.5 Access paths and join selection

**Target** evaluates sequential column scans, segment pruning, primary and secondary lookups, index range scans and external reader pushdown. An access path contains an exactness flag and residual expression. Approximate pruning returns a superset. Every candidate surviving an approximate path is checked with the complete required predicate.

Index keys use canonical SQL equality, ordering, null and collation rules. A lossy numeric probe must fall back or preserve an exact residual. Composite prefix and range access require an index capable of that operation. Hash lookup indexes cannot imply ordered range capability. Additional unrelated conjunctions do not prevent a usable fully constrained index key. Disjunctions may union candidate identities with deduplication before residual evaluation. Index scans preserve snapshot visibility and never expose stale owners.

Costs include input cardinality, decoded bytes, random and sequential reads, build size, selectivity, output multiplicity, sorting, memory pressure, spill traffic and parallel startup. No fixed selectivity threshold is a correctness condition. Dynamic filters derived from join build keys may prune probe scans only after they are valid for the join type and snapshot.

Inner equijoins may reorder across proven associative regions. Outer, positional, lateral, ASOF and effectful joins require explicit legality rules. Join algorithms include hash build and probe, merge over ordered inputs, indexed nested loop and general nested loop fallback. Hash joins use SQL-compatible hash/equality and emit all duplicate matches. Semi joins emit each qualifying left row once. Anti joins and null-aware membership use distinct state machines.

**Proposed** bounded dynamic programming explores connected join subsets with a deterministic greedy fallback for large regions. Adaptive repartitioning can respond to skew after execution starts. Adaptive choices preserve the bound schema, snapshot and required ordering and appear in the final profile.

### 16.6 Vector batches and expression execution

For batch projections and ordering keys, bind `DIVIDE` and `MOD` to the same numeric instructions as `//` and `%`. Preserve the declared width and signedness for identical integer inputs. Promote mixed types before applying range checks. Signed minimum divided by negative one overflows in its result type. The corresponding remainder is zero. Track null validity separately from deferred overflow so an unselected projection does not fail the query. The current zero-divisor profile is specified in §11.2.

**Target** internal batches carry a shared logical row count, typed columns, validity masks and optional selection vectors. Flat, constant, dictionary and arithmetic-sequence representations provide the same logical interface. Nested columns carry child ownership and offsets validated against child lengths. Null storage bytes have no semantic value.

**Proposed** the initial default batch capacity is 2048 rows, configurable internally for tests. Capacity is an implementation parameter. Empty intermediate batches mean no current output and do not mean end of stream. End of stream is explicit. Operators accept partially filled batches and selection vectors with repeated indices.

A kernel receives logical indices and applies selection and validity consistently. Constant expressions may produce constant columns. Dictionary selections compose safely or flatten when nesting becomes expensive. Materialization of a variable length value retains its backing storage until every dependent batch is released. A batch cannot return pooled buffers while a consumer still references them.

Source-generated or statically registered typed kernels cover supported types on `net10.0` and `net11.0` under Native AOT. Dynamic code generation and runtime compilation are excluded. SIMD paths require proven equivalence to scalar paths for overflow, decimal precision, nulls and nonfinite values. The public row API materializes stable row values at its boundary. Holding a returned row cannot observe later pool reuse.

**R18 computed projections.** Eligible unordered direct table scans can evaluate binary `+`, `-`, `*` and `/` expression trees in batches. Leaves are direct INTEGER, BIGINT or DOUBLE columns and integer, long, double or decimal literals. Each binary node must produce DOUBLE: at least one operand is DOUBLE, or the operator is `/`. Thus integral-only addition, subtraction and multiplication are outside this subset, even when enclosed by a DOUBLE expression. Direct output columns may be mixed with computed outputs, including repeated references. Eligible filters and paging retain their ordinary logical behavior. Casts, aggregates, windows, ordering by computed expressions and other unsupported shapes use the row path.

Evaluate each node with the scalar `SqlMath.Binary` contract: propagate null, perform the same numeric conversion and promotion at each node, and preserve the expression tree's operation order. DOUBLE division by zero and nonfinite values follow the scalar floating-point behavior. Do not reassociate expressions or evaluate unselected rows in a way that changes observable results or errors. Partial batches and scalar tails obey the same rules. Ordinary `EXPLAIN` identifies these paths as `scan, computed projection` or, with a filter, `scan, filter, computed projection`. This subset does not imply that the broader expression and batch goals above are complete.

**R18 grouped key tuples.** Direct table scans can group by any number of direct INTEGER, BIGINT, VARCHAR or TEXT columns, including a single nullable text key and mixed nullable tuples. Each component participates in SQL not-distinct equality and compatible hashing. Ordinal text compares by value. Collated expressions retain the row path. Preserve the bound key types and component order in the emitted groups. Assign a dense group identifier on first appearance after filtering. Reuse the identifier across all reductions and subsequent batches in that execution.

The extended path must retain the existing eligible grouped reductions, including COUNT(*), COUNT, SUM, AVG, MIN, MAX and supported integral and text COUNT DISTINCT, as well as DOUBLE reductions. Apply the same filter, null, conversion, overflow and result rules as the row engine. HAVING, output expressions and ordering continue to operate on completed groups. Unsupported grouping expressions, DOUBLE grouping keys, grouping sets, aggregate filters or other unsupported inputs must use the row path without changing the query result or error behavior.

**Vectorized ordering.** Eligible direct table scans may order by a tuple of direct INTEGER, BIGINT, DOUBLE, VARCHAR and TEXT columns, including mixed types and nullable keys. Compare each component with the same SQL value, direction and null-placement rules as the row path. Preserve input order among rows whose complete ordering tuples compare equal; this physical stability does not add a SQL guarantee for peers across different plans or executions. Unsupported ordering terms fall back to the row path with equivalent results and errors.

For a bounded non-percent limit without WITH TIES, use the bounded heap operator reported as `top n` when the checked limit plus offset is less than `int.MaxValue`. An unbounded order, WITH TIES, or a limit plus offset greater than or equal to `int.MaxValue` uses the in-memory operator reported as `sort`. Ordered percentages strictly between 0% and 100% use `sort`, followed by the percent wrapper so that the percentage is computed from the ordered input cardinality. For percentage LIMIT and reservoir sampling, accept only percentages exactly representable by System.Decimal in the closed interval from 0 to 100. Ignore redundant trailing fractional zeros. Calculate the exact product of cardinality and percentage before dividing by 100. Truncate for LIMIT and round to the nearest integer with half rows rounded up for reservoir sampling. Apply offset and limit at their proper logical phase. WITH TIES compares the complete SQL ordering tuple, without treating the physical input-order tie breaker as an additional SQL key.

### 16.7 Operator algorithms and scheduling

**Target** sources feed bounded pipelines of filters, projections and other streaming operators. Sort, hash build, partitioned windows and blocking aggregates form pipeline boundaries. Scheduler dependencies ensure a probe cannot consume an incomplete build. Completion, failure and cancellation travel through every dependency.

| Operator | Required physical behavior |
| --- | --- |
| Filter and projection | Process selected rows and preserve required input order |
| Global aggregate | Emit one result row on empty input using aggregate identity rules |
| Grouped aggregate | Merge thread local states using the aggregate's declared merge contract |
| Distinct and set operations | Preserve SQL equality, null grouping and required multiset counts |
| Sort | Compare full key tuples and support external runs |
| Top N | Retain at most a checked limit-plus-offset candidate budget when applicable |
| Window | Partition and order correctly across batch and spill boundaries |
| Recursive evaluation | Track iteration state and deduplication with cancellation and bounded resources |

Parallel scan tasks claim disjoint morsels. Shared tables and caches use explicit ownership and concurrency rules. Worker local state merges through declared finalization steps. A slow consumer applies backpressure to bound intermediate buffering. Asynchronous I/O uses asynchronous completion and does not occupy a worker while waiting.

Queries without an explicit ordering contract may produce different row order across valid plans. Explicit ordering respects every key and null placement. A repeatable total order requires a unique final key. Existing stable tie behavior must be documented wherever retained as an API contract. Ordered aggregate inputs cannot lose their order in parallel merge.

ReactiveUI.Primitives and ReactiveUI.Primitives.Async provide the designated reactive integration surfaces. Query workers must not require a UI synchronization context. A finite query's completion releases its pipeline resources. Live subscription scheduling, snapshot replacement and change propagation must retain the same SQL evaluation rules while following their dedicated reactive lifecycle contracts.

### 16.8 Memory ownership and external execution

**Target** a query resource manager accounts for retained batches, variable length arenas, hash tables, sort buffers, aggregate states, index pins, queued work and spill buffers. Database, connection and query budgets have defined precedence. Reservations precede growth. Returned pools and shared pages are counted once by their owning account. Runtime overhead and unmanaged process memory are reported separately from enforceable query allocations.

Sort creates bounded sorted runs, then performs a bounded fan-in merge. Hash join partitions build and probe data using the same partition function and recursively repartitions oversized partitions. Skew handling guarantees progress or produces an explicit resource failure. Grouped aggregation partitions or evicts mergeable state. Distinct and multiset operations retain exact counts across partitions. Windows may spill partition payloads while preserving peer groups and frames.

An aggregate with unbounded nonspillable state declares that limitation. The planner cannot promise successful external execution for that aggregate. A single value exceeding an allocation or encoding limit fails deterministically. Huge offsets and limits use checked arithmetic and cannot wrap a bounded allocation into a small positive number.

Spill files reside in a configurable temporary directory outside committed `.dbrx` content. Files carry query ownership, format version, checksums and validated lengths. Reopening a database never treats spill files as committed pages. Temporary disk quotas apply before writes. Disk full, denied access, corrupt spill data and exhausted memory produce distinct diagnostic categories with operator identity.

Cancellation, failure and early consumer disposal close handles and delete owned temporary files. Crash recovery removes only files provably owned by abandoned query sessions. A cleanup failure is recorded without hiding the primary query failure. Spill serialization uses pure C# codecs with bounded reads and no object graph deserialization.

### 16.9 Explanation and runtime profiles

**Target** `EXPLAIN` binds and optimizes without scanning data, advancing sequences or invoking row-level functions. It reports logical and physical operators, schemas, predicates, pushed expressions, residuals, estimates, index choices, ordering, dependencies and spill capability. Readers that require data to discover schema expose that requirement explicitly and cannot silently execute during a side-effect-free explanation.

`EXPLAIN ANALYZE` executes once and consumes the query to completion unless canceled. It reports actual cardinalities and timing alongside estimates. For data-changing statements it performs the same transaction effects as executing that statement once. The surrounding transaction controls rollback. Profiling failure cannot commit a failed write.

Text output serves people. Structured JSON carries a version, stable node IDs, parent-child relationships, units and explicit unknown values. Timing values are nonnegative. Operator wall time, cumulative CPU and blocked time remain separate. Parallel operator times need not sum to query elapsed time. Rows consumed, rows produced, bytes read, cache hits, peak reserved bytes, spilled bytes and spill read/write counts have documented counting points.

Compilation timing separates parsing, binding, optimization and physical lowering. The profile identifies rule applications, parameter specialization and adaptive changes. Sensitive parameter values and row samples are omitted unless explicitly requested through a permitted diagnostics interface. Concurrent profiles cannot mix capture buffers.

### 16.10 Limits, cancellation and measurement

**Target** cancellation checks occur during planning loops, each batch boundary, long comparisons, hash partitioning, aggregate growth and external I/O. Statement and consumer cancellation both apply. Cancellation surfaces as `OperationCanceledException` at the .NET boundary and cannot be reported as successful end of stream. A cancellation arriving after successful commit cannot retroactively undo that commit. Disposal drains no unnecessary input and releases reservations even if no result row was produced.

Benchmarks separate binding, execution, result materialization and storage preparation. Suites cover selective lookup, scans, joins with duplicates and skew, grouping, sort, Top N with offsets, nested values, windows, recursive plans and external workloads. Record dataset seed, schema, row count, distributions, runtime, CPU features, architecture, worker count, memory budget, cache state and binary mode. Native AOT and managed Release runs have separate baselines for each supported target framework.

Measure throughput, latency distributions, allocated bytes, retained peak memory, spill volume and cancellation latency. Correctness compares canonical results or explicitly ordered rows before speed comparisons. A warm cache result cannot stand in for a cold scan result. Threshold gates use repeated measurements on controlled hardware and a documented tolerance. TUnit tests through Mtpunittestmcp use TUnit assertions for functional and resource invariants.

### 16.11 Acceptance criteria

**OPTIMIZER-01** Binding precedes elimination. `EXPLAIN SELECT missing FROM (VALUES (1)) t(x) WHERE FALSE` fails with an unknown column diagnostic. `EXPLAIN SELECT 1 / 0 FROM range(10)` produces a plan without executing the division.

**OPTIMIZER-02** Null logic survives every enabled rule set. `SELECT x FROM (VALUES (1),(2),(NULL)) t(x) WHERE x NOT IN (1,NULL)` returns zero rows. Optimized and rule-disabled executions return identical results.

**OPTIMIZER-03** Outer join transformation preserves null extension. `SELECT a.x,b.y FROM (VALUES (1),(2)) a(x) LEFT JOIN (VALUES (1)) b(y) ON a.x=b.y ORDER BY a.x` returns `(1,1),(2,NULL)`. Adding `WHERE b.y IS NULL` returns only `(2,NULL)`.

**OPTIMIZER-04** Index residuals remain exact. After `CREATE TABLE opt_i(id INT PRIMARY KEY,k INT,v INT)`, `INSERT INTO opt_i VALUES (1,7,10),(2,7,20),(3,NULL,30)` and `CREATE INDEX opt_k ON opt_i(k)`, `SELECT id FROM opt_i WHERE k=7 AND v>10 ORDER BY id` returns `2` through every valid access path. Explanation identifies any index candidates and retained residual.

**OPTIMIZER-05** Top N respects offset. `SELECT x FROM (VALUES (4),(1),(3),(2)) t(x) ORDER BY x LIMIT 2 OFFSET 1` returns `2,3`. Heap, full sort and forced external sort agree. `LIMIT 0` emits no rows and releases source resources.

**OPTIMIZER-06** Statistics alter estimates without altering answers. Create and populate `opt_i` as above, run `ANALYZE opt_i`, then repeat `SELECT COUNT(*) FROM opt_i WHERE k=7`. The answer remains `2`. The profile identifies the collected statistics version. Canceled analysis preserves the previous version.

**OPTIMIZER-07** Vector representation is transparent. Execute `SELECT SUM(x),COUNT(x) FROM (VALUES (1),(NULL),(3)) t(x)` at capacities 1, 2 and 2048 with flat, constant and dictionary test inputs. Every result is `(4,2)`. Repeated selection indices count repeated logical rows.

**OPTIMIZER-08** Join multiplicity survives repartitioning. `SELECT COUNT(*) FROM (VALUES (1),(1)) a(x) JOIN (VALUES (1),(1),(1)) b(y) ON a.x=b.y` returns `6` with one worker, multiple workers and forced spill.

**OPTIMIZER-09** Empty aggregate state remains correct. `SELECT COUNT(*),SUM(x) FROM (SELECT 1 AS x WHERE FALSE) t` returns one row `(0,NULL)` under local and parallel aggregation.

**OPTIMIZER-10** Runtime explanation executes once. `EXPLAIN ANALYZE SELECT COUNT(*) FROM range(100)` records an aggregate producing one row and its source producing 100 rows. Ordinary explanation records no runtime rows. JSON output validates against its published schema.

**OPTIMIZER-11** External execution is bounded. Under a test budget smaller than the input, `SELECT i FROM range(100000) t(i) ORDER BY i DESC` returns exactly 100000 descending values, reports spill traffic and leaves no owned temporary files after completion. Repeat with early disposal, canceled enumeration, disk quota exhaustion and injected corrupt spill data. Each case releases every reservation.

**OPTIMIZER-12** Snapshot correctness survives plan reuse. Prepare `SELECT id FROM opt_i WHERE k=7 ORDER BY id` against a captured transaction, update `id=1` to `k=8` in a later committed transaction, and execute both views. The captured view returns `1,2` and the new view returns `2`.

**OPTIMIZER-13** Cancellation remains observable. Enumerate `SELECT i FROM range(1000000000) t(i) ORDER BY i DESC`, cancel the statement during sort and assert `OperationCanceledException`. Repeat with the consumer token and during spill merge. The scheduler stops dependent tasks and the resource manager reaches zero query-owned reservations.

**OPTIMIZER-14** Equivalence testing covers error behavior. A TUnit generated corpus varies nulls, duplicate keys, overflow boundaries, collations and correlated subqueries. Each legal optimization produces the same typed multiset, ordering contract or defined error category as its reference plan. Failures preserve the seed and both structured plans.

**OPTIMIZER-15** R18 grouped tuples select the vectorized grouped aggregate for eligible direct table scans and produce the same schema and results as the row path. For rows `(1,'a',2)`, `(1,'a',3)`, `(1,NULL,4)`, `(NULL,'a',5)` and `(NULL,NULL,6)` in nullable INTEGER, TEXT and INTEGER columns `(i,t,v)`, grouping by `(i,t)` and selecting `COUNT(*)`, `SUM(v)` and `COUNT(DISTINCT v)` yields respectively `(1,'a',2,5,2)`, `(1,NULL,1,4,1)`, `(NULL,'a',1,5,1)` and `(NULL,NULL,1,6,1)`, as an unordered bag. A nullable text key alone coalesces both null rows, while distinct non-null text values remain separate according to the row engine's comparison rules. Cover BIGINT and VARCHAR, repeated and differently ordered key components, three or more keys, duplicate and all-null keys, empty input and filtered selections spanning full batches and a partial tail.

**OPTIMIZER-16** Exercise each eligible grouped reduction, including integral and text distinct counts and DOUBLE reductions, on mixed key tuples with null and duplicate aggregate inputs. Compare vectorized and row executions for typed results, nulls and defined errors. Use the row engine's DOUBLE accumulation and comparison behavior. Verify the plan identifies vectorized grouping for eligible cases, including computed INTEGER, BIGINT and DOUBLE keys and direct DOUBLE keys. Verify row fallback for collated keys, grouping sets, unsupported key expressions, sources other than direct tables and unsupported aggregate forms such as `SUM(DISTINCT v)` and `MEDIAN(v)`. Repeat representative cases under supported execution modes and Native AOT on `net10.0` and `net11.0`. Cancellation during scanning or accumulation must stop execution and release owned resources.

**OPTIMIZER-17** Compare vectorized and row execution on mixed direct INTEGER, BIGINT, DOUBLE, VARCHAR and TEXT order keys with nulls, duplicate complete tuples, independent directions and explicit null placement. Verify stable input order for peers in the vectorized path, including across batches, and verify unsupported order terms select the row fallback. Check `top n` for bounded limits and offsets below `int.MaxValue`, and `sort` for unbounded ordering, WITH TIES and limit plus offset at or above that boundary. For ordered percentages strictly between 0% and 100%, check that the percentage wrapper receives all sorted rows. Verify that 0% exits without scanning and 100% uses the unbounded path. Verify full-tuple ties, offset and result schema against the row path.

## Chapter 17 Streams, file access and interchange

### 17.1 Scope and verified implementation

**Baseline** at `4285590` includes caller-owned CSV readers and writers in `src/ReactiveDB/Csv.cs`, immutable delimiter and quote configuration in `src/ReactiveDB/CsvOptions.cs`, header dictionaries in `src/ReactiveDB/CsvDictionaries.cs`, generated-metadata JSON Lines serialization in `src/ReactiveDB/JsonLines.cs`, and stream query binding in `src/ReactiveDB/JsonLinesQueryExtensions.cs`. Relevant coverage lives in `tests/ReactiveDB.Tests/CsvTests.cs`, `CsvReadBoundaryTests.cs`, `CsvDialectTests.cs`, `CsvCancellationTests.cs`, `CsvDictionariesTests.cs`, `JsonLinesTests.cs`, and `JsonLinesQueryTests.cs` under that test directory.

Baseline CSV preserves fields across arbitrary reader boundaries, recognizes CR, LF and CRLF, doubles embedded quote characters, and distinguishes unquoted empty fields from quoted empty strings. It does not automatically consume a header or require a fixed width. Malformed quoting throws `FormatException` with logical record and field locations. Earlier valid records can already have been delivered. The reader remains open. Baseline JSON Lines uses explicit `JsonTypeInfo`, bounded record buffering and compact UTF-8 output with LF termination. Blank and malformed records throw `JsonException`. Caller streams remain open. These capabilities do not establish general SQL file discovery, database export, or cloud filesystem support.

**Target** requirements below extend those primitives into relational file access on net10.0 and net11.0 with Native AOT. Every example below specifies required behavior and is not an assertion that its SQL interface already exists. File functions produce ordinary finite relations whose inferred schema is fixed before rows are exposed.

### 17.2 File resolution, ownership and execution

**Target** provides `read_csv`, `read_csv_auto`, `read_json`, `read_json_auto`, `read_ndjson`, `read_json_objects`, `read_ndjson_objects`, `read_text` and `read_blob`. Paths may be single strings, ordered lists or globs. Explicit lists retain list order and multiplicity. Glob expansion is deterministic by normalized path order when insertion order preservation is enabled. An unmatched required input is an error. A present zero-byte file is distinct from an absent file. File names used in diagnostics retain their original spelling while normalized identities prevent accidental duplicate discovery during one glob expansion.

Local filesystem adapters support literal paths and documented wildcard patterns including `*`, `?`, character classes and recursive `**`. Match only files. Establish platform rules for path case and separators through the filesystem adapter. Resolve relative paths against the session working directory captured at statement binding. Parameter values remain path values and cannot inject SQL. Never infer a directory traversal restriction from SQL quoting. Configured allowed roots and external-access policy apply after canonical resolution, including symbolic-link handling.

A file relation exposes an optional filename column and optional Hive directory partition columns. Partition discovery recognizes `key=value` directories, percent-decodes values once, and applies explicit partition types before inference. Missing partition keys produce nulls when schema union is enabled. Contradictions between physical and partition columns fail unless a documented precedence option resolves them. Virtual columns cannot silently replace user columns. Filename and partition filters may prune files before opening them.

Streams supplied through C# remain caller-owned unless an explicit ownership parameter transfers ownership. Library-opened files, decompression wrappers and network responses are disposed on completion, cancellation, exception and abandoned enumeration. Leave-open wrappers must not dispose the underlying caller object. Input buffering is bounded by configured record, nesting and total memory limits. Schema sampling from a nonseekable stream retains or spools the sampled prefix and replays it exactly once. It must not discard records or require seeking. Concurrent enumeration of one nonseekable handle fails clearly unless an explicit replay source is provided.

Cancellation reaches file open, network requests, reads, decompression, inference, parsing, row conversion, writes and publication. Propagate cancellation without relabeling it as a malformed record. Backpressure prevents a slow consumer from causing unbounded read-ahead. Parallel parsing must preserve record order when requested and merge errors deterministically by file and record position.

### 17.3 CSV reading and inference

**Target** CSV parsing uses a state machine over decoded characters with states for field start, unquoted field, quoted field and closed quote. Decoder and parser state survive all buffer boundaries. Quoted newlines belong to one logical record. Record numbering, physical line numbering and byte offsets are separate diagnostic values. A final unterminated record is valid when quoting is complete. An unfinished quoted field fails. A trailing delimiter creates a final field. Embedded NUL is retained as data if the configured text policy permits it.

| Option family | Required behavior |
| --- | --- |
| Dialect | `delim` and `sep` aliases, quote, escape, newline, comment and strict parsing options bind before reading. Conflicting aliases fail. Support documented multibyte UTF-8 delimiters without splitting them across buffers. |
| Header | Explicit header true or false overrides detection. `names`, normalization and duplicate-name handling produce stable unique names. Empty names receive generated names. |
| Schema | `columns` supplies ordered names and types. `types` overrides selected inferred columns. Reject unknown names, duplicate overrides and inconsistent widths. |
| Inference | `auto_detect`, `sample_size`, `auto_type_candidates`, `all_varchar`, date and timestamp formats, and decimal separator govern detection. Full-file sampling uses `-1`. |
| Null handling | `nullstr` accepts configured spellings, `allow_quoted_nulls` controls quoted matches, and `force_not_null` preserves text in selected columns. Empty string and SQL null remain distinguishable. |
| Shape | `skip`, comments, header handling and `null_padding` apply in a defined sequence. Excess fields fail unless an explicit compatible policy handles them. |
| Resource limits | Buffer size, maximum line or record size, parallelism and sampling bounds are checked before allocating large buffers. |
| Files | `union_by_name`, filename, Hive partitioning, compression and encoding share the file layer. |
| Fault handling | Strict mode, `ignore_errors`, reject capture and reject limits determine whether a bad record aborts or is omitted. |

Dialect detection considers a bounded candidate set and scores consistent widths, nonempty records and valid quoting. Explicitly supplied properties constrain candidates independently. An explicit delimiter must not disable type or header inference. The chosen dialect and schema are available through a sniffing interface which can emit a reproducible reader invocation. Equal-scoring candidates use a documented deterministic tie-breaker. Empty input with no explicit schema cannot invent meaningful column types and must return a documented empty-schema result or a binding diagnostic consistently.

Type inference eliminates incompatible candidates across sampled non-null values and selects the narrowest remaining supported type according to a published order. Numeric parsing uses invariant rules and checked overflow. Preserve exact integers and decimals without an intermediate floating representation. Ambiguous dates require explicit formats or deterministic documented preferences. Header detection must not silently drop a first data row solely because it contains text. An explicit schema bypasses schema inference while retaining applicable dialect detection. Values outside the sample that violate the selected type fail at execution rather than widening an already-published schema.

Across files, positional matching requires compatible widths and casts. Name union constructs a deterministic union of names, inserts null for absent fields and computes common types before producing rows. Each file can have its own inferred dialect and header. A header in a later file is not a data row. Cast errors report the source name and target type. Projection may avoid unnecessary conversion but must not conceal malformed record structure.

### 17.4 CSV writing

**Target** `COPY ... TO` and C# writers share a serializer. Options cover header, delimiter, quote, escape, newline, null spelling, forced quoting, date and timestamp formats, encoding and compression. Output defaults are stable and documented. Quote values containing separators, quotes or record terminators. Double or escape quote characters according to the selected dialect. Preserve embedded CR and LF. Quote literal strings that would otherwise parse as configured null values. Write SQL null as the configured unquoted null spelling unless the format explicitly defines another representation.

Header-only output for an empty relation is valid with header enabled. Without a header, an empty relation creates an empty payload. Output column order follows the query projection or explicit COPY column list. Date, time, timestamp and decimal output round-trips through a matching explicit schema without culture-dependent formatting. Unsupported nested CSV values require a documented canonical text encoding or an explicit conversion and must never use incidental CLR `ToString()` output.

### 17.5 JSON files and JSON Lines

**Target** JSON supports newline-delimited values, a top-level array and unstructured concatenated documents through explicit format selection and deterministic auto detection. Record mode projects object properties into columns. Object mode returns validated JSON values without shredding their fields. A top-level array in array mode expands its elements into rows. Arrays inside an object remain nested column values. Whitespace outside JSON values is permitted. A BOM is accepted only where the selected UTF encoding permits it. Invalid UTF-8 fails rather than silently inserting replacement characters.

Reader options include `format`, `records`, `auto_detect`, ordered `columns`, `sample_size`, `maximum_depth`, `maximum_object_size`, `union_by_name`, filename and partition settings, date and timestamp formats, compression and encoding where supported. Structural inference controls include map inference threshold and field appearance threshold. Document precisely whether maximum depth limits inference, parsing, or both. A value must never bypass the parser depth safety bound merely because schema inference stopped earlier.

Infer object fields across the sampled values, preserving deterministic first-seen field order. Missing properties become SQL null. JSON null maps to SQL null in relational projection while raw JSON mode preserves the JSON value. Booleans remain boolean. Numbers use exact integer and decimal candidates before floating types. Mixed compatible numeric types widen predictably. Incompatible scalars, objects and arrays require a common JSON representation or a clear schema error. Lists infer a common element type. Empty lists and all-null fields must be representable without arbitrary data-dependent changes after binding.

Duplicate object keys require a published deterministic policy shared with scalar JSON functions. Explicit column schemas control casts and nested field projection. Preserve the distinction between a missing key and JSON null when users select raw JSON or existence predicates. Unknown fields may be ignored only under a documented projection policy. A failed conversion must include a JSON path, expected type, file and record identity.

JSON Lines boundaries follow physical LF separators with optional preceding CR. Escaped `\n` inside a JSON string does not split records. A final complete record without LF is accepted. Baseline blank-line rejection remains the default for the existing C# API. Any SQL compatibility mode allowing blank lines must be an explicit reader policy. Error skipping is permitted only when the parser can find a trustworthy next record boundary. General malformed array documents cannot resume safely by searching for a comma.

JSON output writes one object per row with LF by default. An array option writes one valid JSON array, including `[]` for zero rows. Escape property names and strings with a standards-compliant writer. Do not emit NaN or infinity as invalid JSON numbers. Define their conversion policy explicitly. Exact decimals and large integers retain lexical precision. SQL null becomes JSON null. Timestamp and binary encodings must be documented and reversible through an explicit schema. Generated `JsonTypeInfo` and explicit accessors remain the supported typed C# path under Native AOT. Relational schema serialization uses known value writers rather than runtime code generation or reflection-based serializer fallback.

### 17.6 COPY and database transfer

The current SQL `COPY FROM` accepts one local path, an ordered list of paths, or leaf-name globs such as `COPY t FROM ['a.csv', 'sub/*.csv'] (HEADER true)`. Lists retain order and repeated paths. Each `*` or `?` glob matches files nonrecursively and case-sensitively in ordinal order. A pattern that matches no files in an existing directory raises `FileNotFoundException`. Directory wildcards, character classes, brace expansion and remote paths are unsupported. Every path must be within the host-granted `FileTransferRoot`, including absolute paths. Lists and globs apply only to `FROM`.

Without an explicit `FORMAT`, infer the format from the first expanded path and reject differing inferred formats with `FormatException`. An explicit format applies to every input. Stream CSV, JSON and Parquet inputs into one atomic insertion. CSV headers apply separately to each file. For multiple files, CSV conversion diagnostics count data rows from one across files, excluding headers. A single input retains header-inclusive numbering. Invalid transfer syntax raises `FormatException`.

**Target** `COPY table [(columns)] FROM path (options)` loads into an existing schema. `COPY table TO path` and `COPY (query) TO path` export a consistent statement snapshot. Explicit format overrides extension inference. Missing or ambiguous formats fail with supported choices. Bind unknown options, invalid combinations and unwritable destinations before consuming the query when feasible. COPY returns the count of successfully transferred rows. An optional file-return mode reports generated paths and per-file row counts.

COPY FROM is atomic within its transaction. Conversion failure or cancellation rolls back all rows from that statement, including earlier parsed batches. Explicit error skipping changes which rows qualify for insertion but does not weaken constraints on accepted rows. Defaults, generated columns, identity rules and constraints follow the insertion chapter. An omitted target column follows normal insert semantics. Match column lists by name and import fields by the documented source order.

Writers stage local output and publish only after successful completion. Existing destinations fail by default. Explicit overwrite and append policies are separate. Partitioned writes support partition columns, optional omission of those columns from payloads, filename templates, per-thread files, target file size, row-count rotation and maximum open writers. Partition values are encoded safely into path components. A null partition value uses a stable documented marker. File names must be collision resistant across parallel writers. Append never truncates existing files and verifies compatible layout before publication.

`EXPORT DATABASE` creates schema definitions, data files and load instructions in a directory. Include persistent schemas, tables, constraints, sequences, views, indexes and other supported persistent catalog objects in dependency order. Exclude session secrets and transient objects. Record format options and relative file paths so the directory can move. Quote all identifiers and literals in generated SQL. Export a consistent database snapshot and publish a completion manifest only when every required file succeeds.

`IMPORT DATABASE` validates the manifest, referenced paths, supported version and required features before applying changes. Execute schema and data restoration in dependency order with transactional rollback where supported. Existing-object conflicts fail unless explicitly resolved. Imported scripts do not receive permission to load executable extensions or access arbitrary external paths implicitly. A `.dbrx` database remains the native persisted database artifact. Directory export is a portable logical transfer and cannot be treated as a raw replacement for that file.

### 17.7 Remote access, compression and whole-file readers

**Target** remote adapters support HTTP and HTTPS reads plus object storage listing, ranged reads and writes when configured. Credentials are obtained from scoped providers and never embedded in plans, errors, generated load SQL or reject records. Signed query parameters are redacted. Scheme support is discoverable. Unsupported schemes fail before attempting local path interpretation. Redirects reapply access policy. Timeouts, retries and cancellation have bounded budgets. Retry only idempotent operations or explicitly resumable staged writes.

Object listing paginates to completion and applies glob filtering consistently. Pin version identifiers or validators where available so sampling and execution see the same content. A changed remote object fails clearly or restarts the statement before exposing rows. Range responses must be checked for correct offsets and lengths. A server ignoring ranges requires bounded sequential fallback. Remote publication uses a completion manifest because directory rename may be unavailable. Partial uploads must not appear as a completed export.

Compression selection accepts explicit codec or auto selection with documented extension and signature precedence. At minimum plan gzip and Zstandard compatibility alongside uncompressed streams. Additional codecs require a managed Native AOT implementation and compatibility tests. Reject incompatible explicit codecs, corrupt checksums, truncated frames and unsupported dictionaries. Limit decompressed bytes independently of compressed bytes to control expansion. Multi-member behavior and concatenated frames require explicit tests. CSV and JSON record limits apply after decompression and decoding.

`read_text` and `read_blob` return one row per file with filename, content, size and last-modified metadata where available. Text validates its declared encoding. Blob preserves every byte including NUL. Empty files yield empty content, not null. Unavailable metadata yields documented nulls. These functions share globs, access policy and cancellation while enforcing a whole-file allocation limit.

### 17.8 Rejects, diagnostics and acceptance

**Target** structural and conversion failures carry stable error codes, file identity, logical row, physical line when meaningful, field or JSON path and a bounded redacted excerpt. Capture dialect and schema context separately. Reject tables are session scoped, bounded and queryable after execution. Distinguish structural errors from column cast failures and constraint failures. Reject limits bound retained diagnostic rows independently from the number of ignored records. Do not silently treat permission failures, cancellation, out-of-memory or corrupt compression as skippable data errors.

**Proposed** use a shared asynchronous filesystem interface with explicit capabilities for seek, list, conditional write and atomic rename. The final C# interface names remain an API design decision. Codec availability and remote write publication capabilities must be negotiated through that interface. Implement all parsers and writers in managed C# with bounded reusable buffers and no native library dependency.

Each criterion runs against both target frameworks using TUnit through the test MCP server and TUnit assertions only. Fixtures below describe exact file contents using escaped newlines where needed.

**IO-01** Read `a,b\r\n1,"x\r\ny"\r\n2,""\r\n3,\r\n` with header enabled. Expect three rows, embedded CRLF preserved, second text value empty and third text value null. Repeat with every possible two-buffer split and obtain identical rows.

**IO-02** Read `1,"unterminated` with strict CSV. Expect a structural error identifying logical record 1 and field 2. Read `1,x"y` and expect the same error category. No statement insert survives either failure.

**IO-03** Execute `SELECT * FROM read_csv('t.csv', header=true, columns={'id':'INTEGER','v':'VARCHAR'});` over `id,v\n1,""\n2,\n`. Expect `(1,'')` and `(2,NULL)` in that order.

**IO-04** Sample only the initial numeric rows of a column whose later value is `oops`, then request integer inference. Expect the fixed integer schema followed by a conversion error on `oops`. With explicit error skipping, count only valid rows and capture the rejected row once.

**IO-05** Union files with headers `id,a` and `id,b` by name. Expect columns `id,a,b` with missing values null. Disable name union and require the documented positional compatibility behavior without silently renaming columns.

**IO-06** Read JSON Lines `{"id":1}\n{"id":2,"tag":"x"}` with full schema sampling. Expect two rows with tags null and `x`. Read `[{"id":1},{"id":2}]` in array mode and expect the same ids. A nested array property remains one list value.

**IO-07** Round-trip integer `9007199254740993` and exact decimal `1234567890.123456789` through JSON and explicit matching types. Expect exact equality. Feed invalid UTF-8 and expect an encoding failure with no replacement characters.

**IO-08** Export `SELECT 1 AS id, NULL AS v` to CSV with a header and configured null spelling. Import using matching options and schema. Expect one row with integer 1 and SQL null. Export an empty result to JSON array mode and expect `[]` after whitespace normalization.

**IO-09** Cancel during inference, a long quoted field, decompression and remote upload. Expect cancellation, prompt resource disposal, caller streams still open and no published success manifest. A transaction containing COPY FROM retains no rows from the canceled statement.

**IO-10** Read a glob across `year=2025` and `year=2026` directories with partition typing. Filter year 2026 and verify unopened pruned files through an instrumented adapter. Filename values identify the actual source files.

**IO-11** Export a database containing a quoted table name, foreign key dependency, sequence and view. Import into an empty database and compare catalog definitions and ordered query results. A missing data file causes validation failure without a partially restored catalog.

**IO-12** Read a zero-byte file using `read_blob` and expect one row with zero-length content and size zero. Read bytes containing NUL and compare byte-for-byte. An unmatched required glob fails independently of the empty-file behavior.

**IO-13** Corrupt the footer of a compressed fixture and expect a compression error even with CSV error skipping enabled. Decompression beyond the configured budget fails before exceeding that budget.

**IO-14** Simulate a remote object changing its version between inference and execution. Expect consistency failure and no mixed-version result. Simulate upload failure before manifest publication and verify the export is not discoverable as complete.

## Chapter 18 Parquet and Arrow interoperability

### 18.1 Scope and verified starting point

**Baseline** at `4285590` includes portable Parquet stream readers, writers, page decoders and several managed codecs. `src/ReactiveDB/Parquet.Read.cs` exposes `Parquet.ReadAsync(Stream, CancellationToken)` returning dictionaries in row-group order. It requires a readable seekable stream and leaves it open. `src/ReactiveDB/Parquet.Write.cs` writes caller-owned nonseekable streams. `tests/ReactiveDB.Tests/ParquetReadTests.cs`, `tests/ReactiveDB.Tests/ParquetWriteTests.cs` and `tests/ReactiveDB.Tests/ParquetPagesTests.cs` provide framing, roundtrip and independent wire fixtures. These establish a flat-file foundation. They do not establish the complete SQL, nested-data, encryption or Arrow contracts below.

The reader bounds its footer at 64 MiB, compressed chunks at 256 MiB, row groups at 16,777,216 rows and schemas at 65,536 elements. It retains one decoded row group. The writer accepts explicitly declared bool, int, long, float, double, string and byte-array columns, uses optional fields, and treats absent dictionary keys as null. Its default uses uncompressed v1 PLAIN pages and groups of at most 1024 rows. [Pages and groups also end by size](docs/parquet-write.md#page-and-group-sizes), so the reader accepts every written file. Gzip and Snappy output overloads exist. Existing defaults and exact CLR-type validation remain compatibility commitments.

`src/ReactiveDB/Parquet.Read.Integers.cs`, `src/ReactiveDB/Parquet.ReadDate.cs` and `src/ReactiveDB/Parquet.ReadUuid.cs` contain additional logical mappings. `src/ReactiveDB/ParquetPages.cs` handles v1/v2 pages. Codec and encoding evidence lives in `src/ReactiveDB/ParquetCompression.cs`, `src/ReactiveDB/ParquetDeltaBinary.cs`, `src/ReactiveDB/ParquetDeltaBytes.cs`, `src/ReactiveDB/ParquetByteStreamSplit.cs` and corresponding tests. No Arrow implementation is established by this baseline review.

**Target** makes Parquet and Arrow first-class external table, ingestion and export formats while preserving database types and transaction boundaries. All mandatory implementation paths use managed C# compatible with Native AOT on net10.0 and net11.0. Generated metadata readers must avoid dynamic code generation. External format files remain distinct from `.dbrx` database files.

### 18.2 Schema and value mapping

**Target** applies logical annotations before exposing SQL types. Physical storage alone must never imply text, decimal or a time zone. Conflicting logical and legacy converted annotations fail binding with a field path. A missing annotation leaves byte arrays binary. UTF8 decoding is strict. Invalid sequences fail with row-group and field context.

| External representation | Required logical result | Validation |
| --- | --- | --- |
| BOOLEAN | BOOLEAN | Only legal encoded Boolean values |
| INT32 or INT64 with integer annotation | Signed or unsigned integer of declared width | Validate physical compatibility and narrow ranges |
| FLOAT and DOUBLE | Corresponding floating precision | Preserve infinities, signed zero and NaN values |
| BYTE_ARRAY without annotation | BLOB | Preserve every byte including zero |
| STRING annotation | VARCHAR | Strict UTF8 |
| DECIMAL on supported integer or binary storage | DECIMAL with declared precision and scale | Big-endian signed binary coefficient and precision limits |
| DATE on INT32 | DATE | Signed days from epoch with range checking |
| TIME and TIMESTAMP | Unit-preserving temporal value | Respect unit and adjusted-to-UTC metadata |
| UUID on 16-byte fixed storage | UUID | Preserve wire byte order independently of CLR Guid layout |
| LIST, MAP and struct groups | LIST, MAP and STRUCT | Preserve nesting and child nullability |
| Unknown annotation | Explicit unsupported-type error or requested raw physical mode | Never silently relabel |

Decimal scale conversion must be exact unless an explicit cast requests rounding. Binary decimal sign extension must be checked before narrowing. Unsigned values above signed maxima must roundtrip unchanged. Nanosecond timestamps require a representation that preserves nanoseconds beyond CLR tick precision. Local timestamps preserve wall-clock fields without inferring the machine zone. INT96 compatibility requires an explicit documented interpretation, validated Julian-day and nanos-of-day components, and no automatic time-zone assumption.

Nested reconstruction must implement repetition and definition levels for every leaf. Null list, empty list, list containing null, null struct and struct with null children remain distinguishable. Support canonical three-level list layouts and documented legacy layouts using structural rules. Reject ambiguous legacy layouts with a schema path. MAP keys must satisfy the SQL map contract and cannot acquire null values through coercion. Duplicate-key handling must be explicit and consistent with native map construction.

Field identity uses stable field IDs when requested and present. Name matching obeys SQL identifier rules with collision detection before execution. Multi-file scans support positional compatibility and explicit union-by-name. Union-by-name inserts typed nulls for missing fields and computes a lossless common type recursively. Incompatible signedness, decimal overflow or conflicting nested shapes require an explicit cast or fail before rows are returned.

**Target for `Parquet.ReadByFieldIdAsync`.** The alias-to-ID map is snapshotted at the call and each exact alias names its result, including multiple aliases for one ID. Resolution uses the file schema, not the field's current name. A selected whole list retains its normal `ImmutableArray<object?>` value; a selected whole map retains its `SqlMap` value. A selected scalar or struct descendant through a repeated boundary instead returns an `ImmutableArray<object?>` for each repetition, preserving encounter order, nulls, empty sequences and every nested repetition level without flattening. A null ancestor produces null at that position. Map key and map value descendants each return separate arrays in entry order, not maps. Selecting a whole collection and a descendant together preserves both shapes.

The projection reads only leaves needed by the requested fields. In particular, a key-only map projection does not read value leaves and a value-only projection does not read key leaves; selecting a whole collection requires its leaves. An absent ID raises `KeyNotFoundException`; an ID identifying multiple schema fields raises `FormatException`. Cancellation remains observable as `OperationCanceledException`. The readable, seekable stream remains caller-owned, and an empty projection yields one empty dictionary per input row.

### 18.3 File layout, pages and decoding

**Target** validates file magic, footer length, compact metadata, offsets and chunk ranges before allocation. Checked arithmetic applies to offset-plus-length, row counts and buffer sizes. Unknown metadata fields can be skipped using their wire types. Unknown required encodings and codecs fail explicitly. Metadata-controlled paths to external column files require the same path and access policy as direct input.

Read data-page versions 1 and 2, dictionary pages and valid mixtures of dictionary and plain data pages within a chunk. Dictionary scope is one column chunk. Decode PLAIN, RLE/bit-packed hybrid, legacy BIT_PACKED where valid, PLAIN_DICTIONARY, RLE_DICTIONARY, DELTA_BINARY_PACKED, DELTA_LENGTH_BYTE_ARRAY, DELTA_BYTE_ARRAY and BYTE_STREAM_SPLIT for their permitted physical types. Count checks must distinguish rows, level entries and non-null physical values. Reject dictionary indices outside bounds, unterminated runs, invalid bit widths, delta overflow and truncated suffixes. Valid padding must not be mistaken for extra values.

Compression support covers uncompressed, Snappy, Gzip, Brotli, Zstandard and LZ4_RAW using managed implementations. Legacy framed LZ4 requires a separately validated compatibility decoder. Unsupported historical codecs produce a codec-specific diagnostic. Decoder selection follows metadata and never guesses from a payload signature. Page-v2 uncompressed level sections must be separated from compressed value bytes. Page CRC checks use stored page-body bytes before decompression. Decompressed output must exactly satisfy advertised sizes and configured limits.

Decode allocations are bounded by a query memory budget as well as per-object limits. Configurable limits cover nesting depth, metadata bytes, page bytes, chunk bytes, dictionary entries and decompression ratio. Exceeding a resource limit produces a resource-limit error, preserving the distinction from corrupt format data. Cancellation must be observed during large decode loops and codec processing, with temporary owners returned exactly once.

**Bounded managed reads**

Construct `ParquetReadLimits(long maxFileBytes, long maxRows, long maxValues, long maxDecodedBytes)` with four positive 64-bit counts. A nonpositive argument throws `ArgumentOutOfRangeException`. Each enumeration of a readable, seekable caller-owned stream gets fresh counters. The limits object is immutable and reusable. The reader leaves the stream open.

Pass the limits immediately before the cancellation token to `Parquet.ReadAsync(source, limits, cancellationToken)`, `Parquet.ReadByFieldIdAsync(source, projection, limits, cancellationToken)`, `Parquet.QueryParquetAsync(source, sql, limits, cancellationToken)` or `source.QueryParquetAsync(sql, limits, cancellationToken)`. A null limits argument fails synchronously with `ArgumentNullException`.

| Limit | Accounting rule |
| --- | --- |
| `MaxFileBytes` | Check the complete stream length before reading the footer, even for a narrow projection or metadata query. |
| `MaxRows` | Charge all logical rows in each group retained after pruning. Residual filters cannot refund rows. |
| `MaxValues` | Charge the declared physical value count of each selected leaf chunk, including null and repeated level entries. Charge dictionary entries separately. Unread siblings consume no value budget. |
| `MaxDecodedBytes` | Charge each selected page's declared uncompressed payload before expansion. Include level sections and dictionary pages. Exclude page headers. |

An exact fit succeeds. Exceeding a limit throws `InvalidDataException`. A checksum mismatch throws `FormatException` identifying the zero-based page ordinal and byte offset within the chunk. Dictionary pages participate in the numbering. Earlier completed groups may already have yielded rows to a streaming caller.

The counters bound input and decode work. Memory for metadata structures, materialized objects, staging and projector allocations can exceed the decoded payload size. The broader query memory budget and independently configurable per-object controls remain targets.

**Atomic typed table imports**

Use `table.InsertParquetAsync(source, limits, projector, cancellationToken)` for complete records or `table.InsertParquetByFieldIdAsync(source, projection, limits, projector, cancellationToken)` for selected fields. The latter maps output aliases to field IDs and supplies those aliases as dictionary keys. Both accept a `Func<IReadOnlyDictionary<string, object?>, TRow>` projector and return a `ValueTask<long>` carrying the committed version.

Project rows in input order, stage the typed results and dispose the reader before submitting one `Table.InsertAsync` call. A late decode error, exhausted limit, projector exception, duplicate key or cancellation before publication must leave the import unpublished. For durable tables, verify the original rows and version after reopening the database. Projector side effects outside the database cannot be rolled back.

### 18.4 Scans, projection and pushdown

**Target** provides the SQL table function `read_parquet` for paths, lists of paths and authorized glob expansion. Binding inspects schema before execution. A scan exposes optional filename and physical file-row-number virtual columns with collision-safe names. File order is deterministic when requested. Without ordering, relational result order remains unspecified.

Projection reads only required leaves plus leaves needed by filters and nested reconstruction. `count(*)` may use trusted row counts when no predicate or security rule requires payload access. Nested projection retains the declared parent semantics and does not decode unrelated siblings. Remote range requests coalesce nearby reads subject to a bounded overfetch budget. Retries require stable object identity so a scan cannot mix footer and payload from different versions.

Predicate pushdown uses three-valued SQL logic. Row-group statistics, page indexes and Bloom filters may only eliminate data when they prove no row can satisfy the predicate. Unknown statistics retain the group. Truncated string bounds, legacy sort-order ambiguity, NaNs, all-null groups, unsigned comparisons and collation differences require conservative handling. Null-count statistics can prove `IS NULL` impossible only when counts are trustworthy and compatible with the nested field interpretation.

Bloom-filter support must hash the specified physical representation and use the declared algorithm. A negative membership result may skip a group for eligible equality predicates. A positive result still requires evaluation. Conjunction, disjunction, casts and expression rewrites must preserve this guarantee. Diagnostics expose groups considered and skipped, pages skipped, bytes requested, bytes decoded and residual predicates. Disabling all pushdown must produce the same multiset of rows.

### 18.5 Metadata SQL and inspection

**Target** exposes `parquet_metadata`, `parquet_schema`, `parquet_file_metadata` and `parquet_kv_metadata` table functions. Results use stable typed columns. File metadata includes path, format version, creator, row count, row-group count and encryption visibility. Schema inspection includes field path, repetition, field ID, physical type, logical type, precision, scale and fixed width.

Column metadata includes row-group ordinal, leaf ordinal, value count, offsets, compressed and uncompressed sizes, codec, encodings, null count, distinct count when available, raw bounds and decoded bounds when valid. Absent statistics return null, including absent distinct counts. Empty-file schema remains inspectable. Key-value metadata preserves duplicate keys and order through an ordinal column. Arbitrary bytes must not be forced into invalid text.

Metadata inspection must not silently decompress data pages. An optional validation mode performs complete payload validation and reports the first failing file, row group, column and page. Inspection of encrypted metadata exposes only authenticated fields available under the supplied credentials.

### 18.6 Writing and publication

**Target** exports query results using `COPY ... TO ... (FORMAT PARQUET)` and managed stream APIs. Options include codec, compression level where applicable, row-group row and byte targets, page size, dictionary policy, page version, statistics, checksums, field IDs and key-value metadata. Invalid combinations fail before the first output byte. Defaults are documented and stable within a compatibility version.

Writers preserve declared schema for empty results. Required fields reject null before publishing a complete file. Dictionary growth is bounded with deterministic fallback to a supported value encoding. Row groups close at row boundaries. Oversized single values receive a specific limit error. Writers retain bounded metadata, or spill metadata under the same configured temporary-storage policy as queries.

A successful write finishes its footer and reports committed row count. Writing a file path uses a temporary sibling and atomic publication when supported. A failure leaves the previous destination intact. Caller-owned stream cancellation may leave partial bytes and must report that state without closing the stream. Append requires writing a new valid file or dataset part and must never concatenate complete Parquet files. Partitioned output escapes partition values safely, records null partitions explicitly, and avoids path traversal through values.

Encryption uses the standard modular encryption structures, authenticated metadata and page modules, and explicit key metadata. Key providers deliver keys without embedding secrets in SQL text, plans, exceptions or metadata tables. Authentication failure is fatal and never triggers plaintext fallback. Managed cryptographic primitives must satisfy required algorithms in Native AOT. Footer encryption and plaintext-footer modes require separate interoperability fixtures. Unsupported encryption modes fail before returning unauthenticated data.

### 18.7 Arrow schemas and IPC

**Target** supports Arrow IPC file and stream inputs and outputs, plus managed record-batch exchange. Schemas retain field names, nullability, dictionary identifiers, nested child fields and opaque custom metadata. Integer widths, decimals, temporal units, binary versus UTF8, large offsets, fixed-size lists, maps and unions receive explicit mappings. Unrecognized extension types preserve their storage type and metadata through a documented opaque mode or fail strict binding.

IPC handling validates FlatBuffers metadata, message framing, continuation markers, alignment, body lengths, schema consistency, dictionary messages and end-of-stream markers. File readers validate footer block offsets. Stream readers consume sequentially without seeking. Support configured IPC body compression with bounded decompression and explicit codec negotiation. Dictionary replacement and delta messages must obey their format rules, and indices must be valid for the dictionary visible to each batch.

**Implemented scalar IPC mappings**

[Arrow byte views](docs/ArrowByteViews.md) map `BinaryView` to `byte[]` and `Utf8View` to `string`, declared with `ArrowNestedType.BinaryView()` and `ArrowNestedType.Utf8View()`. These layouts support nested values, dictionary values, managed batch slices and flat leased exports. Values up to 12 bytes are inline. Writers use one external payload buffer and readers accept multiple external buffers. The reader limits logical byte-view data to 256 MiB across each record batch.

[Arrow run-end encoding](docs/ArrowRuns.md) uses `ArrowNestedType.RunEndEncoded(value, runEndBitWidth)` with signed 16-, 32- or 64-bit run ends. Consecutive equal values, including nulls, are coalesced into runs.

[Arrow scalar mappings](docs/ArrowScalars.md) include decimal32, decimal64, decimal128 and decimal256 with maximum precision 9, 18, 38 and 76, respectively. `ArrowDecimalValue(BigInteger Coefficient, int Scale)` represents the exact coefficient and signed scale. Declare a decimal field with `ArrowDecimalType(int precision, int scale, int bitWidth = 128)`. Conversion must be exact and does not round. The three interval layouts map to `ArrowYearMonthInterval`, `ArrowDayTimeInterval` and `ArrowMonthDayNanosecondInterval`. A field declared as `typeof(DBNull)` maps to Arrow Null and carries only null values. These scalar mappings apply to supported IPC stream and file reads and writes, including managed batch slices and leased exports. Arrow IPC support remains partial.

[Nested IPC values](docs/ArrowNested.md) cover List, LargeList, ListView, LargeListView, FixedSizeList, Struct and Map in streams and files. Lists and list views materialize as `object?[]`, and structs as `Dictionary<string, object?>`. [Maps](docs/ArrowMaps.md) materialize as `KeyValuePair<object, object?>[]`, preserving entry order and duplicate keys. Keys cannot be null; values can be null. `WriteNestedStreamAsync` and `WriteNestedFileAsync` accept rows and an `IReadOnlyDictionary<string, ArrowNestedType>` schema; compression overloads place `ArrowIpcCompression` before the destination stream. Descriptors are constructed with `Scalar`, `Decimal`, `List`, `LargeList`, `ListView`, `LargeListView`, `FixedSizeList`, `Struct` and `Map`; use `Map(key, value)` for a map and `ListView(element)` or `LargeListView(element)` for a list view. Schemas are limited to 32 levels and 65,536 nodes. Nested dictionaries use `ArrowNestedType.Dictionary(value, id, indexBitWidth)`. `ArrowNestedDictionaryFixtureTests.ReadsIndependentRecursiveDictionaries` and `ArrowNestedDictionaryWriteTests.RoundTripsDictionaryOfListsWithDictionaryChildren` cover independent reads and managed round trips. Input list-view ranges can overlap. Cell accounting charges both physical child values and visible slots, including repeated slots from overlapping ranges.

**IPC compression**

[Arrow IPC compression](docs/ArrowCompression.md) reads Zstandard and LZ4 compressed stream and file buffers automatically, including dictionary batches. `ArrowIpc.WriteZstdStreamAsync`, `WriteZstdFileAsync`, `WriteLz4StreamAsync` and `WriteLz4FileAsync` write compressed IPC using row, decimal schema and `ArrowManagedBatch` overloads. LZ4 reads accept linked and independent frames with optional checksums and content size. External dictionary IDs are unsupported. LZ4 writers use independent 4 MiB blocks, a content checksum and a raw buffer with a `-1` prefix when compression is not beneficial. The same decoded limits apply to both codecs.

**Dictionary IPC writing**

[Arrow dictionary writing](docs/ArrowDictionaryWriting.md) is opt-in through `WriteDictionaryStreamAsync` and `WriteDictionaryFileAsync`. Row overloads take `rows, schema, encoding, destination, token`, with `decimalTypes` before `encoding` for decimal schemas. Managed batch overloads take `batch, encoding, destination, token`. `ArrowDictionaryEncoding(columns, maxEntriesPerColumn, compression)` selects columns and limits each dictionary to 1 through 16777216 entries. Compression can be LZ4 or Zstandard. Writers emit signed 8, 16 or 32-bit indices, null indices and delta additions. Ordinary writers retain plain columns.

**Temporal IPC mapping**

The managed IPC reader maps Arrow date32 and date64 to `DateOnly`; date64 values must represent whole days. It maps time32 and time64 to `TimeOnly`, timestamps with an absent or empty timezone to `DateTime` with `Kind` set to `Unspecified`, timestamps with a nonempty timezone to UTC `DateTimeOffset`, and durations to `TimeSpan`. A nonempty timezone marks an instant; the timezone name and original offset are not preserved in the returned value.

The reader accepts date32 days and date64 milliseconds, time32 seconds or milliseconds, time64 microseconds or nanoseconds, and timestamp and duration seconds, milliseconds, microseconds or nanoseconds. Conversions are checked and exact: a nanosecond value that is not a whole 100 ns CLR tick, an out-of-range value or a date64 value that is not a whole day throws `FormatException`. When unit metadata is omitted, Arrow defaults are date millisecond (1), time millisecond (1), timestamp second (0) and duration millisecond (1).

The writer maps `DateOnly` to date32, `TimeOnly` to nanosecond time64, `DateTime` to microsecond timestamp without a timezone, `DateTimeOffset` to microsecond timestamp with timezone `UTC`, and `TimeSpan` to microsecond duration. `DateTime` must have `Kind` equal to `Unspecified`. Timestamp and duration values must be exactly representable in microseconds; non-exact values and other `DateTime` kinds throw `ArgumentException`. UTC conversion preserves a `DateTimeOffset` instant, not its original offset.

Validity bitmap bits distinguish nulls from default payload values. Boolean payloads are bit-packed independently from validity. Variable-width arrays validate monotonic offsets and terminal bounds where their layout requires it. Sliced arrays respect array offsets in both bitmap and values. Struct parent nulls mask child values. Union and run-end layouts require type-specific validity rules. Empty batches, zero-length buffers and all-null columns remain valid. UTF8 validation occurs before values enter SQL text semantics.

Managed batch import supports borrowed and owned memory through explicit lifetime contracts. Borrowed arrays remain valid until query completion or transfer into owned buffers. Exported batches retain their owners until consumer disposal. Zero-copy requires compatible alignment, endianness, layout, immutability and lifetime. Any required conversion is surfaced in diagnostics. Cancellation and consumer early disposal release every buffer once. Batch size follows both row and byte limits, and backpressure prevents producers from allocating an unbounded queue.

**Bounded reads and atomic table import (PARQUET-14)**

The bounded overloads of `ArrowIpc.ReadBatchesAsync`, `ReadFileBatchesAsync`, `ReadStreamAsync` and `ReadFileAsync` accept `(Stream source, ArrowReadLimits limits, CancellationToken cancellationToken)`. The first pair yields managed batches and the second pair yields rows. A stream must be readable. A file must also support seeking. The caller retains ownership of the source on success, failure, cancellation and early disposal.

Construct immutable limits with `new ArrowReadLimits(long maxBytes, long maxRows, long maxCells, long maxDecodedBytes)` using the optional fourth argument to bound decoded bytes. The fourth argument defaults to `long.MaxValue`. Each supplied argument must be positive or construction throws `ArgumentOutOfRangeException`. Every enumeration starts with fresh counters. An exact fit succeeds. The reader checks declared metadata and body sizes before allocating their buffers. Exceeding a limit throws `InvalidDataException` before any row of the offending batch is yielded.

| Limit | Cumulative accounting |
| --- | --- |
| `MaxBytes` | Streams count consumed IPC bytes including framing, schema, padding, bodies and any end marker. Clean EOF between complete messages after the schema is valid. Files count the entire `source.Length`, including the footer. |
| `MaxRows` | Sum record batch row counts. Dictionary entries are excluded. |
| `MaxCells` | Sum each record batch's row count multiplied by its column count, including null cells, and account for nested child values. For list views, charge physical child values and visible slots, including repeated slots from overlapping ranges. Add all dictionary entries on initial definition, replacement and delta updates. Replacing a dictionary never refunds earlier entries. |
| `MaxDecodedBytes` | Sum decoded buffer bytes in compressed record and dictionary batches, including buffers stored uncompressed with the `-1` prefix. Exclude prefixes and padding. Every compressed batch also has a 256 MiB decoded limit. See [Arrow IPC compression](docs/ArrowCompression.md) for details. |

For example, two three-column flat batches of four rows each and a five-entry dictionary followed by a two-entry delta consume eight rows and 31 cells. These limits bound encoded input and logical work. Heap usage also depends on decoded values, projected rows and transaction staging.

`Table<TKey, TRow>` exposes `InsertArrowStreamAsync(source, limits, projector, cancellationToken)` and `InsertArrowFileAsync(source, limits, projector, cancellationToken)` through `ArrowIngestionExtensions`. Both return `ValueTask<long>` containing the committed table version. The readers and import methods reject null required arguments synchronously with `ArgumentNullException`, including a null table or projector for imports.

The importer invokes `Func<ArrowManagedBatch, int, TRow> projector` in input order with a zero-based row index that restarts in each batch. It checks cancellation before projection and stages the projected rows in batch order for a single `Table.InsertAsync` call. A late framing error, exceeded limit, projection exception, duplicate key or cancellation before publication leaves the table without any rows from that import. Direct readers can already have yielded earlier batches. The transaction covers table publication only, so projectors should avoid external side effects.

**Implemented managed export (PARQUET-12)**

```csharp
public static IAsyncEnumerable<ArrowExportBatch> ExportBatchesAsync(
    ArrowManagedBatch batch,
    int maxRows,
    int maxBytes,
    System.Buffers.MemoryPool<byte> pool,
    CancellationToken cancellationToken);
```

`ArrowIpc.ExportBatchesAsync` encodes the visible rows of a managed batch or slice in source order. Each disposable `ArrowExportBatch` exposes an `int RowCount` and a `ReadOnlyMemory<byte> Memory` containing a complete, independently readable IPC stream with its own schema and end marker. An empty input yields one stream with zero rows. Each stream carries at most `min(maxRows, 4096)` rows. The `maxBytes` limit applies to the entire encoded stream, including framing and padding. Input storage, temporary encoding space and unused capacity in a rented buffer are outside that limit.

The call rejects a null batch or pool with `ArgumentNullException` and a nonpositive limit with `ArgumentOutOfRangeException` before enumeration. If the next individual row and its framing or the empty stream cannot fit within `maxBytes`, enumeration throws `InvalidDataException`. Earlier streams remain complete.

The consumer owns each yielded handle. Calling `Retain()` returns a new `ArrowExportBatch` sharing the same bytes. Dispose each handle when its consumer finishes reading. Disposal is idempotent. Accessing `Memory` or calling `Retain()` on a disposed handle throws `ObjectDisposedException`. A copied memory view does not extend the lease. Only the final release returns the buffer to the caller-supplied pool, exactly once.

The enumerator performs no prefetch. Before producing another stream, `MoveNextAsync` waits for all handles on the previous stream to be disposed. Release those handles before awaiting the next stream on the same consumer path. Cancellation can interrupt this wait. Cancellation and early enumerator disposal leave all previously yielded handles under consumer ownership. This API encodes a snapshot. Borrowed input ownership and zero-copy exchange remain separate target requirements.

### 18.8 C interfaces and reactive integration

**Target** keeps Arrow C Data and C Stream interoperation optional and separate from mandatory pure managed execution. Pointer addresses cannot be serialized into SQL strings or accepted from untrusted files. Native callbacks require an explicit trusted in-process bridge and supported Native AOT callback declarations. The bridge documents ABI, platform and calling convention restrictions.

An acquired array and schema have independent release callbacks. Ownership transfers exactly as specified by the interface. Released callbacks are cleared, batches outlive their originating stream when independently retained, and stream release does not double-release consumer-owned batches. C Stream end-of-stream is indicated by the prescribed released-array state. Callback errors are copied before their storage expires. Cancellation releases pending managed resources without invoking foreign callbacks concurrently unless the provider explicitly permits it.

Arrow batches represent snapshots. Reactive database notifications use ReactiveUI.Primitives and ReactiveUI.Primitives.Async and must not mutate batches already handed to consumers. A continuous export explicitly defines snapshot boundaries and change semantics. Repeated batches alone do not imply inserts or deletes. Ingesting either format into `.dbrx` publishes rows through the normal transaction path, so decoding failure cannot commit a partial atomic import.

### 18.9 Executable acceptance contracts

**Target** acceptance uses TUnit through the mandated test MCP server and TUnit assertions. The SQL below specifies required interfaces. Fixtures must be generated independently and committed with their generating schema and expected logical values. Reference files include empty, nested, encrypted, truncated and multi-row-group cases.

**PARQUET-01** Execute `SELECT count(*) FROM read_parquet('empty.parquet')`. Expect one result containing zero while `parquet_schema('empty.parquet')` still returns every declared field.

**PARQUET-02** Roundtrip a fixture containing unsigned 64-bit maximum, a negative scaled decimal, UUID, binary zero bytes and nanosecond timestamp. Expect exact logical equality and preserved declared precision without intermediate string conversion.

**PARQUET-03** Scan a nested fixture with rows containing null list, empty list and `[NULL, 7]`. Expect three distinguishable values after write and reread. Project one struct child and verify unrelated sibling chunks are not requested.

**PARQUET-04** Execute `SELECT id FROM read_parquet('groups.parquet') WHERE id = 42` with pushdown enabled and disabled. Expect identical rows. A fixture with disjoint exact bounds must show at least one skipped group with enabled pushdown. A fixture with absent bounds must remain readable.

**PARQUET-05** Change one stored page-body byte in a checksum fixture. Expect a checksum failure naming its page before decompression yields rows from that page. Change its advertised decompressed size beyond the budget and expect bounded rejection.

**PARQUET-06** Parameterize independent fixtures across supported codecs, page versions and legal encodings. Expect the same values and null positions. Invalid dictionary index, malformed level stream and delta overflow each fail deterministically without out-of-bounds access.

**PARQUET-07** Execute `SELECT * FROM parquet_kv_metadata('duplicates.parquet') ORDER BY ordinal`. Expect duplicate keys retained. Inspect a missing statistic through `parquet_metadata` and expect SQL NULL.

**PARQUET-08** Cancel a stream export before footer completion. Expect cancellation, an open caller stream and no successful row count. Cancel path export over an existing file and expect its prior bytes to remain unchanged.

**PARQUET-09** Read authenticated encrypted fixtures with valid, missing and incorrect keys. Expect correct rows, a key-required error and an authentication error respectively. Verify captured logs contain no supplied key bytes.

**PARQUET-10** Import an Arrow batch sliced at a nonzero offset with null, false, empty string and nonempty string values. Expect correct bitmap interpretation and offsets. Export and reimport through both IPC file and stream modes and expect schema and values preserved.

**PARQUET-11** Feed two dictionary batches followed by a record batch referencing the updated dictionary. Expect the updated values where permitted by IPC mode. Invalid replacement or out-of-range indices fail with batch context.

**PARQUET-12** Use counting memory owners with managed batch export, early enumeration disposal and cancellation. Expect every owner released exactly once after its final consumer releases it. A deliberately slow consumer must keep queued bytes within the configured budget.

**PARQUET-13** A trusted C Stream fixture yields one batch and end-of-stream. Expect one batch, independent batch lifetime and one release per acquired resource. A provider error must preserve its message after stream disposal.

**PARQUET-14** Publish-trimmed smoke executables on both target frameworks read and write Parquet and Arrow IPC without runtime code generation. Execute malformed-input fixtures under allocation budgets and expect bounded failure with no partial atomic `.dbrx` import.

**PARQUET-15** Write rows with a nullable list of nullable structs whose child has an ID. Project the child by ID and expect null for a null list, an empty array for an empty list, and `[null, 7]` for a list containing a null struct and a struct whose child is 7. Project a child through two repeated boundaries and expect `[[1, null], [], null]` with both levels intact. Selecting the whole list alongside its child returns the whole list and the child array under their respective exact aliases.

**PARQUET-16** Write an ordered map with entries `a → 1` and `b → 2`, with IDs on key and value fields. Key and value projections return `[a, b]` and `[1, 2]`, respectively, as separate arrays in entry order; the whole-map projection returns a `SqlMap`. Verify key-only and value-only reads do not request the opposite leaf, including when that unselected chunk is unreadable. Verify absent and duplicate IDs fail with their specified exceptions, and cancellation propagates during enumeration.

## Chapter 19 Extensions, connectors and application integration

### 19.1 Baseline and compatibility boundary

**Baseline** at `4285590` exposes reflection-free query projection over asynchronous row streams through explicit column delegates in `src/ReactiveDB/SqlExtensions.cs`. Context expressions have coverage in `tests/ReactiveDB.Tests/CatalogFunctionsTests.cs`, including arity failures and null behavior. These extension methods do not establish a binary extension loader, a public SQL function registration contract, or a spatial, search, or external database compatibility layer.

**Target** covers SQL-visible extension capabilities with a pure C# implementation compiled for Native AOT on net10.0 and net11.0. Every capability advertised by an extension must identify its supported statements, functions, types, persistence version and required permissions. An extension name alone never establishes complete compatibility. Feature availability is discoverable before execution.

Extension-owned persistent objects reside in `.dbrx` through versioned engine storage interfaces. They participate in catalog transactions, checkpoints, recovery and backup. Native libraries, runtime assembly compilation, dynamic assembly discovery and executable downloads cannot form a required execution path.

### 19.2 Static registration and activation

**Target** requires a generated registry containing extension descriptors and strongly typed factory delegates. Publishing roots only selected implementations and their serializers. Each descriptor declares a stable identifier, semantic version, engine contract range, dependencies, SQL registrations, configuration keys, resource requirements and capabilities. Dependency ordering is deterministic. Cycles, duplicate identities and conflicting exported signatures fail before activation.

Registration composes services through scoped interfaces. Extensions cannot inherit internal engine implementation classes or inspect mutable storage internals. The engine supplies an allocator with accounting, cancellation, diagnostics, immutable configuration, catalog access and explicitly granted external-resource services. An extension cannot retain a borrowed execution vector beyond its lease.

**Proposed** uses a source-generated application registration manifest. The public C# names and package layout require API review. No reflection fallback may be introduced to accommodate a missing generated descriptor.

#### 19.2.1 SQL installation semantics

**Target** accepts the compatibility statements below when the named capability is present in the published registry.

```sql
INSTALL spatial;
LOAD spatial;
INSTALL AND LOAD spatial;
```

`INSTALL` records availability and validates the descriptor. `LOAD` activates the implementation for the database instance. Repeated identical requests succeed without duplicate functions or background workers. Activation publishes all catalog additions atomically. Initialization failure disposes acquired resources and leaves the previous registry unchanged.

A name absent from the build fails with `ExtensionNotBundled` and reports the required build capability. A URL, file path or repository request that would introduce executable code fails with `DynamicExtensionUnsupported`. An approved data package may supply dictionaries, projection definitions or locale data after integrity checks, subject to separate resource permissions. Data packages cannot register executable delegates.

`FORCE INSTALL` cannot replace running code. Version replacement requires publishing a new application image. Autoactivation is permitted only for registered extensions marked safe for that behavior and granted by host configuration. Binding a query cannot silently expand permissions or access the network.

#### 19.2.2 Lifetime and catalog visibility

Registry metadata is process immutable. Activation state and extension-owned catalogs are database scoped. Session configuration is captured at statement start. Active queries retain an immutable descriptor version until completion. Connection disposal cancels its work and releases session resources without disposing database-scoped services still in use elsewhere.

The extension catalog exposes name, version, bundled status, installed status, loaded status, dependency list, capabilities, contract version and activation error. Secret values and filesystem credentials never appear in this relation. A missing extension required by persisted objects permits catalog inspection and a descriptive dependency error when the objects are bound. Recovery must preserve their bytes and never discard them as unknown data.

### 19.3 Trust and resource governance

**Target** treats compiled extensions as trusted application code. Static registration provides identity and deployment control, with no claim of an in-process security sandbox. Host policy grants filesystem roots, endpoint patterns, secret references, maximum concurrency, memory limits and write authority. SQL settings may narrow those grants. They cannot widen host policy.

Every external request passes through policy-aware services. Normalize paths before checking roots, resolve symbolic links according to host policy and recheck redirected URLs. Reject unauthorized redirects and cross-host credential forwarding. Secrets are resolved at execution, redacted in errors and traces, and excluded from serialized plans. Catalog privileges and endpoint authorization are independent checks.

Callbacks must honor cancellation at bounded work intervals. Memory reservations include indexes, decoded batches, remote buffers and aggregate states. Budget exhaustion produces a resource error and releases resources. A connector timeout distinguishes cancellation, remote timeout and retry exhaustion. Retry only operations whose idempotency is established. Extension exceptions retain a stable SQL diagnostic code, extension identity and execution phase, with sensitive payloads removed.

### 19.4 User-defined function contracts

**Target** supports application-registered scalar, aggregate and table functions through AOT-rooted delegates. SQL binding resolves exact signatures before execution. Descriptors declare argument names, positional and named argument rules, defaults, variadic constraints, logical types, return types, null handling, volatility, exception policy and side effects.

Overload resolution follows built-in implicit conversion costs. Equal-cost ambiguity fails at binding. Unknown names, invalid arity and incompatible argument types fail before reading input. Parameter-dependent return schemas must be fixed during binding. Runtime rows cannot change their schema.

#### 19.4.1 Scalar execution

Scalar callbacks receive vectors with validity masks and selection information. Strict functions propagate null without invoking the callback for null rows. Special-null functions receive nulls explicitly. A row exception terminates the statement unless a separately declared tolerant function returns null and records the prescribed diagnostic. Cancellation and resource failures remain fatal even for tolerant functions.

Immutable functions may be folded for constant inputs. Stable functions are evaluated within statement context. Volatile functions retain per-row evaluation semantics and cannot be duplicated, eliminated or reordered across observable effects. Function metadata governs optimizer behavior and must be tested with invocation counters.

Text is valid Unicode under the engine string contract. Binary values preserve arbitrary bytes. Decimal precision, timestamp units and nested validity are explicit. Returning a value outside the declared logical type produces `ExtensionResultTypeMismatch`, including the function and output position.

#### 19.4.2 Aggregate state

Aggregate factories create independent states per group and partition. The lifecycle supports initialize, update, combine, finalize and dispose. Distinct filtering and ordered-input semantics are handled according to the aggregate descriptor. Empty input and all-null input have declared results. Finalization cannot transfer ownership of temporary pooled memory to a result.

Parallel combine requires associativity under the documented numeric contract. Order-sensitive aggregates require explicit ordering or deterministic partition ordering. Spillable states implement a bounded, versioned serializer without object graph reflection. Nonspillable states fail with a resource diagnostic when their budget is exhausted. Failed update or combine disposes every created state exactly once. Persisted aggregate state requires an explicit compatibility contract separate from transient spill state.

#### 19.4.3 Table functions

Table-function binding validates options and produces a stable schema, estimated cardinality and pushdown capabilities. Initialization creates global state and optional partition-local states. Scan returns bounded batches, an end marker or an asynchronous wait. An empty batch alone does not mean completion. The engine prevents concurrent calls on a local state unless the descriptor permits them.

Projection pushdown identifies required logical columns including filter-only columns. Filter pushdown distinguishes fully enforced predicates from advisory predicates requiring a residual engine filter. Limit pushdown is legal only when it preserves results with ordering and residual filters. Bind and planning callbacks cannot perform unapproved writes. Disposal covers partial enumeration, initialization failure and cancellation while awaiting remote data.

### 19.5 External databases and language integration

**Target** provides connector contracts for attached relational catalogs, remote table scans and explicit export operations. Initial required database families include PostgreSQL, MySQL and SQLite-compatible sources. Each connector publishes a matrix of supported authentication, wire protocol, schema types, reads, writes, transactions and cancellation. Native-backed providers do not satisfy the pure C# deployment requirement.

Attached objects use catalog, schema and table qualification. Capture remote schema identity during binding and detect incompatible schema changes before decoding rows. Map unsigned integers, decimal bounds, binary/text distinction, timestamp zones, invalid dates and remote nulls explicitly. An unmappable type fails or requires an explicit conversion option. Silent narrowing is prohibited.

Push down parameterized expressions through a remote dialect emitter. SQL identifiers and values are encoded separately. Unsupported operators remain local. Preserve collation and null-order semantics when deciding whether remote filtering or sorting is equivalent. Explain output identifies the pushed fragment with parameter values redacted.

A local snapshot cannot promise a distributed snapshot. A connector must state whether repeated scans share a remote transaction and what isolation is available. Local rollback cannot undo an already committed remote side effect. Multi-resource atomic writes require an explicit coordinator protocol and recovery contract. Without one, a statement requesting atomic cross-catalog writes fails before its first write.

**Target** language integrations consume typed batches through explicit serialization or generated bindings. An in-process Python, R or JVM runtime is outside the pure C# engine deployment contract. Optional external workers may expose equivalent UDF behavior through a versioned, authenticated protocol with cancellation and bounded queues. Worker execution is separately permissioned and never implicitly started by parsing SQL.

**Proposed** uses a columnar interprocess protocol for external workers. Worker crash aborts the statement, releases buffers and reports a language execution error. Retrying effectful functions requires application consent. Stored SQL references function signatures and deployment identities, never executable language source requiring runtime compilation inside the engine.

#### 19.5.1 Managed SQLite snapshot migration

**Target** extends the managed SQLite format 3 snapshot reader to `WITHOUT ROWID` tables. `SqliteSnapshot.ReadWithoutRowIdAsync` returns `IAsyncEnumerable<IReadOnlyList<object?>>`, with each record's values in SQLite's physical primary-key-first order. This order need not match the declared column order; the caller must interpret the approved source schema and map each position explicitly. Values retain the reader's physical storage-class representations: `null`, `long`, `double`, `string` and `byte[]`. No synthetic rowid is supplied.

Traverse the index B-tree in key order, emitting records from both interior and leaf cells exactly once, and reconstruct payloads spanning overflow pages. Apply the existing snapshot reader's bounds: at most one million visited pages, 64 tree levels, 32767 values and 64 MiB per record. Reject invalid page references, truncated or malformed cells and records, overflow cycles, and duplicate page ownership rather than returning partial data as a successful enumeration. These checks are not a complete integrity check.

The caller supplies an immutable snapshot and is responsible for obtaining a consistent capture and mapping destination schema semantics. Raw reads preserve physical records and leave defaults and conversions to their consumers. The reader does not coordinate live writers, recover rollback journals or access virtual-table storage. Unsupported layouts fail explicitly. Standalone snapshot opening retains its existing safeguards against WAL and journal sidecars. Immutable WAL pairs use `OpenWalAsync` as described below.

`SqliteMigration.ImportWithoutRowIdAsync` mirrors `ImportAsync` for both `Database` and `DatabaseFile`, except that its converter receives the physical value list. It uses the same options, validation, batching, cancellation, results, ownership and publication semantics. Atomic failure publishes nothing; non-atomic failure can leave earlier batches committed. The caller defines the destination schema and constructs independent immutable typed rows and keys; schema objects and constraints are not automatically translated.

Acceptance requires a multi-level `WITHOUT ROWID` fixture containing records in interior and leaf pages, composite primary keys, nulls and overflow payloads. Enumeration must return every expected record once in physical key order and preserve its physical value order. Migration must verify explicit mapping, column and row count validation, atomic rollback and non-atomic partial publication. Corrupt page, cell and overflow references, cycles, truncation and limit violations must fail, and cancellation must honor the same publication boundaries as `ImportAsync`.

#### 19.5.2 Immutable SQLite WAL snapshots

Use `SqliteSnapshot.OpenWalAsync(Stream database, Stream wal, bool leaveOpen, CancellationToken cancellationToken)` and `SqliteSnapshot.OpenWalAsync(string path, CancellationToken cancellationToken)`. The path overload requires the adjacent `-wal` file and rejects an adjacent `-journal`. Both database header read and write versions must be 2. An empty WAL is accepted. An invalid WAL header is rejected.

The reader applies valid frames through the last valid commit to form one immutable snapshot. A frame with an invalid checksum or salt ends the valid prefix. Partial and uncommitted tails are ignored. Existing rowid and WITHOUT ROWID reads and migration operations use that snapshot with their existing validation, conversion and publication contracts. Stream ownership follows `leaveOpen` for both supplied streams.

The caller must capture a consistent database and WAL pair and keep both immutable for the lifetime of the snapshot. The API provides no live file locking guarantee. A consistent copy or an equivalent externally coordinated capture is required.

Conformance covers an empty WAL, committed page updates, multiple commits, an invalid header, invalid frame checksums and salts, partial frames and uncommitted tails. Tests verify the last valid commit boundary for rowid and WITHOUT ROWID reads and migration, path sidecar requirements, stream ownership and cancellation. Existing standalone safeguards remain covered.

**Physical index lookup.** [SQLite index seeks](docs/SqliteIndexSeeks.md) expose `SqliteSnapshot.SeekIndexAsync` and `ReadIndexRangeAsync` for explicit column and supported expression indexes. Preserve direct-column identity and inherited ordering through redundant grouping. Resolve explicit grouped column collations from inside out. Numeric and null constants consume declared key positions. Bind computed keys once with the bounded generated-expression parser, defaulting to binary collation unless explicitly overridden. Copy the caller's leading key components before deferred execution. Resolve inherited and explicit collations and schema-dependent sort directions. Binary search each page on the initial descent, retaining equal interior separators for in-order emission. Stream physical records until the first key beyond the inclusive upper prefix. Treat an empty range endpoint as unbounded. Reject ambiguous definitions, invalid bounds and unsupported ordering before returning records. Partial indexes expose only materialized entries.

**Snapshot scalar functions.** Use `SqliteSnapshot.RegisterFunction` to bind deterministic application callbacks to schema expressions by ASCII-folded name and argument count. Resolve exact registrations before variable signatures and built-ins. Keep argument storage local to each invocation, isolate mutable blobs, propagate cancellation and reject non-SQLite return types. Bind one immutable set per cursor and per catalog migration. Share compiled virtual column readers across both migration passes. Materialize results without copying executable definitions. See [function registration](docs/SqliteIndexSeeks.md#registering-a-deterministic-scalar-function).

**Snapshot collations.** Bind text comparisons registered with `SqliteSnapshot.RegisterCollation` by ASCII-folded name. Use the same immutable registration set for both trees in each enumeration. Permit a built-in override when explicitly registered. Reject duplicate names and fail before traversal when any declared key requires a missing comparison. Preserve storage-class ordering for non-text keys. See [collation registration](docs/SqliteIndexSeeks.md#registering-a-text-collation).

**Named secondary lookups.** Bind the index and table once per enumeration for `SeekNamedIndexAsync` and `ReadNamedIndexRangeAsync`. For each qualifying physical entry seek the table by its signed rowid or composite primary key. Map primary components by column identity and effective collation, appending missing components in primary order. Require the expected locator width and an exact target row. Recompute indexed expressions from the source row without applying an extra column affinity. Compare the computed values and projected fields against the secondary key under the index collations before yielding each independent named record. Reject malformed and dangling locators. Stream duplicate keys in index order and preserve partial index membership.

**SQLite telemetry masks.** Bind unary complement and the four binary bitwise operators in generated columns and computed index terms. Keep concatenation, multiplication and addition above the shared left-associative bitwise level. Count each operator against the expression budget. Recognize adjacent shift tokens only and allow single separators between digits in schema literals. Interpret hexadecimal integers as signed two’s-complement words and reject magnitudes beyond 64 bits. Decode X'...' binary literals once during binding, reject odd or nonhexadecimal digit sequences and isolate mutable buffers between row evaluations. Do not parse stored text as a hexadecimal literal. For non-null operands, saturate real-to-integer conversion and consume only a signed decimal prefix of text or binary input. Reverse negative shift distances without negating the signed minimum. Saturate distances at the word width before shifting. Logical projection, named lookup verification and migrated virtual values must agree.

**Primary storage lookup.** For SQLite WITHOUT ROWID snapshots, expose `SeekWithoutRowIdAsync` and `ReadWithoutRowIdRangeAsync` by table name. Bind the primary key to the table root and retain effective direction and collation after constraint deduplication. Apply the same prefix and range semantics as secondary index seeks. Return each physical record once with primary fields first and stored payload following. Reject rowid tables and unsupported orderings before reading data pages. For `SeekNamedWithoutRowIdAsync` and `ReadNamedWithoutRowIdRangeAsync`, reuse the parsed table definition to bind generated fields once per enumeration. Only after checking the upper bound, project the selected physical record into a fresh declaration-ordered mapping. Match named scan semantics for literal defaults, REAL affinity and stored or virtual generated columns.

#### 19.5.3 Caller-owned SQLite logical reads

`SqliteSnapshot.DescribeTableAsync(string tableName, CancellationToken cancellationToken)` returns `SqliteTableInfo` with `Name`, `WithoutRowId`, `Strict`, and `Columns`. Each `SqliteColumnInfo` exposes `Name`, `DeclaredType`, `Affinity`, `Ordinal`, `StorageOrdinal`, `PrimaryKeyOrdinal`, `IsRowIdAlias`, `IsNotNull`, and `DefaultSql`. The ordinals describe logical declaration order, physical storage order and primary-key position.

`ReadNamedRowsAsync(string tableName, CancellationToken cancellationToken)` and `QuerySqliteAsync(string sql, CancellationToken cancellationToken)` return `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>`. Named reads restore INTEGER PRIMARY KEY rowid aliases, map primary-key-first WITHOUT ROWID storage into logical declaration order, fill missing trailing fields with supported literal defaults or null when no default exists, and expose integer storage in REAL-affinity columns as `double`. Named reads support stored generated values and a bounded subset of virtual expressions. General expression evaluation remains open. Schema interpretation never executes stored SQL. Raw readers continue to expose physical storage order.

`SqliteMigration.ImportNamedAsync` streams logical rows into a typed table. `SqliteMigration.ImportQueryAsync` applies the supplied snapshot query before converting each result. Both accept an explicit converter over `IReadOnlyDictionary<string, object?>` for in-memory and durable destinations. Validate `ExpectedColumns` against each logical or projected record and `ExpectedRows` against the total result count. A width mismatch raises `FormatException`. A row-count mismatch raises `InvalidDataException`. Atomic publication rolls back all staged batches on failure. In non-atomic mode earlier committed batches remain visible.

`SqliteMigration.ImportTablesAsync` profiles selected snapshot tables and imports them into a SQL catalog together. It preserves compatible inert literal defaults and supported explicit simple secondary indexes, including unique indexes over direct columns with binary collation. Grouped direct column terms retain the outermost explicit collation. The default policy skips unsupported defaults and index definitions, including computed terms and unsupported filters. Bind terms to source columns using SQLite identifier comparison. Translate partial indexes guarded only by positive non-null tests on their key columns to ordinary indexes, including grouped conjunctions and disjunctions of these tests. Retain a single `IS NULL` or `IS NOT NULL` test on a non-key column as a partial index. Retain a single equality with a signed decimal integer constant only when the source column has INTEGER affinity and profiling yields a `BIGINT` destination. Native index definitions accept a single column null test or an equality on an `INTEGER` or `BIGINT` column with a signed decimal constant in its storage range. Both index types omit incomplete tuples on build, mutation and recovery. Preserve retained predicates in catalog metadata, export and recovery, and permit an index lookup only when recognized query conjuncts establish membership. `SqliteMigration.InspectIndexesAsync` reports selected explicit definitions in catalog order without profiling rows, so it cannot establish the final target type. `SqliteIndexImportMode.RequireAll` rejects unsupported definitions before row profiling and fails incompatible profiled equality guards before publication; `Supported` skips them. Automatic constraint indexes are outside this policy. Build supported indexes on detached tables before restoring foreign keys and publishing the transaction. The importer preserves binary UNIQUE keys and immediate foreign keys between selected tables under the documented restrictions. It validates supported column and table CHECK predicates before atomic publication and enforces them on later writes. Unsupported predicates are omitted in full. Triggers require separate setup. See [SQLite catalog migration](docs/SqliteCatalogMigration.md) for the import contract and limits.

Use `SELECT * FROM sqlite_scan('input', 'readings')` with the snapshot query API. The literal `'input'` binds the supplied snapshot. Paths, URLs and mixed-table queries fail. The caller owns the snapshot throughout enumeration, including early disposal and cancellation. Both standalone and immutable WAL snapshots support these logical reads. General database SQL connectors remain unavailable.

Conformance covers table and column metadata, rowid aliases, logical ordering for composite WITHOUT ROWID keys, supported literal defaults for historical short records, REAL-affinity values, generated-column rejection, unsupported expression defaults, path rejection, mixed-table rejection, cancellation and caller ownership.

#### 19.5.4 SQLite physical seeks and live metadata

[SQLite access](docs/SqliteAccess.md) supports point and inclusive interval reads by signed rowid on a stable image, including the committed WAL overlay. A point miss returns null. Reversed bounds fail before enumeration. Traverse only intersecting table subtrees, compare signed keys without subtracting endpoints and skip payload decoding outside the interval. Return physical records in increasing order. The caller must distinguish a stored null integer primary key alias from the logical rowid.

Named secondary index scans resolve a unique catalog index, including automatic entries without SQL, then visit both interior and leaf records in storage order. Preserve expression values, auxiliary columns and row locators. Do not execute the source definition. Live discovery binds literal object and schema names for index, index-column and foreign-key metadata. Verify ordered output, identifier punctuation, cancellation, invalid storage, concurrent readers and equivalence to full table scans.

### 19.6 Spatial and geospatial capability

**Target** includes geometry construction, parsing, serialization, measurements, predicates, coordinate transformation and spatial joins. Implement managed algorithms and versioned coordinate-reference data. Required representations include WKT, WKB and GeoJSON with explicit handling of empty geometries, collections, dimensionality and coordinate reference metadata.

Supported geometry kinds include point, linestring, polygon, multi-geometry and geometry collection. Preserve ring structure and hole membership. Validate finite coordinates and structural requirements independently from topological validity. Parsing reports malformed byte order, truncated counts and invalid nesting without unbounded allocation. Geometry equality and topological equality remain distinct operations.

Planar calculations use declared coordinate units. Geodesic calculations explicitly use longitude, latitude and a declared ellipsoid. Coordinate transformation declares source and target systems and axis order. Missing grids produce a dependency error unless the caller requests a documented approximation. Never silently substitute a different datum transformation.

Linear referencing uses the total XY length of a line, with fractions from `0` at its start to `1` at its end. `ST_LineInterpolatePoint` returns the point at a fraction, and `ST_LineSubstring` returns the portion between two fractions. Interpolated coordinates preserve and interpolate Z and M ordinates when present. Equal substring fractions return a point. Fractions outside `[0, 1]` and substring ranges whose start exceeds their end are rejected.

`ST_LineLocatePoint` returns the fraction at the closest location on the line to a point, choosing the first location when distances tie. For an empty line, interpolation and substring return empty geometries of the appropriate type, while locate returns `NULL`. For `LINESTRING (0 0, 10 0)`, interpolation at `0.5` yields `POINT (5 0)`, substring from `0.2` to `0.8` yields `LINESTRING (2 0, 8 0)`, and locating `POINT (7 3)` yields `0.7`. See [geometry storage](docs/GeometryStorage.md).

Spatial predicates define boundary behavior. `ST_Contains` excludes a point lying solely on a polygon boundary, while `ST_Intersects` includes it. Spatial join pruning uses bounding boxes followed by exact predicates. An R-tree may accelerate selective predicates, with transactional maintenance and equivalent results under sequential scans. Invalid geometry handling is specified per operation and cannot silently repair input.

```sql
LOAD spatial;
SELECT ST_AsText(ST_Point(1, 2));
SELECT ST_Intersects(ST_GeomFromText('POINT (1 2)'),
                     ST_GeomFromText('POINT (1 2)'));
```

Expected results are canonical `POINT (1 2)` and `true`. Round trips preserve coordinates and dimensionality within the selected serialization precision. Export to external geospatial formats requires a format-specific capability and supported-driver catalog.

### 19.7 Full-text search

**Target** supports tokenized inverted indexes, configurable analyzers, stopword sets, stemming, accent normalization and ranked matching. Persist analyzer identity and version with the index. Document frequency, document length and corpus statistics are snapshot consistent. Ranking uses documented BM25 parameters and stable tie ordering when explicitly requested.

Index creation validates a unique document key and captures selected text columns. Null text contributes no tokens. Repeated tokens affect term frequency. Token boundaries, Unicode normalization, casing and stemming order are deterministic. Search query syntax distinguishes literals, phrases and boolean operators. Invalid syntax fails without interpreting arbitrary SQL.

The initial compatibility surface includes index creation and removal plus an index-scoped `match_bm25` function. An index built from a snapshot declares whether subsequent inserts are automatically maintained. A snapshot-only index must expose staleness and support rebuild. It cannot present stale matches as transactionally current.

```sql
CREATE TABLE articles(id INTEGER, body VARCHAR);
INSERT INTO articles VALUES (1, 'red fox'), (2, 'blue whale');
PRAGMA create_fts_index('articles', 'id', 'body');
SELECT id FROM articles
WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL;
```

The result contains only `1` with the default analyzer. Index namespace generation must escape unusual table names without creating injectable SQL. Index removal releases persisted postings transactionally.

### 19.8 Vector similarity and approximate indexes

**Target** provides fixed-dimension vector validation, exact distance evaluation and approximate nearest-neighbor indexes. Required metrics include Euclidean distance, cosine distance and inner-product ordering. Each metric declares whether lower or higher values are better. Dimension mismatch and nonfinite components fail with descriptive diagnostics. Zero-length norms have an explicit cosine policy and cannot produce platform-dependent rankings.

Approximate indexes expose construction and search parameters, memory estimates, supported filters and persistence status. Hierarchical navigable small-world graphs are a candidate implementation. Approximate ordering cannot replace exact ordered scans unless the query opts into approximate semantics. Returned rows identify exact distances recomputed from stored vectors. Filtered search must define whether candidate filtering can return fewer than the requested count.

Index build captures a consistent source snapshot. Inserts, deletes and updates either maintain the index transactionally or mark it unusable until rebuild. Checkpoint and recovery preserve graph version and metric metadata. An unsupported graph version reports an index dependency error and permits explicit rebuild from base vectors.

**Proposed** adopts deterministic graph construction when a seed is supplied. Acceptance measures recall against exact scans across dimensions, skew, duplicates and filtered workloads. A single universal recall percentage is insufficient without the fixture, metric, search parameters and corpus size.

### 19.9 Locale and internationalization

**Target** provides locale-sensitive collations, sort keys, timezone conversion and calendar extraction through managed implementations and versioned Unicode, collation and timezone data. The compatibility capability named `icu` describes SQL behavior and does not authorize a native runtime dependency.

Collation identity includes locale, strength, normalization, case behavior and data version. Indexes persist this identity. Data upgrades invalidate affected ordering indexes until rebuilt. Equality, grouping, joins and ordering must agree when using the same collation. Binary string equality retains its separate semantics.

Timezone rules are captured for each statement. Ambiguous local timestamps require an explicit disambiguation policy. Invalid local times require an explicit gap policy. Calendar conversion preserves the underlying instant and rejects unsupported calendars. Sort keys are opaque binary values tied to their collation version and are not portable across data upgrades.

```sql
LOAD icu;
SELECT 'a' COLLATE nocase = 'A' COLLATE nocase;
```

The result is `true`. Locale-specific tests use pinned data versions and include composed and decomposed accents, Turkish casing and strings that compare equal at primary strength while differing at tertiary strength.

### 19.10 Format adapters and lakehouse catalogs

**Avro object containers.** Read and write uncompressed, raw DEFLATE, Snappy and Zstandard blocks. Resolve the codec from the container metadata. Treat absent codec metadata as uncompressed data and reject unknown codec names. Encode Snappy as a raw block followed by the big-endian IEEE CRC32 of its uncompressed data. Validate the checksum before exposing any records. Bound encoded and decoded block sizes and the Zstandard decoder window to 64 MiB each. Respect cancellation, leave caller streams open and allow each Iceberg manifest and manifest list to choose its own codec. See [Avro interchange](docs/AvroInterchange.md).

**Target** separates extension registration from individual format execution. An adapter declares reader and writer support, compression, schema evolution, partition discovery, streaming limits and external dependencies. Spreadsheet, Avro, ORC and geospatial adapters must each publish their own capability matrix. Unsupported workbook formulas, encrypted containers, schema unions or codec variants fail explicitly.

Lakehouse capabilities include Iceberg-compatible metadata and manifests, Delta-compatible transaction logs and managed catalog-based table metadata. Each implementation declares supported protocol versions, table features, delete semantics, partition transforms, schema changes and read/write operations. Metadata parsing alone cannot advertise complete table support.

A table scan pins a committed snapshot or log version before reading data files. It applies partition pruning, manifest statistics and row-level delete information under the same snapshot. Renamed columns bind through stable field identities where the table format requires them. Physical column position cannot substitute for logical identity. Missing files produce corruption or external consistency errors with snapshot context.

The [Delta reader](docs/DeltaLakePartitions.md) supports legacy reader version 1 and reader version 3 with an empty reader feature set or `timestampNtz`. Validate protocol compatibility at every committed version after collecting both protocol and metadata actions. For unzoned timestamp partitions require reader 3, writer 7 and `timestampNtz` in both feature sets. Parse up to six fractional digits and preserve local wall time as `DateTimeKind.Unspecified`. Map each decoded binary partition character through U+00FF to one byte and isolate mutable buffers between consumers. Precision 29 through 38 uses `ExactDecimal` at the declared scale. Smaller precisions retain `decimal`. Reject excess nonzero digits without rounding. Replay binds the `partitionValues` of each active add action to the final `schemaString` and `partitionColumns`. Partition column names resolve to supported scalar types in the schema. Values are converted from the log representation to those types with culture-independent parsing. Missing, malformed or unsupported metadata and values raise an error. A JSON null or empty string partition value is interpreted as null.

The add action's partition values are authoritative. Directory names and `key=value` path segments do not define or override them. `GetPartitionValues(path)` exposes the typed values for an active file in the pinned snapshot. Removes discard the corresponding active file and its partition values, and a subsequent add of the same path supplies its new values. An unpartitioned table has an empty partition map.

`ReadPartitionsAsync(resolver, predicate, token)` evaluates the predicate against each active file's typed partition values before opening that data file. Only selected files reach the resolver. `ReadAsync` reads all active files and returns rows with their typed partition columns restored from the log metadata. Partition pruning and an unfiltered read must observe the same snapshot and values. Cancellation propagates through replay and reads. Resolver streams are disposed. Deletion vectors, column mapping, other reader features and Delta writes remain outside this reader.

Time travel accepts explicit snapshot or version identifiers and supported timestamp resolution rules. Retention expiration yields a missing-snapshot diagnostic. Concurrent commits use the catalog conflict mechanism and validate the assumptions behind a write before publishing metadata. Staged data files remain invisible until commit. Cleanup only removes files owned by the failed operation and respects object-store retention policy.

**Iceberg v1/v2 snapshot selection.** `IcebergTable.ReadReferenceAsync(Stream, string, CancellationToken)` resolves named branches and tags using ordinal name comparison. When no explicit `main` reference exists, `main` resolves to the current snapshot. `IcebergTable.ReadSnapshotAtAsync(Stream, DateTimeOffset, CancellationToken)` selects the last retained log entry at or before the requested instant. Log order resolves timestamp ties. This preserves rollback history. It returns `null` when no retained log entry qualifies. Descriptor-only scans reject delete manifests before exposing files. Row scans must plan all live v2 position deletes before opening data. Match the partition specification, partition values, ordinal data path and zero-based physical position. A position delete applies when its data sequence is at least the data file sequence. Ignore removed entries and retain the highest applicable sequence for duplicate positions.

The equality-delete-enabled `ReadAsync` overload accepts a per-file field ID resolver, `Func<string, int, IReadOnlyList<string>?>`, as its last parameter before `cancellationToken`. It resolves a file path and Iceberg field ID to the physical column path for that file, including nested struct paths. A null mapping represents an absent projected column in a data file and supplies null for that key; every equality-delete key must resolve in the delete file. A null struct propagates null to its nested key. Compare all fields of a composite key, treating null as equal to null, promoting `int` to `long` when needed and comparing binary values structurally. Float and double equality keys are unsupported and must be rejected.

Logical delete keys must remain stable across supported physical representations. Decimal keys represented by `decimal`, `ExactDecimal`, `AvroDecimal` or `OrcDecimal` retain up to 38 digits without conversion through a narrower type. Numerically equivalent values with different scales compare equal. Values outside the supported precision or scale limits must be rejected rather than rounded or truncated.

Timestamp keys preserve nanosecond precision and distinguish UTC `DateTime` values from unspecified `DateTime` values. Normalize `DateTimeOffset` values to UTC and support `NanosecondTimestamp` values. Support `OrcTimestamp` values only when they represent an instant or are naive timestamps written with a UTC, `Etc/UTC` or GMT writer timezone. Reject local or unknown timezone values and ambiguous `AvroNanoseconds` values rather than guessing their interpretation.

An equality delete applies only to data files with a strictly older data sequence. An unpartitioned equality delete applies globally; otherwise, the partition specification and partition values must match. Plan all live equality deletes before exposing rows, supporting up to 256 equality field IDs and 1,000,000 equality-delete rows in total. Reject input exceeding these limits. The existing `ReadAsync` overload continues to reject equality deletes before exposing rows.

Transaction logs must reject unsupported mandatory reader or writer features. Iceberg position and equality deletes, Delta deletion vectors and column mapping are individually gated capabilities. Write support requires conflict, cancellation, crash and orphan-file tests. Remote garbage collection is a privileged explicit operation.

**Proposed** introduces managed lakehouse metadata in `.dbrx` with external columnar files. Its commit coordinator, storage ownership and interoperability format require a separate reviewed protocol before write compatibility can be claimed.

### 19.11 Advanced capability families

**Target** provides explicit extension contracts for graph queries, compressed bitmap sets, probabilistic sketches, scientific formats and application-specific types. Custom types declare comparison, hashing, casts, serialization and catalog identity. Hash and equality agree across scalar evaluation, grouping, joins and indexes. Unknown custom types remain inspectable as catalog metadata and cannot be decoded with an unrelated serializer.

Sketches declare error bounds, merge compatibility, hash seed and persistence version. Combining incompatible sketches fails. Graph extensions declare directedness, duplicate-edge semantics, path uniqueness, cycle behavior and resource limits. Recursive exploration must honor cancellation and bounded intermediate storage.

Capability discovery exposes experimental status independently of loaded status. Production callers may disable experimental features at host startup. A disabled feature fails during binding with its capability name and required deployment change.

### 19.12 Acceptance criteria

**Target** requires TUnit verification through the configured test MCP server and TUnit assertions. The examples above are executable target SQL, with fixture setup specified in each case. Published Native AOT integration tests run on both target frameworks and supported architectures.

- **EXT-01** execute `INSTALL spatial` twice and `LOAD spatial` twice in a build containing that descriptor. Expect one installation record, one activation and no duplicated function signatures.
- **EXT-02** execute `LOAD missing_extension` and `LOAD 'remote/plugin.dll'`. Expect `ExtensionNotBundled` and `DynamicExtensionUnsupported` respectively, with no network request or catalog mutation.
- **EXT-03** inject failure into the second registration of an activation containing three functions. Expect none of its functions visible and every acquired resource disposed once.
- **EXT-04** register a strict immutable scalar fixture named `double_it`. Execute `SELECT double_it(4), double_it(NULL)`. Expect `8` and null, with no callback for the null argument. An invocation-count fixture verifies volatile calls are preserved.
- **EXT-05** register a nullable sum aggregate fixture. Compare grouped results with one partition, several partitions and forced spilling. Expect identical declared results, including its empty-input result, and no live state after cancellation.
- **EXT-06** scan a table-function fixture with projection and a partially supported filter. Compare with all pushdowns disabled. Expect identical rows and engine enforcement of the residual predicate. Cancel during an asynchronous wait and verify disposal.
- **EXT-07** attach a remote fixture with a denied endpoint and then an allowed endpoint redirecting to the denied endpoint. Expect authorization failure before either unauthorized connection and no credential forwarding.
- **EXT-08** run the spatial point examples and polygon-boundary fixtures. Expect canonical point text, true intersection, false boundary containment and matching indexed versus sequential results.
- **EXT-09** run the articles fixture. Expect document `1` only. Rebuild after changing its text to `green hare` and expect no result for `fox`. Verify analyzer version survives checkpoint and reopen.
- **EXT-10** compare approximate nearest-neighbor results with an exact baseline fixture using its declared recall threshold. Reject dimension mismatch, verify duplicate-vector tie behavior and reopen the persisted index before repeating the measurement.
- **EXT-11** run locale fixtures against pinned data versions. Expect the documented collation equality and consistent grouping. Change the collation data version and expect dependent indexes to require rebuild.
- **EXT-12** scan lakehouse fixtures with renamed fields, deleted rows and multiple snapshots. Expect correct historical schemas and row visibility. Unsupported mandatory protocol features must fail before returning any rows.
- **EXT-13** cancel a remote write before metadata publication. Expect no visible new snapshot. Simulate publication success followed by a lost acknowledgement and verify idempotent recovery through the operation identity.
- **EXT-14** publish a minimal AOT application containing only a scalar fixture and a separate application containing spatial and search. Execute their advertised functions without reflection metadata, dynamic code generation or native plugin loading. A function omitted from either image must fail with a capability diagnostic.

## Chapter 20 Introspection, administration and tooling

### 20.1 Scope and verified foundation

**Baseline** at `4285590` includes schema discovery in `src/ReactiveDB/SqlDescribe.cs`, virtual metadata binding in `src/ReactiveDB/SqlMetadata.cs`, and catalog query dispatch in `src/ReactiveDB/CatalogQuery.cs`. `tests/ReactiveDB.Tests/SqlDescribeTests.cs` verifies captured catalog visibility, table and view listing, and declared schema metadata. `tests/ReactiveDB.Tests/CatalogFunctionsTests.cs` verifies `current_database()`, `current_catalog`, `current_schema`, and `current_schemas(boolean)`. The default database name is `reactivedb` and the default schema is `main`.

`docs/Summarize.md`, `src/ReactiveDB/SqlSummary.cs`, and `tests/ReactiveDB.Tests/SqlSummarizeTests.cs` establish a one-pass summary operation with deferred results. `src/ReactiveDB/DatabaseBackup.cs` implements snapshot backup through a SHA-256-prefixed payload, a unique temporary file, durable flushing, and publication to a destination that must not already exist. These facts establish the implemented foundation. The settings registry, complete administrative catalog, and shell contracts below are **Target** requirements.

**Target** administration shall use the same binder, transaction catalog, cancellation model, and result schema machinery as ordinary queries. Every administrative result shall declare names and SQL types before row enumeration. Native AOT builds for net10.0 and net11.0 shall use generated registration tables and explicitly rooted serializers. Command discovery shall require no assembly scanning, dynamic code generation, or native database dependency.

### 20.2 Discovery statements

#### 20.2.1 Listing and description

**Target** `SHOW TABLES`, `SHOW TABLES FROM schema`, and `SHOW TABLES FROM database.schema` shall list visible tables and views in the resolved scope. `SHOW ALL TABLES` shall return `database`, `schema`, `name`, `column_names`, `column_types`, and `temporary`. The two list columns shall preserve declared ordinal alignment. `SHOW DATABASES` shall return `database_name`. `SHOW SCHEMAS` shall list schemas in the current database and accept an explicitly qualified database scope. Bare `SHOW` shall use the documented table-listing behavior. Identifiers shall follow ordinary quoted-identifier rules, including embedded quotes and dots inside quoted names.

`DESCRIBE`, `DESC`, and `SHOW` followed by a relation or query shall return `column_name`, `column_type`, `null`, `key`, `default`, and `extra`, in that order. Nullability shall use `YES` and `NO`. Primary-key fields shall use `PRI`. Single-column unique fields shall use `UNI`. Missing defaults and unsupported extra metadata shall be SQL NULL. Composite constraints shall remain discoverable in constraint views without incorrectly marking each component as individually unique.

Description shall bind projections, aliases, stars, expressions, views, CTEs, set operations, and table functions without reading data rows or executing volatile expressions. A source requiring schema inference may read the minimum declared inference sample and shall expose that fact through diagnostics. Query-derived nullability and keys shall be unknown unless soundly derived. The engine shall never infer non-nullability merely because a sample contains no NULL.

Catalog snapshots shall remain stable during concurrent DDL. Unknown databases, schemas, or objects shall produce binding errors containing the unresolved identifier. Malformed syntax shall produce a parse error. Listing a valid empty schema shall return an empty typed result.

#### 20.2.2 Summary statistics

**Baseline** summary fields comprise `column_name`, `column_type`, `min`, `max`, `approx_unique`, `avg`, `std`, `q25`, `q50`, `q75`, `count`, and `null_percentage`. Counts are 64-bit integers, percentage is decimal, and the remaining statistical values are text or NULL. An empty input produces NULL percentage.

**Target** `SUMMARIZE relation`, `SUMMARIZE FROM relation`, and `SUMMARIZE query` shall share one bound aggregate pipeline. The result shall contain one row per projected column. `count` shall include NULL rows. `approx_unique` shall exclude NULL values and expose the configured approximation policy through diagnostics. `std` shall use sample deviation. Inapplicable statistics shall be NULL. Type-specific ordering and arithmetic shall determine supported statistics. Approximation shall consume bounded memory and state its error guarantees in the aggregate contract.

All statistics shall observe one snapshot and one scan. No summary row shall be published before completion of its required scan. Cancellation or failure shall release aggregate state and input resources. Re-enumeration shall have the ordinary query execution semantics and shall not silently reuse stale statistics. Derived-table use shall support selecting and filtering summary columns.

### 20.3 Metadata relations and catalog functions

**Baseline.** `information_schema.character_sets` exposes UTF8 with character repertoire UCS and the default `ucs_basic` collation in `src/ReactiveDB/SqlInformation.cs`.

**Target** `information_schema` shall expose ordinary queryable views. Metadata shall obey attachment visibility, schema resolution, transaction-local DDL visibility, and privilege policy. Ordering shall require `ORDER BY`. Object identifiers shall remain stable for an object's lifetime and shall change after drop and recreation.

| View | Required metadata |
| --- | --- |
| `schemata` | `catalog_name`, `schema_name`, `schema_owner`, default character-set fields, `sql_path` |
| `tables` | `table_catalog`, `table_schema`, `table_name`, `table_type`, insertion and typed-table indicators |
| `columns` | Catalog, schema, table, name, one-based `ordinal_position`, `column_default`, `is_nullable`, `data_type`, character lengths, numeric precision/radix/scale, datetime and interval precision, domain and user-defined-type identity |
| `views` | Catalog, schema, name, `view_definition`, check option, updatability and insertion indicators |
| `table_constraints` | Constraint and table identities, constraint type, deferrability, enforcement |
| `key_column_usage` | Constraint identity, table identity, column name, ordinal position, position in referenced unique key |
| `referential_constraints` | Foreign-key identity, referenced unique-constraint identity, match option, update and delete rules |
| `constraint_column_usage` | Referenced table and column identities with owning constraint |
| `check_constraints` | Constraint identity and `check_clause` |
| `sequences` | Identity, data type, precision, start, minimum, maximum, increment, cycle option |

Unimplemented standard attributes shall be typed NULL when the attribute is genuinely unknown. Boolean capability indicators shall describe actual capabilities. Defaults and view definitions shall use stable SQL serialization with correct quoting. Metadata must not expose hidden secrets or filesystem credentials embedded in source definitions.

#### 20.3.1 Engine catalog surface

**Current implementation** exposes the [native catalog](docs/NativeCatalog.md) as zero-argument SQL sources over the captured catalog. Object identifiers join metadata within that snapshot. Use names for durable references. The function inventory includes SQL macros and a subset of built-in signatures. The settings inventory exposes the active schema and search path. Managed session variables and prepared statements belong to their originating handle.

**Target** engine catalog table functions shall cover databases, schemas, tables, views, columns, constraints, indexes, sequences, types, functions, settings, keywords, dependencies, prepared statements, memory, temporary files, logs, and build information. ReactiveDB-native names shall use `reactivedb_` followed by the category, including `reactivedb_tables()`, `reactivedb_columns()`, `reactivedb_functions()`, and `reactivedb_settings()`.

Tables shall expose database and schema identity, object name and identifier, temporary/internal flags, creation SQL, comments, tags, estimated row count, and index/constraint counts. Columns shall expose parent identifiers, zero-based engine column index, name, logical type and type identifier, nullable flag, default expression, and comment. The zero-based engine index shall coexist with the standard view's one-based ordinal.

Functions shall expose catalog/schema, name, scalar/aggregate/table category, description, parameter names, parameter types, return type, varargs type, side-effect and stability classification, and example SQL. Overloads shall occupy distinct rows. Types shall expose type name, identifier, category, physical size where fixed, aliases, and definition. Dependencies shall identify dependent and referenced objects without traversing arbitrary application objects.

`current_database()`, `current_catalog`, `current_schema`, and `current_schemas(include_implicit)` shall reflect session attachment and search-path state. `current_schemas(NULL)` shall return NULL. Invalid arity shall fail binding and invalid boolean argument types shall produce a type error. Catalog table functions shall support projection and predicate pushdown where safe without modifying catalog state.

### 20.4 Settings lifecycle and administrative commands

#### 20.4.1 Typed setting registry

**Target** each setting shall register canonical name, aliases, description, SQL value type, default factory, supported scope, mutability stage, validation, persistence policy, sensitive flag, and side-effect application. `SET name = expression`, `SET GLOBAL name = expression`, `SET SESSION name = expression`, `RESET name`, `RESET GLOBAL name`, and `RESET SESSION name` shall bind through this registry. `current_setting('name')` shall return the effective typed value. `reactivedb_settings()` shall expose `name`, `value`, `description`, `input_type`, and `scope`, with additional default/source fields available explicitly.

Supported operational settings shall include `threads`, `memory_limit`, `temp_directory`, `max_temp_directory_size`, `default_block_size`, `preserve_insertion_order`, `enable_progress_bar`, `enable_profiling`, `profiling_output`, `profiling_mode`, `explain_output`, `search_path`, `schema`, `TimeZone`, `default_null_order`, `default_order`, `enable_logging`, `logging_level`, and `logging_storage`. The registry shall also publish extension, external-access, and optimizer controls owned by their respective components.

SET shall evaluate a constant once, validate fully, and publish atomically. Invalid units, negative capacities, unsupported enum values, forbidden scope, unknown names, and changes after a startup-only boundary shall leave the old value intact. Byte units shall have documented decimal and binary interpretation. Connection inheritance shall capture global defaults when a session opens. Global changes shall affect future sessions and globally scoped runtime controls according to each registration. RESET shall restore the default for the selected scope and reveal inherited state where appropriate.

**Proposed** session settings shall survive transaction rollback because they configure execution context. Persistent database settings shall use explicitly versioned storage metadata. This transaction policy requires a final architecture decision before implementation and dedicated tests for SET followed by ROLLBACK.

#### 20.4.2 PRAGMA dispatch

**Target** `PRAGMA name`, `PRAGMA name(value)`, and `PRAGMA name = value` shall resolve through a generated command registry. Query-producing forms shall have equivalent table-function or CALL access when defined. `PRAGMA table_info('table')` shall return `cid`, `name`, `type`, `notnull`, `dflt_value`, and `pk`. The identifier argument shall be parsed as an object name rather than interpolated into executable SQL.

Required commands shall include `database_list`, `show_tables`, `show_tables_expanded`, `version`, `platform`, `database_size`, `storage_info('table')`, and `metadata_info`. Execution controls shall include profiling enable/disable, progress-bar enable/disable, optimizer enable/disable, and verification controls with explicitly documented availability. An unavailable control shall report a feature error. Accepted controls shall have observable effects. Unknown names and wrong argument counts shall fail before any state change.

### 20.5 Storage inspection and resource accounting

**Target** `PRAGMA database_size` shall report one row per attached database with `database_name`, `database_size`, `block_size`, `total_blocks`, `used_blocks`, `free_blocks`, `wal_size`, `memory_usage`, and `memory_limit`. Display-size strings shall use a stable formatter. Numeric byte counterparts shall be available through a native catalog function. In-memory databases shall expose applicable memory values and explicit zero or NULL disk fields according to the documented column meaning.

`PRAGMA storage_info('table')` shall expose `row_group_id`, `column_name`, `column_id`, `column_path`, `segment_id`, `segment_type`, `start`, `count`, `compression`, `stats`, `has_updates`, `persistent`, `block_id`, `block_offset`, and `additional_block_ids`. Nested paths shall be unambiguous. Logical row ranges shall use a documented zero-based coordinate. Validity segments shall be identifiable. Unpersisted segments shall have NULL physical block locations. Storage inspection shall describe actual `.dbrx` structures and shall never fabricate physical segment details absent from that storage format.

The table-function form shall accept an optional `include_segment_info` boolean to request detailed codec information. Versioned statistics shall carry a typed structure or a stable documented textual form. A single response shall capture consistent storage metadata while distinguishing estimated memory counters from exact disk accounting. Sampling accounting must not pin the whole database or force checkpoint publication.

Temporary-file inspection shall include path, allocated bytes, owning query identifier when available, and lifecycle state. Memory inspection shall expose allocator category, current bytes, peak bytes, and spill bytes. Counters shall use checked 64-bit arithmetic. Permission failures and disappearing attachments shall yield explicit errors or a coherent captured snapshot.

### 20.6 Diagnostics and logs

**Target** every execution shall have a query identifier and cancellation boundary. Diagnostics shall correlate parse, bind, optimize, execute, fetch, spill, checkpoint, and recovery work. EXPLAIN and EXPLAIN ANALYZE shall use the optimizer chapter's result contract. Runtime profiling shall identify actual row counts, elapsed time, allocated memory, peak buffered memory, and spill volume. Timings shall use a monotonic clock. A diagnostic observer shall not alter query results or retain row values by default.

Logging settings shall select severity, component filters, storage sink, bounded capacity, and flush behavior. Required sinks shall include bounded memory, standard error, and file. SQL logging functions shall expose timestamp, severity, component/type, message, query identifier, session identifier, and context identifier. Buffer overflow shall increment a dropped-event counter and use a documented eviction policy. Logging failures shall be reported through an independent diagnostic channel without recursively logging themselves.

Sensitive parameter values, credential-bearing URLs, and secret definitions shall be redacted before events reach any sink. File rotation shall use bounded size and retention. Cancellation shall distinguish user cancellation, timeout, process shutdown, and resource exhaustion. Diagnostics shall expose stable error codes, source span where available, and causal chains without requiring stack traces for ordinary SQL failures.

### 20.7 Command-line shell

#### 20.7.1 Invocation and input

**Target** a pure C# Native AOT shell shall accept a `.dbrx` path or `:memory:`, optional SQL text, and batch input on standard input. Supported switches shall include `-help`, `-version`, `-readonly`, `-init FILE`, `-no-init`, `-csv`, `-json`, `-header`, `-noheader`, `-separator TEXT`, `-nullvalue TEXT`, and `-bail`. Invalid arguments shall fail before opening a database. Initialization shall use a documented ReactiveDB-specific file and shall be disabled by `-no-init`.

SQL completion shall recognize comments, escaped quotes, dollar-quoted strings where supported, and semicolons inside literals. Dot commands shall occupy a complete line beginning with a period and use a separate quoted-argument tokenizer. They shall never be recognized inside unfinished SQL. `.read FILE` shall support nested scripts with a bounded depth and canonical-path cycle detection. EOF with unfinished SQL shall produce a clear batch error.

| Command | Arguments and action |
| --- | --- |
| `.help` | Optional command pattern, display syntax and behavior |
| `.open` | Optional `--readonly` and path, close the previous connection only after the replacement opens successfully |
| `.databases` | List attached database names and paths |
| `.tables` | Optional name pattern, list visible relations |
| `.schema` | Optional name pattern, emit executable quoted DDL |
| `.mode` | `box`, `table`, `column`, `line`, `list`, `csv`, `tabs`, `json`, `jsonlines`, `markdown`, `html`, `insert`, or `trash` |
| `.headers` | `on` or `off`, control headers where the mode supports them |
| `.separator` | Column separator and optional row separator |
| `.nullvalue` | Text used to render SQL NULL in text modes |
| `.output` | File or `stdout`, redirect result output until changed |
| `.once` | File or `stdout`, redirect exactly the next result-producing operation |
| `.read` | Script path, execute SQL and dot commands |
| `.import` | File and table with explicit format and schema options |
| `.timer` | `on` or `off`, emit timing diagnostics |
| `.echo` | `on` or `off`, echo script input to diagnostics |
| `.bail` | `on` or `off`, choose whether script errors stop execution |
| `.print` | Quoted arguments, emit literal text |
| `.prompt` | Main and continuation prompt strings |
| `.width` | Integer display widths by output position |
| `.maxrows` | Nonnegative interactive display limit |
| `.backup` | Destination path and optional database selection, capture a consistent backup |
| `.restore` | Backup path, restore under exclusive ownership |
| `.quit`, `.exit` | Optional exit code, dispose owned resources and terminate |

Dot-command patterns shall have documented matching semantics and shall never become SQL fragments. Optional operating-system execution commands shall require a separate explicit capability and remain disabled when external access is disabled.

#### 20.7.2 Import and output contracts

`.import --csv FILE TABLE` shall parse RFC-style quoted records, embedded newlines, escaped quotes, encoding marks, configurable delimiters, null markers, and header selection. `.import --json FILE TABLE` and `.import --jsonlines FILE TABLE` shall distinguish arrays from one-object-per-line input. Options shall include `--skip N`, `--header`, `--no-header`, and explicit create/append behavior. Existing tables shall enforce types, generated columns, defaults, and constraints. Newly created tables shall use explicit types or a reported inference sample policy.

An import shall be atomic by default. A reject-row mode shall require an explicit option, bounded rejection storage, and row/column diagnostics. A malformed quoted record shall never be split into apparently valid rows. The command shall report inserted and rejected counts on standard error. It shall support cancellation without committing a partial default-mode import.

Standard output shall contain results only in batch mode. Prompts, progress, timing, warnings, and errors shall use standard error or the terminal control channel. CSV output shall escape delimiters and quotes. JSON modes shall emit valid JSON with documented handling of non-finite numbers, large integers, blobs, and temporal values. `.mode insert TABLE` shall quote identifiers and literals and specify target columns. Display truncation shall never affect file export modes.

**Proposed** process exit codes shall be 0 for success, 1 for SQL or script failure, 2 for invocation errors, and 130 for interruption. Broken output pipes shall terminate cleanly with a nonzero code and release the active query. The first interactive interrupt shall cancel the current query and restore the prompt. Batch interrupt shall terminate execution after rollback and disposal.

### 20.8 Backup, recovery, and troubleshooting drills

**Target** backup shall capture a committed snapshot and publish a standalone `.dbrx` file atomically. An existing destination shall require explicit replacement authorization through an overwrite option. Cancellation before publication shall leave the destination absent and clean staging files. Integrity validation shall verify the digest, format version, serializer registrations, and required storage features before restore replaces any active state.

Restore shall require exclusive ownership, validate into staging, retain the old database until publication succeeds, and reopen from the restored file before declaring success. A failed validation shall preserve the original database. Recovery shall replay only complete validated journal records and report the recovered commit boundary. Administrators shall be able to distinguish an incompatible format from corruption and missing registrations.

The operations guide shall include reproducible drills for full temporary storage, memory exhaustion, destination permission denial, concurrent file ownership, invalid backup digest, truncated journal tail, cancelled checkpoint, and missing serializer registration. Each drill shall record the command, expected error code, committed row count before and after, remaining temporary artifacts, and reopen result. Operators shall collect version, platform, effective settings, attachment list, storage size, and redacted logs through one diagnostic bundle command. Bundle creation shall not include table contents or secrets by default.

### 20.9 Acceptance criteria

**Target** all automated verification shall run through the TUnit MCP workflow and use TUnit assertions. Shell tests shall run the published Native AOT binary on both target frameworks where the SDK supports publishing.

**OPS-01** Execute `CREATE TABLE stock(id INT PRIMARY KEY, qty INT DEFAULT 3)` followed by `DESCRIBE stock`. Expect two ordered rows, `PRI` for `id`, and the declared default for `qty`. Describe `SELECT id + 1 AS next_id FROM stock` without scanning `stock`.

**OPS-02** Capture a snapshot, create a table in another transaction, then execute `SHOW ALL TABLES` against each snapshot. Expect the old snapshot to omit the new table and the new snapshot to include it. Verify aligned name/type arrays.

**OPS-03** Execute `SUMMARIZE SELECT value FROM (VALUES (1),(3),(5),(NULL)) t(value)`. Expect `count = 4`, mean text representing 3, and `null_percentage = 25`. Empty input shall retain the projected summary row with count zero and NULL mean and percentage.

**OPS-04** Query `information_schema.columns` for a table with three columns. Expect ordinal positions 1, 2, 3 and defaults matching DESCRIBE. Drop and recreate the table and verify its engine object identifier changes.

**OPS-05** Execute `SET memory_limit = '128MB'`, then `SELECT current_setting('memory_limit')`. Expect the normalized effective capacity. An invalid negative capacity shall fail and preserve that capacity. RESET shall restore the documented default.

**OPS-06** Execute `PRAGMA table_info('stock')` and its table-function equivalent. Expect identical typed values. An argument containing quote characters shall resolve as an identifier or fail binding without executing additional SQL.

**OPS-07** Create a persistent database, insert rows, checkpoint, and inspect `PRAGMA database_size` and `PRAGMA storage_info('stock')`. Expect nonnegative byte/block counts, valid logical row ranges, and physical locations only for persisted segments.

**OPS-08** Run the shell with `-csv -header` and `SELECT 1 AS value`. Expect a header and one CSV data record on standard output. A syntax error shall appear only on standard error and return a nonzero exit code.

**OPS-09** Import a CSV containing a quoted embedded newline and a doubled quote. Expect exact field preservation. Repeat with a constraint violation and expect the default import to commit zero rows.

**OPS-10** Use `.once result.json` and JSON mode for two consecutive queries. Expect the first result in the file and the second on the normal result channel. Error handling shall consume or retain the one-shot target according to a documented consistent rule.

**OPS-11** Back up a snapshot, commit another row, and restore the backup into a separate database. Expect only the captured rows. Alter one payload byte and expect integrity rejection before publication.

**OPS-12** Exhaust the configured log capacity and trigger cancellation while querying logs. Expect bounded memory, a visible dropped-event counter, no recursive logging, and successful subsequent queries. Run every operational drill with reopen validation and confirm no uncommitted rows survive.

## Chapter 21 Security, isolation and resource control

### 21.1 Threat model and trust boundaries

**Target.** The core runs with the host's operating system privileges. A capability is an explicit grant to use a named resource for specific operations. A database handle alone must not grant arbitrary filesystem, process, network, extension installation or credential access to submitted SQL. Treat a query, identifier, file header, compressed page, network response and extension manifest as untrusted until checked. A trusted in-process callback can still access the host directly. Run untrusted code outside the process under an independently restricted identity.

| Principal or input | Authority | Enforcement point | Information exposed on rejection |
| --- | --- | --- | --- |
| Application owner | Creates handles, grants rights, registers trusted code and manages keys | Host configuration before binding | Configuration field and failed policy check |
| Read session | Reads permitted catalog objects and input streams | Name resolution, view expansion and physical access | Public object name when disclosure is permitted |
| Writer | Mutates explicitly writable objects | Bind, transaction staging and publication | Statement ordinal and constraint class |
| Import or export job | Reads or creates a resource under a scoped grant | Source resolution and actual handle acquisition | Sanitized logical source and record position |
| Connector or extension | Declared capabilities for one operation and principal | Registration, bind, execution and cancellation | Extension ID and stable error category |
| Operations reader | Redacted diagnostics for authorized sessions | Each metadata view, export and event subscriber | Access denial without sensitive payload |

The host must be able to create a restricted session even when another session in the same process is privileged. Derive effective rights by intersecting the host, database, session and operation grants. A setting or SQL statement cannot enlarge that intersection. Revalidate a cached plan on policy or catalog generation changes. Deny execution when a required grant has expired, even if binding previously succeeded.

### 21.2 Parameters, permissions and effective identities

Bind data values as typed parameters. Treat the submitted value `x' OR true --` as one value throughout parsing, planning, evaluation, tracing and errors. Parameters cannot stand for keywords, operators, sort directions, identifiers, file capabilities or extension names. Where a client chooses a table dynamically, resolve a candidate against an allowed object set and quote each identifier component separately. Bind patterns under their actual semantics. A parameterized wildcard pattern can still match every row.

**Target permission model.** The host supplies the authenticated principal. Embedded single-owner deployments may assign one fixed local principal. Multi-principal deployments require the following behaviors.

1. Resolve effective roles from a cycle-free membership graph. Attaching an object must not implicitly confer permissions in the attached catalog.
2. Check database connect, schema use, object read or mutation, function execution and destination access independently. For an update that reads a protected column, check both privileges. Resolve aliases, macros, nested subqueries and generated expressions before deciding the full access set.
3. Apply row access predicates before user expressions that might expose excluded values. Apply write checks to the resulting row. Treat view invocation as caller-authorized by default. A designated owner-authorized view must pin the owner and search path, constrain delegation and audit invocation. Include indirect access via indexes, cached aggregates, statistics, errors and diagnostics in tests.
4. For `GRANT` and `REVOKE` on supported objects, persist the grantor, grantee, object identity, privilege, delegation and dependencies in a catalog transaction. Reject unauthorized delegation, check dependent grants and distinguish restricted removal from explicit cascades. Replacing an object must not transfer an old grant to a new object with the same name.
5. A revocation invalidates dependent plans and further deliveries to affected long-lived watches at the next authorization boundary. The host may require immediate cancellation. A completed delivery cannot be recalled. Audit the principal, policy revision, result, object IDs and correlation ID.

### 21.3 External data and secrets

- **Paths.** Resolve names relative to a granted root. Disallow implicit scheme changes, alternate path representations, parent escape, device namespaces and unexpected directory traversal through links. Evaluate the final target through operating-system handle semantics where possible. If the target cannot be safely confined, reject the operation. Enforce this for every glob match, attachment, spill, backup, import, export and child resource.
- **Network.** Require explicit protocols, destinations, port and identity. Check the resolved endpoint and each redirect against policy. Keep credentials scoped to the intended service. Apply upload and download limits, certificate validation, connection deadlines, idle timeouts and cancellation. Prevent a remote manifest from silently expanding its own access. A local reader supplied by a caller must never be reinterpreted as a network locator.
- **Secrets.** Refer to opaque credential handles. Select by principal, provider and most-specific authorized scope. Resolve only at use. Never serialize secret values into SQL plans, catalog dumps, query history, exception text or subscriptions. A rotated handle must be reacquired before retry. On shutdown retire credential caches and clear owned secret buffers.
- **Temporary data.** Create private files with unpredictable names using exclusive creation. Detect pre-existing destinations without truncating them. Close outstanding handles before cleanup. Remove only artifacts owned by the failed or cancelled operation. Track abandoned temporary files by owner and generation so restart cleanup cannot mistake a checkpoint or another process's files for scratch data.

### 21.4 Integrity and confidentiality

A digest can detect accidental corruption. An adversary who can rewrite both data and its digest can fabricate a replacement. Access control, authenticating stored contents and keeping them confidential are separate responsibilities.

**Target encrypted storage profile.** Require explicit key selection before opening a protected file. Use a maintained platform cryptographic API providing authenticated encryption and a versioned envelope. Bind the database identity, file role, format revision, page or segment number, generation and length as authenticated metadata. Use unique nonces for each encryption under a key, including retries, failed writes and restored backups. Persist enough state to prevent reuse after a crash or fork. Refuse writes when uniqueness cannot be guaranteed.

Use separate data keys and a protected wrapping key. Store identifiers and wrapped data keys only. Cover temporary spills, journal records, backups, indexes and metadata that expose protected values. An incorrect key, truncated authentication tag, altered association or out-of-order page must fail before exposing plaintext. Hide whether protected data exists from unauthorized callers. Validate backup and restore with the key service offline and after rotation. Rewrapping a key changes its envelope atomically. Rotating a compromised data key requires rewriting affected content into a new generation. Retain prior keys under the recovery policy until old backups and snapshots no longer require them. A rollback-resistant profile additionally needs trusted state outside a replaceable database file.

### 21.5 Work limits and failure containment

Each request inherits a cancellation token, deadline and a resource account. Debit before allocating, opening a handle or accepting another work item. Share the account across subqueries, workers, decompression, extension calls, recursive views and nested expressions. A child may receive a smaller allowance. A failed reservation must release earlier reservations on the same path.

| Resource | Measurement | Exhaustion behavior |
| --- | --- | --- |
| Parser and binder | SQL bytes, tokens, nesting depth, expansion nodes, parameter count | Reject before building an unbounded tree. Include a source span and the exhausted limit. |
| Execution | CPU or elapsed budget, recursion steps, intermediate rows, simultaneous workers | Poll at bounded intervals. Cancel siblings and unwind the operation. |
| Resident memory | Owned buffers, hash tables, pinned snapshots, queue entries and cached state | Reclaim evictable state, then spill eligible operators. Fail with a resource error if spill is unavailable. |
| External reads | Source size, decoded bytes, per-record size, nesting and decompression expansion | Reject invalid arithmetic before allocating. Enforce limits while decoding even when an advertised size is smaller. |
| Output | Result rows, serialized bytes, response frames, pending observations | Apply backpressure. Report truncation only for explicit preview APIs. Exact queries cannot silently lose rows. |
| Temporary storage | Written bytes, allocated extents and open descriptors | Stop before exceeding quota, close readers and delete owned scratch files. Retain the original database. |

Use checked arithmetic for `offset + length`, element stride, row count times column count, scaled temporals and variable-length integers. Validate monotonic offsets, valid selectors, ranges, checksums and terminators before dereferencing. Avoid unbounded regular expression backtracking. Enforce separate limits on pattern compilation and evaluation. Make cancellation visible through user callbacks and remote requests. A native publish must retain every validation step.

### 21.6 Security acceptance

- **SEC-01** Give a session one CSV stream and disable external access. A query over the supplied stream succeeds. A path, an alias to an ungranted stream, a view referencing an ungranted source and a redirected remote resource all fail without external effects.
- **SEC-02** Bind a string containing quotes, comment markers, a newline, a semicolon and a parameter token. The single inserted value round-trips unchanged. No second command executes. The diagnostic capture contains no secret marker.
- **SEC-03** Open a transaction, exhaust a memory reservation during a join, and immediately run a smaller query. Verify one terminal error, released memory, closed handles and no committed mutation.
- **SEC-04** Mutate one length, flag, page reference or checksum at a time in retained binary fixtures. Each run must finish inside a configured time and memory budget. A rejected file cannot be rewritten on open. Save minimized failing inputs and the seed for every new defect.
- **SEC-05** Revoke a role between preparation and execution. Check direct access, an indirect view, an active watch and a cached plan. No newly delivered result may reveal the revoked data.
- **SEC-06** Rotate keys while a snapshot is pinned, recover from a simulated interruption during rotation and verify both authorized reads and rejection of a modified envelope. Test copied pages between databases and retries after a partial write.

## Chapter 22 Host integration and deployment profiles

### 22.1 Product surfaces

**Baseline.** The library project is `src/ReactiveDB/ReactiveDB.csproj`. The solution supplies TUnit tests, a separate recovery probe, BenchmarkDotNet measurements and a published smoke consumer. The library references `ReactiveUI.Primitives` and `ReactiveUI.Primitives.Async`. Central package versions and common build properties apply to both target frameworks. The project declares AOT compatibility and trimmability. These declarations require publish-and-run verification.

**Target.** Ship a pure C# engine. The core must work without a server, a vendor database binary, an installed database driver, an extension download or a machine-wide installation. AOT publishing compiles the managed implementation to the target's native executable format. Runtime SQL compilation produces data structures and selects precompiled kernels. It must not generate IL, use a dynamic assembly loader or invoke an external compiler. A managed fallback is required when an optional CPU instruction set is absent.

| Surface | Consumer contract | Packaging and qualification |
| --- | --- | --- |
| Embedded library | Construct an in-memory database, open a file, query and subscribe using ordinary C# objects. No process-global connection string is required. | The `ReactiveDB` NuGet package exposes the two target framework assets, dependencies, XML documentation and package icon. Verify actual package restore for both. |
| Native executable | Include only the configured codecs, application row mappings and connector implementations. Expose the same observable semantics as JIT execution. | Publish a host for each supported runtime identifier. Exercise startup, query, persistence, cancellation and shutdown on that platform. |
| Interactive shell | Run SQL interactively or in scripts, render structured output and report command failures. | Distribute host-specific binaries with the application icon. Shared parsing, policy and execution must come from the same library as embedded use. |
| Optional provider | Adapt connection, transaction, command, parameter and reader contracts to the same engine. | Include a compatibility test suite for provider metadata and reader lifetimes. A separate package name requires a publication decision. |
| External client bridge | Expose the managed engine to clients that cannot host the public .NET API. | Version the boundary, isolate untrusted clients, and negotiate supported logical types and capabilities. Keep it optional for embedded use. |

### 22.2 Provider contract

**Target.** A .NET data provider must map ADO.NET concepts to the same transaction manager and type system. The concrete class names and connection-string spelling are proposed API choices.

1. Parse an explicit source, open mode, timeout, read-only policy and resource profile. Reject unknown keys and conflicting modes. Never log credentials. Opening an in-memory connection creates an isolated store unless the host explicitly supplies a shared store. Reusing an open handle must not silently change the application-wide catalog.
2. Opening a connection establishes one logical session. Pooling can reuse healthy physical resources when identity, file, mode, schema registrations and policy generation match. Returning to the pool requires rollback of active transactions, disposal of readers, removal of temporary objects, parameter clearing, watch cancellation and resetting settings and diagnostics. A failed reset discards the resource.
3. A transaction must belong to its creating connection. Reject unsupported isolation choices before starting it. Closing with an uncommitted transaction must roll back private effects. After commit or rollback, further use of that transaction fails. Reuse of a command must not retain the preceding transaction or parameter snapshot by accident.
4. A command binds parameter names, ordinals, declared types, sizes, precision and nullability before execution. Map `DBNull.Value` to SQL null. Preserve the distinction between an unassigned parameter and one assigned null. Rebinding after schema change must validate all dependent types and privileges. Cancellation and timeout must reach the active pipeline, including storage and external operations.
5. A reader begins before the first row. `ReadAsync` advances once. Column ordinals are zero-based. `GetName`, field type and nullability must be available for an empty result. Test duplicate labels, access before the first read, after the last read and after disposal. Typed getters must either perform the specified lossless conversion or report a conversion error. `IsDBNull` must not advance the cursor.
6. Sequential binary and text access must expose a checked offset and length. A partial read cannot consume the next column. `NextResultAsync` drains or disposes remaining operators according to command semantics. A reader need not materialize all result sets before the first row. An early exit cannot silently commit a partially consumed mutation.
7. `ExecuteScalarAsync` returns the first column of the first result row. Distinguish no row from a row with SQL null. `ExecuteNonQueryAsync` reports affected rows under the DML contract. Provide the provider-specific sentinel for statements without an affected count and document how counts larger than the provider's integer range are exposed. Synchronous compatibility methods must not be the implementation of asynchronous reads and writes.

### 22.3 External clients and transport

**Proposed architecture.** Use a small versioned managed service or generated Native AOT exports over explicit handles. In-process exports require a reviewed ABI. A remote service is opt-in and must not start on opening a file. Keep the same logical service operations across adapters so a client cannot gain functionality by bypassing the usual binder.

| Operation | Request | Reply and state change |
| --- | --- | --- |
| Negotiate | Protocol range, authentication, desired type encodings, limits and feature flags | Selected protocol, session identity, capabilities and effective limits. No execution before successful negotiation. |
| Prepare | Session, SQL text, parameter type hints and optional transaction | Opaque statement ID, parameter metadata, result schema and dependency generation. Invalidate on incompatible changes. |
| Execute | Statement or bounded SQL text, typed values, operation ID and deadline | Operation ID, schema or affected count, status and optional commit receipt. Reusing an active operation ID cannot start another mutation. |
| Fetch | Operation ID, next sequence and row or byte credit | Ordered batch, validity and offsets, continuation marker and terminal status. Zero credit must stop output production. |
| Subscribe | Source, captured parameters and optional supported resume position | Initial version and versioned messages. Announce resynchronization explicitly if retained history is insufficient. |
| Cancel | Session-bound operation ID | Idempotent request. Report the actual terminal state, including a commit that already succeeded. |
| Release | Reader, statement, transaction or session handle | Release dependent resources in lifetime order. Roll back abandoned transactions. Generation-tag handles so stale IDs cannot access replacements. |

Set a maximum frame size before reading payload bytes. Preserve exact integer width, signedness, decimal precision and scale, temporal units, zone interpretation, binary bytes, nulls and nested child offsets. Unsupported values require an explicit negotiated conversion or a typed error. A client that represents all numbers as binary64 must receive larger exact integers as an agreed exact encoding. Serialize no CLR object graphs or private runtime pointers.

For a native calling convention define explicit byte lengths, fixed-width fields, calling convention, ownership and a release operation for each result. Verify ABI alignment and endianness. Convert exceptions to an error record before crossing the boundary. An asynchronous callback must have a defined lifetime and must never re-enter a destroyed session. For a network deployment require authenticated sessions, transport protection and capability limits. A client disconnect stops producers and releases state after a bounded grace period. Never infer rollback solely from a lost reply.

### 22.4 File association and identity

The database suffix is `.dbrx`. A filename supplied by the host must survive round trips through backup, shell and file pickers without a second suffix. A file association must pass a selected path as one argument. Treat path characters as data, even when they resemble shell switches or SQL. Opening an associated file must not execute startup SQL supplied by that file. Keep auxiliary lock files, journal directories and staging files out of file-pickers' normal database filters.

Use the assets in [branding](branding/README.md) for library, application and file identity. Use the package icon for NuGet, the platform application icon for executable hosts, and the distinct file icon for database documents. The shared MIME declaration is `application/x-reactivedb` with the glob `*.dbrx`. Desktop association registration is opt-in. Installing the library alone cannot change the user's shell configuration or default opener.

### 22.5 Platform qualification

The two target frameworks are independent release gates. Continuous verification must build and test on Windows, macOS and Linux. For each supported OS family enumerate the actual runtime identifier, CPU architecture, OS and libc minimum, Native AOT toolchain, filesystem, locale and timezone data. Exercise x64 and Arm64 as separate configurations. A successful run on a hosted OS label proves only the architecture and runtime that executed it. A claimed mobile, sandboxed or browser host needs its own capability profile for storage, process access and threads.

Test paths with spaces, combining characters and long components. Include case-sensitive and case-insensitive filesystems, a read-only directory, a sharing violation and a volume with insufficient space. Run recovery and timestamp fixtures in multiple time zones, including a daylight-saving transition, and run numeric tests in cultures that use different separators. The serialization format must not depend on the current culture or pointer size. When a platform lacks a required primitive for a durability mode, fail opening that mode with a clear capability error.

### 22.6 Acceptance

- **HOST-01** Publish an application that registers a custom row shape through source generation. Insert, query, subscribe, checkpoint and reopen without runtime code generation. Validate the same schema on both frameworks.
- **HOST-02** Prepare a statement, change a dependent column, and rerun through the provider. The new binding must be valid or return a schema error. It must never read by a stale ordinal.
- **HOST-03** Return an active pooled connection after an exception. A new borrower sees no uncommitted data, session variables, watches or credential handles.
- **HOST-04** Transfer timestamps, decimals, Unicode, nested nulls and an unsigned integer beyond the exact binary64 range across the client boundary. Compare structural values and schema after return.
- **HOST-05** Terminate a remote client after server commit but before acknowledgement. Recover the receipt by operation ID or return an explicitly unknown outcome. A generic retry cannot issue a second write.
- **HOST-06** Install, open and remove a file association in an isolated desktop profile. A path containing spaces and quotes must reach exactly one database-open request.

## Chapter 23 Additional function contracts and compatibility cases

**Target.** Use this chapter with the catalogs in chapters 10–15. These entries fill out overloads and behaviors that cross type families. Each alias must resolve to the same implementation, including error and result metadata. Register functions as deterministic, transaction-stable, statement-stable, volatile or effectful. Constant folding is valid only when the expression is deterministic and evaluation at that point preserves error and short-circuit behavior.

### 23.1 Text distance, bits and scalar aliases

| Signature | Evaluation contract |
| --- | --- |
| `levenshtein(a,b)`, `editdist3(a,b)` | Return a BIGINT edit count over case-sensitive Unicode scalars. Each insertion, deletion or substitution costs one. Initialize distances to the empty prefixes and keep the shorter input along the reusable row. |
| `damerau_levenshtein(a,b)` | Also allow adjacent transpositions at unit cost. Track the previous occurrence of each scalar so overlapping edits are possible. Account for matrix memory before allocation. |
| `hamming(a,b)`, `mismatches(a,b)` | Count unequal positions as BIGINT. Require equal scalar counts even when UTF-8 byte counts differ. |
| `jaccard(a,b)` | Divide the count of distinct common scalars by the size of their union. Reject an empty operand under the baseline text contract. Repetition does not change membership. |
| `jaro_similarity(a,b[,cutoff])` | Greedily pair unused matching scalars within a radius of half the longer length, rounded down, less one and bounded below by zero. For m matches and t half-transpositions, return the mean of m divided by each length and (m−t)/m. Equal inputs score one. Unequal inputs with no matches score zero. |
| `jaro_winkler_similarity(a,b[,cutoff])` | For Jaro score s greater than 0.7, add 0.1 × min(common prefix length, 4) × (1−s). Apply the optional cutoff to the final similarity. Both Jaro functions return zero below the cutoff and propagate an explicit null cutoff. |
| `bit_position(needle,bits)` | Search from the leftmost bit. Return the one-based start of the first occurrence, or zero when absent. Ignore padding in the backing store. |
| `get_bit(bits,i)`, `set_bit(bits,i,b)` | Address the leftmost logical bit at zero. Reject negative or out-of-bounds indices and replacement values other than zero and one. Setting a bit returns a new logical value of the same length. |
| `round_bankers(n,s)` | Alias of half-even rounding at decimal scale s. Negative scales round left of the decimal point. Work on the exact decimal coefficient when available. |
| `date_add(value,offset)` | Use the checked temporal addition kernel and its type rules. Calendar months are applied in calendar space. A date plus an interval may require a timestamp result. |
| `dayofmonth(d)` | Extract the calendar day number, starting at one. Accept the same alias as an extraction unit. |
| `current_localtime()`, `current_localtimestamp()` | Project the transaction-start instant into the session timezone. Return wall time or local timestamp without offset. Repeated calls in the same transaction use the same instant. |
| `get_current_time()` | Return the transaction-start time including the applicable zone offset. Distinguish an offset-bearing time from a local time. |
| `timetz_byte_comparable(t)` | Return an unsigned 64-bit sort key. Comparing keys must have the same ordering as the time-with-offset comparator, including its offset tie breaker. Treat the encoding as versioned. |
| `normalized_interval(i)` | Carry whole days of elapsed microseconds into days and groups of 30 days into months using the interval normalization rules. Normalization can change calendar addition behavior. Do not normalize implicitly during ordinary calendar arithmetic. |

Strict text and bit functions return SQL null for a null required argument. The temporal parser accepts plural and abbreviated units such as `quarters`, `msecond`, `mseconds`, `msecs`, `usecond`, `useconds` and `usecs`. A trailing `ago` in an interval literal negates the whole interval exactly once. An unknown spelling is an error. Formatting tokens such as `MMM` and `MMMM` used internally by a .NET formatter must not leak into the SQL format grammar by accident.

### 23.2 Collection, enum and aggregate overloads

| Signature | Result and boundary conditions |
| --- | --- |
| `array_pop_front(a)`, `array_pop_back(a)` | Produce a list with the first or last value removed. Empty and singleton inputs yield an empty list retaining the child type. |
| `array_to_string_comma_default(a)` | Use the ordinary array-to-string conversion with a comma separator, including its treatment of nulls. |
| `list_element(a,i)` | Alias of list extraction with one-based positive positions and negative offsets from the end. Return SQL null when out of range. |
| `list_mad(a)` | Apply the median absolute deviation aggregate to the list's non-null children. Preserve the aggregate's temporal result type. |
| `list_reverse_sort(a[,null_order])`, `array_reverse_sort` | Use the opposite of the ordinary default sort direction and resolve null placement separately. Use the same comparison and collation as ordinary list sorting. |
| `unpivot_list(x,...)` | Construct a common-typed list for an UNPIVOT arm. Report the incompatible source column and type when coercion fails. The `PIVOT_WIDER` spelling follows the PIVOT contract. |
| `map_contains_entry(m,k,v)` | Match both key and value in the same entry using the bound child comparers. Absence must remain distinct from a present null value. |
| `map_contains_value(m,v)` | Test the value domain irrespective of the keys. A null map propagates SQL null. |
| `struct_keys(s)`, `struct_values(s)` | Return ordered field names as a list and ordered values as a heterogeneous tuple respectively. Field order comes from the type descriptor. |
| `struct_contains(s,x)`, `struct_position(s,x)` | Test for an entry value or return its first one-based position. An absent entry yields false or SQL null respectively. Keep per-field typing. |
| `remap_struct(source,target,mapping,defaults)` | Bind the result from the target type. Apply explicit field renames before matching by name, recurse into collection children, and fill missing fields from compatible defaults. Reject ambiguous mappings, invalid casts and duplicate target names. Preserve existing nulls. |
| `enum_code(e)` | Return the zero-based position of a label in its declared domain. Never assign numbers by sorting label text. |
| `enum_first(e)`, `enum_last(e)`, `enum_range(e)` | Use the bound enum descriptor to obtain the first label, last label or full ordered list. Type information must suffice even for a typed null. |
| `enum_range_boundary(lo,hi)` | Return labels between the endpoints inclusive in declaration order. A null boundary opens that end. Resolve the domain from a typed argument and reject incompatible domains. |
| `count_if(p)` | Count true predicates. False and unknown do not increment the count. This alias has the same grouping and window behavior as `countif`. |
| `decimal_average(x)` | Sum decimal coefficients exactly, divide by the number of non-null observations, round a halfway remainder toward an even coefficient and restore the input precision and scale. Empty input yields null. |
| `arg_min_nulls_last(v,k[,n])`, `arg_max_nulls_last(v,k[,n])` | Sort by key in the requested direction with null keys at the end. Keep null payloads. Return the winning payload or the first n payloads as a list. Apply aggregate ordering to break ties. |
| `rank_dense()` | Alias of dense rank. Assign one rank per peer group beginning at one, with no number skipped. |

<a id="section-233-json-editing-and-canonicalization"></a>

### Section 23.3 JSON editing and canonicalization

Use the parsed JSON path grammar from chapter 14. Bind a mutation path to a single location. Reject a wildcard or a multi-location selector before changing anything. Treat the replacement as a JSON value. For example the JSON number `2` and the JSON string `"2"` are different. A JSON null member still exists. For the four path editing functions only, SQL null in any required argument propagates SQL null. Merge functions follow the separate truth table below. Return a new JSON value and keep the input immutable.

| Function | Required behavior |
| --- | --- |
| `json_set(document,path,value)` | Replace an existing destination or add a missing member. |
| `json_insert(document,path,value)` | Add only an absent member. An existing member, including one with JSON null, is unchanged. |
| `json_replace(document,path,value)` | Change only an existing member or array position. A missing destination leaves the document unchanged. |
| `json_remove(document,path)` | Delete an existing member. Removing an array position shifts later positions left. A missing member has no effect. |
| `json_pretty(document)` | Indent nested values consistently. Reparse the output to the same value without losing long integer digits or changing string contents. |
| `json_normalize(document)` | Compact whitespace and sort object keys recursively by UTF-8 byte order, also inside arrays. Retain duplicate keys in relative order. Keep array positions and scalar values unchanged. |
| `json_strip_nulls(document)` | Remove JSON-null object members recursively. Retain JSON-null array elements and a null root. |
| `json_deep_merge(document,patch,...)` | Apply patches in argument order. Merge object children recursively. A JSON-null patch member preserves the old value and is skipped when absent. A JSON-null root patch preserves the document. When an object replaces a non-object, copy it including null members. Arrays replace as units. SQL NULL resets the accumulator. a subsequent patch replaces it. |
| `json_merge_patch_diff(before,after)` | Recursively emit changed or added values and use null for deleted keys. Omit equal object members. Replace changed arrays as units. Outside the two-object case return after, even for identical scalar or array roots. SQL NULL before returns after. SQL NULL after returns SQL NULL. An object-member assignment of JSON null cannot in general be encoded as a merge-patch operation. Expose that limitation and use an explicit set operation when preservation is required. |

**Target compatibility policy.** A root set or replace replaces the entire document. root insert is unchanged. Root removal returns SQL null. Set and insert create missing object and array parents according to the next path leg. Newly created arrays permit index zero or append only. Sparse indexes are no-ops with no partial parents. Traversal through existing scalar, JSON null or incompatible containers is a no-op. Replace and remove never create parents. Set and insert at array length append. replace and remove at length are no-ops. Validate escapes, depth, expanded byte count and element count before returning. The acceptance examples below fix these boundary choices.


**Path and value acceptance.** Editing accepts JSON Pointer escapes `~0` and `~1`, JSONPath and bare top-level keys. Empty path and `$` denote root. `/` denotes an empty key, whereas an empty quoted JSONPath key is invalid. Quoted names support escaped quotes and backslashes. `[-1]` and `[#-1]` address the last element. `[#]`, `[#-0]` and `/-` address append positions. Representable out-of-range indexes are no-ops. malformed paths, unrepresentable offsets and wildcards raise evaluation errors catchable by `TRY`. An unreachable `CASE` branch must not raise a constant path error. Malformed document and value JSON raise errors. Values are parsed JSON: `'2'` is numeric and `'"2"'` is a string. explicit `::JSON` also works.

| Expression | Exact result |
| --- | --- |
| `json_set('{}','$.a[0].b','1')` | `{"a":[{"b":1}]}` |
| `json_set('{}','$.a[2]','1')` | `{}` |
| `json_set('{"a":1}','$.a.b','2')` | `{"a":1}` |
| `json_insert('[1,2]','$[2]','3')` | `[1,2,3]` |
| `json_replace('[1,2]','$[#]','3')` | `[1,2]` |
| `json_remove('[1,2,3]','$[1]')` | `[1,3]` |
| `json_deep_merge('42','{"a":null}')` | `{"a":null}` |
| `json_merge_patch_diff('42','42')` | `42` |
| `json_normalize('{"2":2,"10":10,"1":1}')` | `{"1":1,"10":10,"2":2}` |
| `json_array(json_normalize('[1]'))` | `[[1]]` |
| `json_array('[1]'::VARCHAR)` | `["[1]"]` |

**SQL NULL and JSON null truth table.** Let `D` be `'{"a":1}'` and `P` be `'{"b":2}'`. Results shown as null below are JSON null only when explicitly labeled.

| Expression or condition | Result |
| --- | --- |
| set/insert/replace with any SQL NULL argument, or remove with either SQL NULL argument | `SQL NULL` |
| `normalize(NULL)` and `strip_nulls(NULL)` | `SQL NULL` |
| `normalize('null')` and `strip_nulls('null')` | JSON null |
| `json_set(D,'$.a','null')` | `{"a":null}` |
| `json_insert('{"a":null}','$.a','2')` | `{"a":null}` |
| `json_deep_merge(D,'null')` | `{"a":1}` |
| `json_deep_merge(NULL,P)` | `{"b":2}` |
| `json_deep_merge(D,NULL)` and `json_deep_merge(NULL,NULL)` | `SQL NULL` |
| `json_deep_merge(D,NULL,P)` | `{"b":2}` |
| `json_merge_patch_diff(NULL,P)` | `{"b":2}` |
| `json_merge_patch_diff(D,NULL)` and `json_merge_patch_diff(NULL,NULL)` | `SQL NULL` |

Diff is a conditional inverse of merge patch, not deep merge. A new or changed object-member JSON null cannot round-trip: `json_merge_patch_diff('{"a":1}','{"a":null}')` emits `{"a":null}`, whose application deletes `a`. New objects containing null members have the same limitation. Unchanged null members may be omitted and preserved. Root JSON null remains a whole-value replacement. Normalization and stripping retain JSON logical type through materialization. Embedding their results in constructors embeds documents rather than quoted text. These are target compatibility contracts, separate from baseline implementation status.

### 23.4 Catalog utilities and resource lifecycle

| Entry | Semantics |
| --- | --- |
| `current_query_id()` | Expose a statement-scoped unsigned identifier shared by all operators in the same query. Correlate it with diagnostics. A subscription reevaluation has its own statement identity. |
| `get_block_size(database)` | Return the block size in bytes for the resolved attached database. Reject inaccessible catalogs. Distinguish a format without fixed blocks from a zero-byte block. |
| `get_type(expr)`, `make_type(name,...)` | Obtain a logical TYPE descriptor through binding, or construct one after validating precision, scale, length, child types and field names. Never execute a volatile expression merely to learn its type. |
| `in_search_path(db,schema)` | Resolve against the caller's effective search path, including the database qualification. Do not expose an unauthorized schema. |
| `getenv(name)` | Available only to an explicitly enabled shell. Deny credential variables and access from ordinary database sessions. |
| `query_table(name)`, `query_table(names[,by_name])` | Bind identifiers as catalog names. Combine multiple inputs with UNION ALL, optionally by name. Determine a single output schema at bind time and authorize every input. |
| `repeat_row(fields...,num_rows)` | Produce the supplied typed row the requested number of times. Preserve output column names even at zero rows. Reject negative counts and check cancellation while producing batches. |
| `sql_tokenize(sql)` | Return the start byte offset, token category and original spelling of each token. Offsets refer to UTF-8 bytes. This operation must not execute the statement. |
| `format_sql(sql)` | Render parsed SQL with consistent indentation and quoting. Preserve literals, comments, precedence and statement boundaries. The formatted form must rebind to an equivalent plan. |

**Target external resource API.** Represent physical provisioning and catalog registration separately. `register_external_resource_type(name,...)` installs the trusted type descriptor and lifecycle callbacks. `create_external_resource(type,...)` creates or adopts a resource and returns an opaque handle. `register_external_resource(type,name,handle,...)` publishes a binding without triggering another allocation. `deregister_external_resource(name)` removes only the binding. `destroy_external_resource(deleter_function,payload)` invokes an authorized teardown binding for the underlying resource. The payload must be validated against the provider and owner. Never execute caller-provided code as a deleter.

For `sql_tokenize`, a single-quoted string has category `STRING_LITERAL`. A token following a multibyte scalar may have a larger byte offset than its .NET string index. Use the offset map in the scanner when formatting diagnostics. The `REVERSE_SORT` suffix selects reverse-order list and array sorting, not a reversal of the unsorted source.

A failed registration after provisioning must produce an actionable cleanup record. Retrying cleanup checks the same resource generation and operation ID. A stale registration must not destroy a replacement resource. Report whether rollback restored the catalog, released the external resource, or left remediation pending. Require explicit approval in the host policy for irreversible teardown.

### 23.5 Cross-family acceptance

- **EXTRA-01** `levenshtein('ab','ba')` returns 2 and `damerau_levenshtein('ab','ba')` returns 1. Compare a supplementary Unicode scalar against another supplementary scalar as one position.
- **EXTRA-02** Changing the leftmost bit of `001` to one produces `101`. Searching the result for `01` gives 2. Reading logical position 3 raises a bounds error.
- **EXTRA-03** For an enum declared in the order red, blue, green, code blue as 1 and return blue, green for the inclusive range beginning at blue with no upper boundary.
- **EXTRA-04** For `{"a":null,"b":[null,{"x":null}]}`, stripping nulls yields `{"b":[null,{}]}`. Inserting at `$.a` leaves the original untouched. Replacing at that path with the numeric value 3 sets it to 3.
- **EXTRA-05** Average `DECIMAL(4,2)` values 1.00 and 1.01 to obtain 1.00 under half-even rounding. Averaging 1.01 and 1.02 yields 1.02.
- **EXTRA-06** Revoke access to the last table in a `query_table` list. Binding must fail before the first table yields a row. A display-only tokenization of the same query still has no data access.

## Chapter 24 Build, distribution and release acceptance

### 24.1 Reproducible inputs

**Baseline.** `Directory.Build.props` sets `net10.0;net11.0`, nullable annotations, implicit imports, XML documentation and analyzer references. It enables the runtime async feature for .NET 11. `Directory.Packages.props` centrally versions dependencies. The test executable uses TUnit and Microsoft code coverage. `scripts/VerifyCoverage.cs` and `scripts/CoverageGate.cs` check the library reports. `.github/workflows/verify.yml` runs 12 verification jobs: six hosted Windows, Linux and macOS x64 and Arm64 configurations, each on both target frameworks.

**Target.** Store the commit, SDK and runtime versions, package graph and hashes, runtime identifier, compiler options, source generator versions and packaging version with each candidate. Package consumers must not inherit development analyzers, benchmark dependencies or test frameworks. A change to a platform flag requires verification of both compiled paths. Use only the central 5.6.2 versions of StyleSharp.Analyzers, PerformanceSharp.Analyzers and SecuritySharp.Analyzers for this qualification baseline. Fix actionable findings in source. A pragma, global suppression, analyzer exclusion or omitted coverage class cannot substitute for a correction.

A portable checkout must include the complete build graph. Use file-based C# tools runnable by `dotnet run` for repository automation. CLI examples below assume an installed SDK that supports both targets, runtimes for managed tests and the native toolchain for the host. From a clean solution directory run the full sequence for each target, replacing `net10.0` consistently with `net11.0` on the second pass.

```sh
dotnet build ReactiveDB.slnx -c Release -warnaserror
dotnet run --no-build --project tests/ReactiveDB.Tests -c Release -f net10.0 -- --coverage --coverage-output-format cobertura --coverage-output coverage.xml
dotnet run --file scripts/VerifyCoverage.cs -- tests/ReactiveDB.Tests/bin/Release/net10.0/TestResults/coverage.xml
dotnet run --file scripts/TestCoverageGate.cs
dotnet run --file scripts/TestPackageConsumer.cs -- net10.0
dotnet run --no-build --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter "*ParquetWriteBenchmarks*"
```

Require the process status, completed test count and report provenance for each invocation. Stale output cannot qualify a failed run. For a debugging run keep the original failure artifact, identify a reproducible cause and rerun all affected targets after fixing it.

### 24.2 Verification layers

| Layer | Input and method | Required evidence |
| --- | --- | --- |
| Public surface | Generate a versioned API inventory per framework. Compare symbols, nullability, generic constraints, enum values, optional defaults and exception contracts with the accepted release. | Reviewed compatibility diff and compiled consumer examples. Removing or changing a shipped signature requires an explicit version and migration decision. |
| Unit and semantic | TUnit with TUnit assertions, deterministic clocks and seeded generators. Cover valid values, boundaries, empty, null, overflow, malformed inputs and cancellation. | No failed or unexpectedly skipped tests. Exact line and branch counts for each instrumented assembly. |
| Conformance | Run a machine-readable inventory of syntax, functions, overloads, result types, observable errors and settings. Capture both empty and nonempty schemas. | Link every supported case to a semantic test and every missing case to an open task. An undocumented unsupported path is a failed inventory item. |
| Differential execution | Compare a simple reference evaluation and optimized execution over identical snapshots. Force sequential, indexed, parallel, vector and external-memory paths. | Compare types, null masks, multiplicities, ordering where required, numeric error bounds and error categories. Retain counterexamples. |
| Storage and recovery | Use retained read-only fixtures, fault injection, abrupt child-process termination, checkpoint interruption and machine-level durability experiments. | Acknowledged commit identities, recovered versions, schema and row checksums, orphan handling and an explanation of the storage guarantees exercised. |
| Reactive and concurrent | Use barriers for pre-commit, publication, cancellation and disposal. Vary producer and consumer speed. | A recorded legal serialization or the specified conflict, complete versions, bounded retention and no callbacks after the agreed disposal boundary. |
| Portability | Build and install a package, publish a trimmed Native AOT consumer, then run it with no source-tree references. | Successful managed and native execution for every claimed runtime, including source-generated serialization. No trimming, analyzer or AOT warnings. |
| Release | Build from the approved commit, sign, verify, install the signed artifact, then publish the verified bytes. | Artifact hashes, signature and symbol reports, deployment record, support matrix, rollback instructions and release notes. |

**Coverage rule.** The current repository gate concerns the ReactiveDB library. Require covered lines to equal executable lines and covered branches to equal instrumented branches for each target, including each individual conditional outcome. A report rounded to 100% can contain uncovered code. Reject missing reports, empty denominators for a nonempty library, inconsistent totals and missing expected modules. Check through the MTP test tooling and the independent repository verifier. For code outside the library, add direct automated exercise of executable tools, adapters and failure paths and measure their coverage separately. Record any scope the instrumentation cannot establish. A passing library report alone cannot establish the all-code objective.

### 24.3 Performance and capacity methodology

Each workload records a dataset recipe, generator seed, schema, order and skew, cardinality, null and duplicate fractions, selected rows, value widths, key distribution, cache state, concurrency, memory allowance and durability mode. Capture machine, runtime and power policy. Record baseline and candidate on the same system. Include setup costs when measuring startup or ingestion. Keep setup outside kernel measurements and retain a consumed result so lazy enumeration cannot invalidate the experiment.

| Workload | Measurements and correctness oracle |
| --- | --- |
| Point and range reads | Time to first row and to last row, rows and bytes scanned, page faults, allocations and exact matched key set. Include missing keys and a nonselective case. |
| Appends, updates and deletes | Single-operation and batch throughput, p50/p95/p99 commit latency, conflicts, bytes written, journal amplification and checksum of the committed rows. |
| Analytical operators | Filter, projection, hash and ordered aggregation, inner and outer join, top-k, complete sort, recursive query and window over small and spilling partitions. Compare exact results with the reference evaluator. |
| Interchange | Flat and nested data, narrow and wide rows, repeated and unique strings, null runs, malformed records and supported codecs. Measure bytes per second, retained bytes, compression ratio and schema fidelity. |
| Watches | Initial delivery, time from publication to subscriber, coalesced versions, pending work and cancellation latency. Use idle, fast and stalled consumers together. |
| Recovery and backup | Vary checkpoint size, journal length, number of tables and time since the previous checkpoint. Measure reopen latency, time to first query, maximum resident set, verification cost and restored identity. |
| Native startup | Cold process start, time to first committed write, binary size, peak memory, repeated warm calls and behavior without dynamic compilation. |

Use BenchmarkDotNet to compare alternative algorithms and allocation strategies. Include a scalar or previous implementation, several input sizes, warm-up and measured iterations, error distributions, allocation counts and collection counts. Use isolated processes for release qualification. A short in-process benchmark can detect a broken measurement. It cannot justify a release speed guarantee. Select an implementation on repeatable evidence without trading away correct null handling, precision, cancellation or isolation.

**Proposed qualification protocol.** Use powers of two on both sides of page, vector and batch boundaries. Also use at least one workload larger than the allowed resident memory. Run an extended mixed workload through several checkpoint and reclamation cycles. Hold a snapshot, stall a subscriber and introduce writer contention, then release each pressure source in turn. Plot live managed bytes, process memory, retained generations, file sizes, handles, thread-pool delays and queue depth over time. Verify ordinary operations resume after pressure subsides. Sample end-to-end latency independently of completed requests so stalls remain visible.

Before a release, the product owner and implementers must agree on per-workload latency, throughput, allocation, growth and recovery limits for each supported profile. Store the numbers with a reference machine and workload revision. Fail a comparison when a measured bound is exceeded beyond the agreed statistical tolerance, a correctness oracle changes, a bound cannot be measured or retained resources grow without an explained owner. Do not infer numerical service levels from development hardware.

**Agreed CI limits.** The product owner agreed the relative limits enforced by the [CI performance gate](docs/end-to-end-benchmarks.md#ci-performance-gate) for every gated workload: fail when median elapsed time per operation is more than 15% above `main`, or median allocated bytes per operation are more than 10% above `main`, measured on the same runner. These limits close R20. Absolute per-profile release limits remain part of release acceptance (R25).

### 24.4 Packaging and supply chain

**Baseline.** A PR invokes the verification workflow. The push trigger is restricted to `main`, avoiding a second branch build for each PR update. The manually dispatched [BuildDeploy workflow](.github/workflows/BuildDeploy.yml) accepts a source reference, version bump, channel and verification-only switch. Verification-only is the default. The workflow includes a SafeSign signing stage, signature verification and separate publication jobs.

**Target release sequence**

1. Resolve a single immutable commit and version before building. Validate the channel, prevent accidental replacement of an existing package and record the source revision in the package metadata. All platform jobs must use that revision.
2. Run the matrix in section 24.1. Pack the library and portable symbols. Reject missing or extra target assets, wrong assembly identities, stale package paths or mismatched symbols. Confirm the package icon, readme, license and dependency declarations.
3. In a protected signing job, use SafeSign to sign both embedded framework assemblies and then the containing NuGet package. Obtain a trusted timestamp. Never expose signing credentials to a pull request, client log, diagnostic dump or artifact.
4. Independently verify the exact signed package, both embedded assemblies, certificate chain, timestamp, expected publisher identity and symbol match. Record hashes after signing. Generate a dependency inventory, license review and provenance record tied to those hashes. Never rebuild or repackage during promotion.
5. Install the signed package from an isolated feed into a clean consumer with an empty package cache. Verify the resolved source, version and package bytes. Run the native consumer on both frameworks. This is an additional requirement beyond building a fresh local package for a smoke test.
6. In verification-only mode stop before any registry write, tag creation or public release. For publication use the approved trusted-publishing identity, push the verified package and symbols, confirm registry availability and compare the installed package with the signed candidate under the registry's documented signing transformations.
7. Tag the tested source revision. Publish version-specific support, compatibility, migration and recovery notes, hashes and known limitations. On partial publication record the completed steps. Retry an idempotent step only after confirming the existing artifact identity. Handle an invalid published artifact by notifying consumers, withdrawing availability where supported and issuing a corrected version.

### 24.5 Acceptance

- **BUILD-01** Change one branch counter to leave one missed outcome while the displayed percentage still rounds to 100. The gate must reject the report on both targets.
- **BUILD-02** Introduce a package with the right ID but the wrong dependency graph or only one framework asset. Verification must fail before signing or publication.
- **BUILD-03** Tamper independently with a signed assembly and the package envelope. Both attempts must be rejected. The verification-only rehearsal must create no public release.
- **BUILD-04** Replay a sustained test while pinning a snapshot. Account for additional storage while pinned and demonstrate reclamation after release. Verify consistency of recovered data and watches at the end of the test. See the [Native AOT capacity soak](docs/capacity-soak.md) for the fixed-cardinality qualification profile and results.
- **BUILD-05** Attempt a release where a required OS job or one install test has no result. The release remains ineligible for promotion.

## Chapter 25 Conformance inventory and delivery order

### 25.1 From requirement to test

Give each public method, operator, SQL production, overload, setting, extension capability and interchange variant a stable inventory key. Preserve aliases as searchable entries that refer to the same behavior. Changes to syntax, default settings, wire representation or result semantics require a versioned entry. A matching name alone is insufficient. The inventory must distinguish parsing, binding, successful execution, failure behavior, durability where applicable and performance qualification.

Each record includes the owning chapter, feature and aliases, accepted argument types and syntax, result schema, null and empty-input rules, determinism, required privileges, execution surfaces, version of introduction, incompatible behavior, test identifiers and recorded evidence. Include expected SQL error class and the commit or rollback boundary. For a feature that cannot run in a given profile, record the capability diagnostic and the test for it. Mark an untested record unverified. Never turn an unknown result into an expected failure simply to make a suite pass.

**Proposed record example**

```json
{
  "id": "sql.aggregate.count.column",
  "chapter": "15",
  "input": "SELECT count(x) AS n FROM (VALUES (1), (NULL), (1)) AS t(x)",
  "columns": [{"name": "n", "nullable": false}],
  "rows": [[2]],
  "ordered": true,
  "emptyInput": [[0]],
  "negativeCase": "unknown column fails during binding",
  "effects": "read only",
  "profiles": ["memory", "file", "aot"],
  "evidence": []
}
```

In an executable record pin the exact result type for the selected compatibility profile as well. Compare decimal coefficients and scales, floating values with explicitly documented error bounds, timestamp instants and zone interpretation, and binary data byte for byte. Distinguish null, NaN and missing fields. Match unordered results as multisets so duplicates count. Capture the plan, seed, engine options and minimal input whenever a comparison fails.

### 25.2 Decisions shared across chapters

| Decision | Rule to implement and verify |
| --- | --- |
| Snapshot identity | Combine database identity with commit identity for persistent lineage. A local version alone is meaningful only inside its database. A restored copy starts an independent writer history before new writes are accepted. |
| Transaction overlap | Preserve the baseline whole-catalog stale-writer check until a finer validation scheme proves key, index, schema and dependency safety. Do not rerun a caller callback implicitly. |
| Multiple files | Bind read dependencies for each attachment. Reject a second persistent write participant before effects unless the chosen deployment provides a recoverable multi-participant coordinator. |
| Cross-session defaults | Capture time zone, search path, collation, order defaults, compatibility mode and resource policy for a statement. A change in a second session cannot alter a running operator. Reauthorize when required by revocation. |
| Numeric compatibility | Retain the baseline behavior for applications selecting legacy semantics. In the target arithmetic profile exact division or remainder by zero through `//` or `%` is an error. `TRY` can convert eligible row errors to null. Persist the profile with any persisted expression affected by this change. |
| Query results | The schema owns column order and identity. A string-keyed row projection requires unambiguous output names. A provider exposing duplicate names must retain ordinal access. Report a collision or apply its documented deduplication policy before streaming rows. |
| Observability | Watch delivery identifies a complete version, including for an empty result. State coalescing cannot be used for a lossless audit feed. Resynchronization must be explicit when retained history ends. |
| Capability limits | Validation of an unsupported type, file, codec or extension must fail before publishing a partial object. A partial row stream can end with an error. Never convert that termination into a successful truncated result. |

### 25.3 Implementation dependencies

1. Establish stable logical types, comparison, type descriptors, row ownership and cancellation. Use chapters 01, 02, 05 and 10 to define shared interfaces. Give scalar reference tests priority over specialized kernels.
2. Establish transaction state, stable identifiers, schema changes, replay, recovery fixtures and format negotiation. Complete crash and migration procedures before changing the default on-disk writer. Keep a legacy reader throughout the supported migration window.
3. Bind the SQL inventory and build reference execution for relational operators. Implement functions from the catalogs with shared null, coercion, precision and ordering semantics. Require consistent metadata for empty relations and nested types.
4. Add physical alternatives behind the same bound plan, including indexed and vectorized execution. Retain a reference mode for differential testing. Verify cancellation and memory reclamation with forced spill and concurrent writes.
5. Integrate external formats, static extensions and optional host profiles under the same capability and resource rules. Validate using independently produced files and consumers. Verify the packaged result rather than relying on project references.
6. Qualify the declared platforms, rehearse signing and recovery, publish measured limits and resolve all remaining inventory gaps. Update the support statement only after the release evidence is available.

### 25.4 Release-blocker traceability

This map assigns responsibilities to chapters. The [production readiness checklist](docs/ProductionReadiness.md) remains the live record. A document change cannot close an implementation blocker.

| Readiness ID | Chapters | Evidence needed for sign-off |
| --- | --- | --- |
| R07 | 03, 04, 24 | Per-platform stable-storage contract, process interruption and machine power-loss trials with acknowledged versions. |
| R08 | 04, 10, 17, 18 | Legacy fixtures, future-version rejection, interruption at every migration phase and rollback protection. |
| R12 | 19, 22, 24 | Runtime-specific builds, persistence, recovery, real Native AOT consumers and a published support matrix. |
| R13 | 01–03, 10, 19, 22 | Public API diff, packaged examples and explicit ownership, nullability and exception contracts. |
| R14 | 05–09, 15, 20, 23 | Complete grammar and statement inventory with schema, effect, result and error comparisons. |
| R15 | 10–15, 23 | Every function and conversion, aliases, empty inputs, nulls, overflow and persistence round trips. |
| R16 | 04, 16 | Real page allocation and reclamation, checksums, large files, reader retention, checkpointing and recovery. |
| R17 | 08, 09, 16, 20 | Reproducible plans, optimizer evidence, statistics freshness, equivalent results and measured resource bounds. |
| R18 | 10–16 | Kernel coverage by type and operation, scalar equivalence, tails, null masks, cancellation and allocation evidence. |
| R19 | 17–19, 21–23 | Import, export, formats, UDF and connector inventories with independent interoperability, malformed-input and platform tests. |
| R20 | 16, 24 | Versioned workload recipes, accepted performance budgets and measured candidate comparisons. |
| R21 | 02–04, 16, 24 | Extended mixed-workload traces with stable retention, resource recovery and documented capacity limits. |
| R22 | 05, 17–23 | Threat review, authorization and parser fuzz results, dependency assessment and security reporting policy. |
| R23 | 22, 24 | A signed release rehearsal, verified identities, exact artifact installation and reproducible provenance. |
| R24 | 02–04, 16, 20 | Tested backup, restore, integrity, diagnosis and upgrade runbooks with redacted diagnostics. |
| R25 | All | Independent replay on a clean checkout, versioned conformance inventory, known-limit review and approval of the exact distributable. |

A release report must name the tested commit and artifact hashes, support profile, completed inventory entries, outstanding gaps, failed or waived experiments, approving reviewers and recovery plan. A feature cannot be declared equivalent when the only evidence is a plan, an unexecuted test, a successful parse or a coverage percentage.
