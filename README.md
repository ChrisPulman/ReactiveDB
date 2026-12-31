<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="branding/ReactiveDB-wordmark-dark.svg">
    <source media="(prefers-color-scheme: light)" srcset="branding/ReactiveDB-wordmark-light.svg">
    <img src="branding/ReactiveDB-wordmark.svg" width="360" alt="ReactiveDB — Typed · Async · Reactive">
  </picture>
</p>

---

ReactiveDB is a pure C# database library for SQL and typed tables, asynchronous queries and reactive subscriptions on .NET 10 and .NET 11. Store data in memory or persist it in a `.dbrx` database file. Explicit column selectors and source-generated JSON metadata support Native AOT applications.

ReactiveDB is under active development. Review the query boundaries and persistence limits below before choosing it for an application.

Track the remaining release blockers in the [production readiness checklist](docs/ProductionReadiness.md). Tasks are removed as their acceptance evidence is verified in individual PRs.

![ReactiveDB workflow](branding/ReactiveDB-overview.svg)

[Explore ReactiveDB connectivity diagrams](docs/Connectivity.md) for local and networked applications, reactive subscriptions, links between sites, database attachments and file formats.

[Follow six factory data flows](docs/FactoryFlows.md) and [run the C# examples](docs/FactoryFlows.md#run-the-c-examples) to see local writes, live dashboards, two-way factory links and automatic reconnection without polling.

[Run Factory A, Factory B and central on separate computers](docs/FactorySites.md) with persistent storage, per-site certificates and LAN or internet configuration.

[Review the V1 expansion](docs/V1Expansion.md) for the opt-in paged column store, browser persistence, WebSocket links, offline synchronization and extended engine platform targets. The desktop application remains desktop-only.

[Subscribe to a remote query](docs/ReactiveLinks.md) over a V1 database link. Receive committed snapshots in multiple applications without polling, and restore subscriptions after a connection loss.

[Install](#installation) · [Quick start](#getting-started) · [Database files](#file-backed-databases) · [API guide](#api-guide) · [SQL examples](#more-sql-examples) · [Desktop application](#desktop-application)

## Installation

Use a .NET 10 or .NET 11 application on a [supported platform](docs/PlatformVerification.md#support-status). The releases so far are prereleases, so add `--prerelease`:

```sh
dotnet add package ReactiveDB --prerelease
```

Prereleases are for testing. APIs and file formats can still change, so keep a copy of your data. [Report problems and ideas](https://github.com/ChrisPulman/ReactiveDB/issues) with the version, the operating system and the steps that lead to the problem.

The verified matrix covers Ubuntu 26.04 LTS (x64 and Arm64), Windows Server 2025 (x64), Windows 11 25H2 (Arm64), and macOS 26 (x64 and Arm64). See [platform verification](docs/PlatformVerification.md) for the exact RIDs, exclusions, and the known upstream macOS Native AOT warning.

To build the current source, install the .NET 11 SDK and run this command from the repository root.

```sh
dotnet pack src/ReactiveDB -c Release -p:MinVerSkip=true -p:Version=0.1.0-local -o artifacts/packages
```

Then run the following in your application's directory, replacing the source path with the absolute directory containing the generated package.

```sh
dotnet add package ReactiveDB --version 0.1.0-local --no-restore
dotnet restore "-p:RestoreAdditionalProjectSources=/absolute/path/to/ReactiveDB/artifacts/packages"
```

Alternatively, reference `src/ReactiveDB/ReactiveDB.csproj` directly. The package includes dependencies on `ReactiveUI.Primitives` and `ReactiveUI.Primitives.Async`.

## Getting started

Create a console project with implicit usings enabled. The following file-backed example is a complete `Program.cs`. Run it with `dotnet run`.

### Create a database with SQL

```csharp example: inventory
using ReactiveDB;
using ReactiveUI.Primitives;

var token = CancellationToken.None;
await using var file = await DatabaseFile.OpenAsync("stock.dbrx", new DatabaseSchema(), token);
await file.ExecuteSqlAsync(
    "CREATE TABLE IF NOT EXISTS inventory " +
    "(id INTEGER PRIMARY KEY, product VARCHAR NOT NULL UNIQUE, " +
    "quantity INTEGER DEFAULT 0 CHECK (quantity >= 0))", token);

var add = file.ExecuteReturningSignal(
    "INSERT INTO inventory VALUES (1, 'Notebook', 3) " +
    "ON CONFLICT (id) DO UPDATE SET quantity = quantity + excluded.quantity " +
    "RETURNING product, quantity");
var changes = await add.CollectArrayAsync();
Console.WriteLine($"{changes[0]["product"]} = {changes[0]["quantity"]}");
```

The first run prints `Notebook = 3`. Run it again in the same directory to see `Notebook = 6`. ReactiveDB recovers the SQL schema and data from the file and its journal. Each subscription adds another three notebooks. The `UNIQUE` constraint prevents two IDs sharing a product name. `CHECK` rejects negative quantities. See [creating tables](docs/Queries.md#creating-tables) for composite keys, defaults and copying query results. Use [foreign keys](docs/Queries.md#foreign-keys) to prevent orders from referring to missing products.

### Generate keys on insert

Use a [sequence](docs/Queries.md#sequences) to assign a new key to each delivery. This example continues with the open inventory file. Each subscription inserts one row and returns its assigned key.

```csharp continue: inventory
await file.ExecuteSqlAsync("CREATE SEQUENCE IF NOT EXISTS delivery_ids", CancellationToken.None);
await file.ExecuteSqlAsync(
    "CREATE TABLE IF NOT EXISTS deliveries " +
    "(id BIGINT PRIMARY KEY DEFAULT nextval('delivery_ids'), product TEXT)",
    CancellationToken.None);
var deliveries = await file.ExecuteReturningSignal(
    "INSERT INTO deliveries (id, product) VALUES (DEFAULT, 'Notebook') RETURNING id").CollectArrayAsync();
Console.WriteLine(deliveries[0]["id"]);
```

Use [`DEFAULT` in an individual field](docs/Queries.md#using-column-defaults) to request its declared value. For example, `UPDATE inventory SET quantity = DEFAULT WHERE id = 1` resets the notebook quantity to zero.

To reserve several IDs in one transaction, subscribe to a sequence query. Each subscription advances the counter again, even if you never insert the reserved IDs.

```csharp continue: inventory
var reserve = file.ExecuteReturningSignal(
    "SELECT nextval('delivery_ids') AS id, i AS position FROM range(3) t(i)");
var reserved = await reserve.CollectArrayAsync();
```

### Save a query as a view

Append this code to the inventory example. The [view](docs/Queries.md#views) stores the query in `stock.dbrx`. Subscribing to the creation signal runs the statement. Each call to `file.Current.QuerySql` reads a fresh snapshot.

```csharp continue: inventory
var define = file.ExecuteSqlSignal(
    "CREATE VIEW IF NOT EXISTS low_stock AS " +
    "SELECT product, quantity FROM inventory WHERE quantity < 5");
await define.CollectArrayAsync();
var low = await file.Current.QuerySql("SELECT * FROM low_stock", token)
    .ToSignal().CollectArrayAsync();
Console.WriteLine($"Low stock items = {low.Length}");
```

Starting with a new file, the first run reports one low-stock item. The second run reports zero because the notebook quantity has reached six.

### Inspect a database

Use the same snapshot to list tables and views, then inspect the inventory columns. These queries read the catalog without scanning the stored inventory rows.

Use [`SHOW ALL TABLES`](docs/ShowCatalog.md) for column names and types across all relations. `SHOW DATABASES` lists available databases, and `SHOW TABLES FROM main` lists names in the main schema. User schemas, `USE`, temporary tables and SQL macros are described in [Schemas](docs/Schemas.md).

```csharp continue: inventory
var catalog = file.Current;
var names = await catalog.QuerySql("SHOW TABLES", token).ToSignal().CollectArrayAsync();
foreach (var entry in names)
{
    Console.WriteLine(entry["name"]);
}

await foreach (var column in catalog.QuerySql("DESCRIBE inventory", token))
{
    Console.WriteLine($"{column["column_name"]}  {column["column_type"]}");
}
```

Query [`information_schema`](docs/Queries.md#catalog-metadata) to filter by table, inspect keys and relationships, or read sequence state without advancing the counter.

Use [`SUMMARIZE inventory`](docs/Summarize.md) to inspect each column’s range, estimated distinct count, quartiles and percentage of missing values. You can also profile a filtered query.

To browse all columns, start with [`FROM inventory LIMIT 10`](docs/Queries.md#starting-with-from). To pick columns, use `FROM inventory SELECT id, quantity WHERE quantity > 0`.

### Read and write typed rows

Start a new `Program.cs` with this example. Append the catalog and SQL write examples in order to continue working with the same data. The later file and CSV examples are independent.

```csharp example: typed-sales
using ReactiveDB;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Async;

var orders = new Table<int, (int Id, string Region, decimal Total)>(row => row.Id);
await orders.InsertAsync([(1, "East", 12m), (2, "West", 8m), (3, "East", 10m)]);

var totals = orders.ReadAsync()
    .AggregateBy(row => row.Region, _ => 0m, (sum, row) => sum + row.Total);
var result = await totals.ToSignal().CollectArrayAsync();

var large = new Table<int, (int Id, string Region, decimal Total)>(row => row.Id);
var write = orders.ReadAsync().Where(row => row.Total >= 10m).InsertInto(large);
await write.AsSignal().CollectArrayAsync();
```

Each subscription to `InsertInto` attempts a fresh atomic batch. A duplicate key rejects the entire insert. Use `InsertFromAsync` for direct asynchronous ingestion, `UpsertAsync` for replacement by key, `UpdateAsync` for atomic transformations (including primary key swaps) and `DeleteAsync` for predicate deletion. Finite input streams are buffered before commit. In-memory operations may complete synchronously on the calling thread.

`ReadAsync()` captures a snapshot at call time. Its row order is unspecified. Use immutable keys and rows. Values are shared by reference and never deep-copied. `Current.Rows` provides a key lookup. A table uses optimistic atomic publication within a single process. Multiple writers can prepare changes concurrently. A writer retries when another commit wins, so key selectors and predicates must be pure and input collections must remain stable during writes.

`WatchAsync()` yields the initial snapshot and the latest version after a change. Slow observers can skip intermediate versions. Cancel or dispose the enumerator to stop. Use `ToSignal()` for an observable, or `ForEachSignal` to await callbacks sequentially.

### Attach another database

Use a connection to query a primary database and attached databases together. This complete in-memory example creates a writable attachment and reads its table by alias:

```csharp
using ReactiveDB;

var token = CancellationToken.None;
var primary = new Database();
await using var connection = new DatabaseConnection(primary);
await connection.ExecuteSqlAsync("ATTACH ':memory:' AS scratch", token);
await connection.ExecuteSqlAsync("CREATE TABLE scratch.items (id INTEGER PRIMARY KEY, name TEXT)", token);
await connection.ExecuteSqlAsync("INSERT INTO scratch.items VALUES (1, 'Notebook')", token);

await foreach (var row in connection.QuerySql("SELECT name FROM scratch.items", token))
{
    Console.WriteLine(row["name"]);
}

await connection.DetachAsync("scratch", token);
```

Unqualified names initially refer to the primary database. Run `USE warehouse` or `USE warehouse.reporting` through the connection to switch catalogs or schemas. Run `USE reactivedb` to return to the primary catalog. You can also qualify tables and views as `alias.table` or `alias.schema.table`. A connection can inspect attachments with `SHOW DATABASES`, `SHOW ALL TABLES`, `SHOW SCHEMAS FROM alias`, `SHOW TABLES FROM alias.schema`, and `DESCRIBE alias.schema.table`. An attachment alias takes precedence over a same-named primary schema; qualify that primary schema with `reactivedb`. Attachments are writable by default. Use `READ_ONLY` when attaching a file to reject writes, or `READ_WRITE` to state writable access explicitly. File attachments require an attachment root configured on the connection, and paths must stay within that root. See [attached databases](docs/Attachments.md) for permissions, ownership, SQL syntax and cross-database queries.

### Catalog and transactions

Define column selectors once when creating a named table. These selectors keep query binding free of reflection. This example uses the `orders` table above.

```csharp continue: typed-sales
var db = new Database();
var sales = new TableDefinition<int, (int Id, string Region, decimal Total)>(
    "sales", static row => row.Id)
    .WithKeyColumn("id", static row => row.Id)
    .WithColumn("region", static row => row.Region)
    .WithColumn("amount", static row => row.Total)
    .WithRowFactory(static values =>
        ((int)values["id"]!, (string)values["region"]!, (decimal)values["amount"]!));

await db.WriteAsync(async (tx, token) =>
{
    await tx.Create(sales).InsertFromAsync(orders.ReadAsync(token), token);
}, CancellationToken.None);

var snapshot = db.Current;
var report = snapshot.QuerySql(
    "SELECT region, SUM(amount) AS revenue FROM sales GROUP BY region ORDER BY revenue DESC",
    CancellationToken.None);
var revenue = await report.ToSignal().CollectArrayAsync();
foreach (var row in revenue)
{
    Console.WriteLine($"{row["region"]} = {row["revenue"]}");
}
```

The result contains East with 22 and West with 8. Use `tx.Open(sales)` for further writes and `tx.Drop("sales")` to remove a table. A transaction sees its own staged writes. Await all of its operations before returning. The callback runs once and commits on successful return. An exception, cancellation before publication, or a competing catalog commit aborts the transaction. The conflict check spans the entire database, including transactions modifying different tables. A callback's external side effects cannot be rolled back.

`db.Current` pins one committed version across multiple reads. `snapshot.Open(sales)` returns a detached table sharing an immutable index. Mutations to a detached or previously staged table do not change the catalog. Use `db.WatchAsync(token)` for committed snapshots. A watcher can skip intermediate commits.

### SQL writes and reactive subscriptions

Continue with the same `db`. The row factory above converts named SQL values into a typed row. Each call to `ExecuteSqlAsync` commits one statement and returns the affected row count.

```csharp continue: typed-sales
var inserted = await db.ExecuteSqlAsync(
    "INSERT INTO sales (id, region, amount) VALUES (4, 'West', 15.50)",
    CancellationToken.None);
var raise = db.ExecuteSqlSignal("UPDATE sales SET amount = amount + 1 WHERE id = 4");
var counts = await raise.CollectArrayAsync();
Console.WriteLine($"Inserted {inserted}, updated {counts[0]}");
Console.WriteLine(db.Current.Open(sales).Current.Rows[4].Total); // 16.50
```

Creating the signal leaves the database unchanged. Each subscription runs the statement again, so subscribing twice adds two to the amount. The earlier `snapshot` still shows the original three orders. For an atomic group of statements, call `tx.ExecuteSqlAsync` inside `db.WriteAsync` and await each call in order.

Use [`WriteWithRetryAsync`](docs/WriteRetries.md) on a database or file handle when a write can safely run again after another client commits first. Set the attempt count, delay and timeout explicitly. Keep external side effects outside the callback. Ordinary `WriteAsync` runs the callback at most once.

To keep the larger amount when an order already exists, use `ON CONFLICT`. The following statement compares the proposed amount with the stored amount. Running it twice returns one affected row the first time and zero the second.

```csharp continue: typed-sales
var changed = await db.ExecuteSqlAsync(
    "INSERT INTO sales VALUES (4, 'West', 18.50) " +
    "ON CONFLICT (id) DO UPDATE SET amount = excluded.amount " +
    "WHERE excluded.amount > sales.amount",
    CancellationToken.None);
Console.WriteLine(changed);
```

### Use a named query in a write

A [common table expression](docs/Queries.md#named-queries-in-writes) gives a query a name for one statement. Here the update adds a credit only to sales with a matching ID. Each subscription applies the credits again.

```csharp continue: typed-sales
var credits = db.ExecuteReturningSignal("""
    WITH adjustments(id, credit) AS (VALUES (1, 2.50), (2, 1.25))
    UPDATE sales AS t SET amount = t.amount + a.credit
    FROM adjustments AS a
    WHERE t.id = a.id
    RETURNING id, amount
    """);
var credited = await credits.CollectArrayAsync();
```

### Apply a batch of changes

Use [`MERGE INTO`](docs/Queries.md#merging-rows) to update existing sales and insert missing ones in one transaction. The signal emits one result per changed row when you subscribe.

```csharp continue: typed-sales
var applied = await db.ExecuteReturningSignal("""
    MERGE INTO sales AS t
    USING (VALUES (1, 'East', 21.50), (5, 'West', 9.25)) AS s(id, region, amount)
    USING (id)
    WHEN MATCHED THEN UPDATE SET amount = s.amount
    WHEN NOT MATCHED THEN INSERT BY NAME
    RETURNING merge_action, id, amount
    """).CollectArrayAsync();

foreach (var row in applied)
{
    Console.WriteLine($"{row["merge_action"]} sale {row["id"]} = {row["amount"]}");
}
```

### Get the rows changed by a write

Use [`UPDATE … FROM` and `DELETE … USING`](docs/Queries.md#joining-a-write-to-another-source) to change rows using another table or query. For example, apply a set of adjustments and collect the revised amounts in one subscription.

```csharp continue: typed-sales
var revised = await db.ExecuteReturningSignal(
    "UPDATE sales AS t SET amount = t.amount + s.delta " +
    "FROM (VALUES (1, 2), (2, 5)) AS s(id, delta) " +
    "WHERE t.id = s.id RETURNING id, amount").CollectArrayAsync();
```

Use `RETURNING` to read values from the same operation. This example updates order 4 and then subscribes to a delete that emits the removed order.

```csharp continue: typed-sales
var updated = await db.ExecuteReturningAsync(
    "UPDATE sales SET amount = amount + 1 WHERE id = 4 RETURNING id, amount AS total",
    CancellationToken.None);
Console.WriteLine(updated[0]["total"]); // 19.50 after the conflict example

var remove = db.ExecuteReturningSignal("DELETE FROM sales WHERE id = 4 RETURNING *");
var removed = await remove.CollectArrayAsync();
Console.WriteLine(removed[0]["region"]); // West
```

The signal runs the statement once per subscription. A second subscription here would emit no rows because the order has already been deleted. Results are buffered before publication. Use `ExecuteSqlAsync` without a `RETURNING` clause when you only need a count.

## Concurrent telemetry and local caching

Share one [IoT ingestion queue](docs/iot-ingestion.md) across producers writing to a typed table. Configure capacity, maximum rows per batch and collection time. Await each insert to learn whether its batch committed. A duplicate key fails the whole batch. Writers outside the queue can still encounter transaction conflicts.

For repeated reads, bind a [local table cache](docs/LocalTableCache.md) to the database, open file or a fixed snapshot. Set limits for retained versions and rows. Database-bound reads follow committed changes while a pinned snapshot continues to show its original rows. Cached data stays in memory.

## File-backed databases

A new path such as `numbers` becomes `numbers.dbrx`. Existing extensionless databases and explicit filenames keep their original names. Use `DatabaseFile.FileExtension` when building file picker filters. The following example is a separate complete console program.

`DatabaseFile.OpenAsync` returns a handle that owns an exclusive sidecar lock. Use `await using` to release it before reopening the file. The typed schema uses source-generated JSON metadata for the stored row array. SQL rows expose nullable `object?` values; a projected SQL `NULL` is represented by `null`.

`DatabaseFile` exposes the same snapshot, transaction and watch operations as `Database`. Tables created with SQL store their own declarations. Register each C# table created with `tx.Create` using its primary key selector, optional SQL column bindings and source-generated JSON array metadata. Registering a definition makes it available for recovery. A transaction must still create the actual table.

```csharp
using ReactiveDB;
using ReactiveUI.Primitives.Async;
using System.Text.Json.Serialization;

var numbers = new TableDefinition<int, int>("numbers", static x => x)
    .WithColumn("id", static x => x);
var schema = new DatabaseSchema().Register(numbers, FileJson.Default.Int32Array);
await using var file = await DatabaseFile.OpenAsync("numbers.dbrx", schema, CancellationToken.None);
if (file.Current.Version == 0)
{
    await file.WriteAsync(async (tx, token) =>
    {
        await tx.Create(numbers).InsertAsync([1, 2, 3], token);
    }, CancellationToken.None);
}

var query = file.Current.QuerySql("SELECT SUM(id) AS total FROM numbers", CancellationToken.None);
var result = await query.SingleAsync();
Console.WriteLine(result["total"]); // 6

[JsonSerializable(typeof(int[]))]
internal sealed partial class FileJson : JsonSerializerContext;
```

A new database creates its checkpoint on the first successful write. Open handles hold an exclusive sibling `.lock` file. The empty lock file can remain after close. Share a single open database across concurrent callers. Dispose it before another process opens it. Closing completes pending watches. Table and database versions, empty tables and drops survive reopening. Keep the definitions, key selectors and serialization settings consistent between sessions. The file does not store executable mappings.

Subsequent commits write one checksummed segment per transaction to a sibling `.wal` directory. For existing tables, segments contain changed rows and the original rows for deleted keys. Newly created or replaced tables are written in full. The writer stages data with write-through enabled, checks for a conflicting commit, then renames the file before notifying readers. Recovery checks SHA-256 digests, version continuity and parent commit identities. These checks detect accidental damage and mixed histories. They cannot authenticate data or detect removal of the entire tail of a journal.

For a packed desktop index, see the [client cache guide](docs/ClientCache.md) for atomic page updates, consistent reads and subscription lifetimes.

Call `await file.CheckpointAsync(CancellationToken.None);` periodically to consolidate a snapshot and prune covered segments. Concurrent commits beyond the snapshot remain available for replay. Closing alone leaves the journal in place. For a backup, pause writes, checkpoint, close and copy the database file. If you skip compaction, copy both the closed database file and its matching `.wal` directory together.

The catalog stays in memory. Recovery buffers one file at a time, and compaction buffers a complete checkpoint. ReactiveDB uses its own UTF-8 JSON formats with SHA-256 prefixes. It reads legacy `ReactiveDB/1` checkpoints and writes `ReactiveDB/Checkpoint2` checkpoints and `ReactiveDB/WAL1` segments. Older builds cannot replay these segments. A successful file-backed commit, checkpoint, backup or restore is durably acknowledged: the file and its directory entry were flushed to stable storage before the call returned. The guarantee assumes a local filesystem and storage that honour flushes; see the [persistence durability contract](docs/durability.md) for platform guarantees, limitations and power-loss evidence.

Use the [query guide](docs/Queries.md) for expressions, joins, grouping, sorting, set operations and limits.

## Parquet imports

Use `table.InsertParquetAsync` for full records or `table.InsertParquetByFieldIdAsync` for selected fields. Both accept a seekable stream, a `ParquetReadLimits` instance and a typed row projector. A failed read or projection leaves the table unchanged. The [telemetry example](docs/parquet-atomic-import.md) shows how to skip unused payloads, preserve aliases across schema renames and set independent limits for file bytes, rows, physical values and decoded bytes.

## Excel workbooks

Install `ReactiveDB.Excel` to stream XLSX rows with `ExcelWorkbook.ReadAsync` and export a worksheet with `ExcelWorkbook.WriteAsync`. See [Excel interchange](docs/ExcelInterchange.md) for examples, data types and workbook limits.

## ORC files

Install `ReactiveDB.Orc` to enumerate records from a seekable stream with `OrcFile.ReadAsync`. The managed reader supports uncompressed, zlib, Snappy, LZ4 and Zstandard files and preserves nested fields, decimal scales and nanosecond timestamps. See the [streaming example](docs/OptionalFileReaders.md#read-an-orc-file) and [type mappings and limits](docs/OrcInterchange.md). The optional `ReactiveDB.Iceberg` package also supports snapshot selection by branch or tag, and by timestamp via the snapshot log; see [Iceberg history](docs/IcebergHistory.md).

Use [OrcReadOptions](docs/OptionalFileReaders.md#project-an-orc-page) to select columns, skip rows and bound the decoded stripe size.

Export typed rows with `OrcFile.WriteAsync` and `OrcWriteOptions` to choose uncompressed, zlib, Snappy, LZO, LZ4 or Zstandard output. Set `StripeRows` and `BlockSize` to control stripe and compression-block sizes. Existing writer overloads retain uncompressed output. See [ORC interchange](docs/OrcInterchange.md) for supported types and limits.

Install `ReactiveDB.DeltaLake` to inspect [typed Delta Lake partitions](docs/DeltaLakePartitions.md). Use `ReadPartitionsAsync` to select sites or dates before opening Parquet files. Use [Delta Lake history](docs/DeltaLakeHistory.md) to stream commit summaries or inspect individual actions over a range of versions.

## CSV and snapshots

`Csv.ReadAsync` reads data records from a caller-owned `TextReader` and returns `string?[]` rows. `Csv.WriteAsync` writes to a caller-owned `TextWriter`. Both use a comma delimiter, double quotes and doubled quote escapes. Unquoted empty fields are null and quoted empty fields are empty text. The reader treats the first record as data. Headers, schema inference and dialect detection are not automatic.

```csharp
using ReactiveDB;

using var input = new StringReader("1,East\n2,\"West, Central\"\n");
var regions = new Table<string, string?[]>(static row => row[0]!);
await regions.InsertFromAsync(Csv.ReadAsync(input, CancellationToken.None), CancellationToken.None);
```

The parser streams records, but `InsertFromAsync` buffers the batch until parsing completes so malformed input can abort the insert. Treat arrays stored in a table as immutable.

SQL `COPY FROM` can import several local files into an existing SQL table after the host grants a directory with `Database.FileTransferRoot` or `DatabaseFile.FileTransferRoot`:

```sql
COPY items FROM ['a.csv', 'b.csv'] (HEADER true);
COPY items FROM 'sub/*.csv' (HEADER true);
```

Lists retain their order and repeated paths. Each `*` or `?` glob matches filenames in one directory, case-sensitively, in ordinal order; an unmatched glob fails. Wildcards in directory names, character classes, recursive globs and remote paths are unsupported. With no explicit `FORMAT`, the first expanded file determines the format and all files must infer the same format. CSV headers are consumed per file, and the import is one atomic statement. See [SQL file transfers](docs/sql-copy.md) for the grant and format options.

`TableStorage.SaveAsync` and `TableStorage.LoadAsync` use JSON snapshots with source-generated array metadata. See [the storage tests](tests/ReactiveDB.Tests/StorageTests.cs). Saves write a sibling temporary file before replacing the destination. Concurrent saves have last-replacement-wins semantics. Standalone table commits are in memory until explicitly saved. Loading builds a new table with a new version history. A null, malformed or duplicate-key snapshot raises `JsonException`.

ReactiveDB supports [mutually recursive CTEs](docs/MutualRecursion.md) with `UNION` and `UNION ALL`. Each relation can use its own `USING KEY` clause to retain one result per key.

Current limitations include page storage, full SQL grammar, optimizer, vectorized execution, multi-level correlation, full type and function libraries, Parquet and extensions. See the [fixed Parquet limits](docs/parquet-reader.md#limits).

## Arrow IPC import and export

Arrow IPC streams and files support temporal values as well as primitive columns. Dates map to `DateOnly`, times to `TimeOnly`, unzoned timestamps to `DateTime` with `Kind` set to `Unspecified`, zoned timestamps to UTC `DateTimeOffset`, and durations to `TimeSpan`. Reading requires values to fit the corresponding .NET type and to be exact at tick precision.

IPC stream and file readers also accept `LargeBinary`, `LargeUtf8` and `FixedSizeBinary`. Re-exporting a managed batch or slice preserves these layouts, including when using leased exports. Ordinary schema-based writes retain their existing mappings.

When writing row dictionaries, declare these .NET types in the column schema. Dates are written as date32, times as nanoseconds, and timestamps and durations as microseconds. `DateTime` values must have `Kind` set to `Unspecified`; timestamp and duration values must be exact to a microsecond. See [Arrow temporal types](docs/ArrowTemporal.md) for units, time zones and validation details.

To import telemetry into a typed table, call `table.InsertArrowStreamAsync(source, limits, projector, token)` for an IPC stream or `table.InsertArrowFileAsync` for a seekable IPC file. Set `ArrowReadLimits(maxBytes, maxRows, maxCells)` for the whole import. The cell count includes nulls and dictionary entries. Your projector maps a batch and a zero-based row index to a table row. All rows commit together, so malformed input, exceeded limits or cancellation before commit leave the table unchanged. See [atomic Arrow import](docs/arrow-atomic-import.md) for an example.

To send telemetry in standalone Arrow IPC streams of up to 1,024 rows and 1 MiB each, iterate over `ArrowIpc.ExportBatchesAsync(batch, 1024, 1_048_576, System.Buffers.MemoryPool<byte>.Shared, token)` with `await foreach`. Inside the loop, use `using (lease) { await SendAsync(lease.Memory, token); }` so the buffer stays valid until your send completes. The next batch waits for you to dispose the lease and any copies created with `Retain()`. See [managed Arrow export](docs/arrow-managed-export.md) for examples and limits.

## Avro import and export

The optional `ReactiveDB.Avro` package reads and writes Avro object container files with uncompressed, deflate, Snappy and Zstandard blocks. Both directions support reuse of named record, enum and fixed schemas and bounded recursive values. See the [Avro interchange guide](docs/AvroInterchange.md) for examples and limitations.

## Live databases

The [optional live adapters](docs/LiveDatabases.md) support parameterized commands, streaming queries and transactions over application-supplied SQLite, PostgreSQL, MySQL and SQL Server providers. Use the SQLite adapter to import live rows into typed tables. These development projects are separate from the core package.

## Desktop application

[ReactiveDB.UI](docs/ReactiveDBUI.md) creates, queries and maintains `.dbrx` databases and works with every adapter on Windows, Linux and macOS. The [releases](https://github.com/ChrisPulman/ReactiveDB/releases) contain a Windows installer (`.msi`) and archives for each system, starting with version 0.1.0-alpha.1. [Install on Windows](docs/ReactiveDBUI.md#install-on-windows) explains the installer. Prereleases do not update themselves.

To run it from the source code:

```bash
dotnet run --project apps/ReactiveDB.UI -f net11.0
```

The [user guide](docs/ui-guide/README.md) shows each task step by step.

## SQLite snapshot queries and migration

Open a consistent offline copy with [`SqliteSnapshot.OpenAsync`](docs/SqliteSnapshots.md). Use `DescribeTableAsync` to inspect columns and `ReadNamedRowsAsync` to stream records in declaration order. For filtering and aggregation, call `QuerySqliteAsync` on the snapshot with SQL such as `SELECT sensor, count(*) AS samples FROM sqlite_scan('input', 'readings') GROUP BY sensor`. The first argument refers to the open snapshot. Each query reads one table.

Named reads include stored generated values and evaluate virtual generated columns within the supported deterministic expression subset. See the [snapshot guide](docs/SqliteSnapshots.md) for its limits.

Use [`SqliteMigration.ImportAsync`](docs/SqliteMigration.md) for ordinary SQLite tables and [`SqliteMigration.ImportWithoutRowIdAsync`](docs/SQLiteWithoutRowId.md) for tables stored by primary key. Use `ImportNamedAsync` to map declared column names or `ImportQueryAsync` to filter and project values before transfer. All four APIs transfer an immutable snapshot into a typed memory or durable table. Explicit converters preserve keys and nulls. Publication is atomic by default. If a consistent offline copy includes a write-ahead log, use [`SqliteSnapshot.OpenWalAsync`](docs/SqliteSnapshots.md#immutable-wal-snapshots) to include committed changes before migration.

Use [`SqliteMigration.ImportTablesAsync`](docs/SqliteCatalogMigration.md) to profile and atomically import selected snapshot tables into a SQL catalog, or all user tables with an empty list. It keeps primary keys, NOT NULL constraints and compatible literal defaults. Portable CHECK constraints preserve compatible numeric column comparisons, exact thresholds, ranges, membership lists and null tests. It materializes generated columns and rebuilds supported explicit indexes. Supported inline and table-level UNIQUE and immediate foreign-key constraints are preserved and validated before publication, including self-references and cycles among selected tables. Unsupported definitions are omitted; review the migrated schema before writing new rows. Triggers require separate setup.

## API guide

To query an application-owned stream from SQL, see [Register an asynchronous table function](docs/application-table-extensions.md). The example registers a typed reader, loads its bundle and filters telemetry rows.

See the [public API contracts](docs/api-review.md) for ownership, concurrency,
nullability, exceptions and Native AOT serialization requirements.

| API | Purpose |
| --- | --- |
| `Table<TKey, TRow>` | Rows indexed by an explicit primary key selector. |
| `InsertAsync(rows, token)` | Insert a batch atomically and reject duplicate keys. |
| `InsertFromAsync(source, token)` | Buffer and insert an asynchronous stream atomically. |
| `UpsertAsync(rows, token)` | Insert or replace rows by key. |
| `UpdateAsync(predicate, update, token)` | Transform matching rows atomically. |
| `DeleteAsync(predicate, token)` | Remove matching rows atomically. |
| `ReadAsync(token)` | Enumerate a captured table snapshot. |
| `Current.Rows` | Look up table rows by key. |
| `WatchAsync(token)` | Observe the initial and subsequent committed snapshots. |
| `TableDefinition.WithColumn` | Bind SQL column names to selectors. |
| `Database.WriteAsync(callback, token)` | Stage changes across named tables and commit once. |
| `DatabaseTransaction.Create`, `Open`, `Drop` | Manage tables within a transaction. |
| `Database.Current` | Capture a consistent database snapshot. |
| `TableDefinition.WithKeyColumn` | Bind a column that represents part or all of the primary key for explicit SQL conflict targets. |
| `TableDefinition.WithRowFactory` | Construct typed rows for SQL inserts and updates. |
| `ISqlExecutor.ExecuteSqlAsync(sql, token)` | Write through a database, file or transaction and get a row count. |
| `ISqlReturningExecutor.ExecuteReturningAsync(sql, token)` | Return named columns from an insert, update, delete or [sequence query](docs/Queries.md#sequences). |
| `ExecuteReturningSignal(sql)` | Observe one result per affected row on each subscription. |
| `ExecuteSqlSignal(sql)` | Run a write on each subscription and observe the count or error. |
| `DatabaseSnapshot.Names` | Enumerate table and view names in the captured catalog. |
| `DatabaseSnapshot.SequenceNames` | List the sequences visible in this snapshot. |
| `DatabaseTransaction.NextValue(name)` | Reserve the next integer within a `WriteAsync` callback. |
| `DatabaseTransaction.CurrentValue(name)` | Read the most recently generated value, including staged changes. |
| `rows.Pivot(rowKey, columnKey, seed, add, token)` | Accumulate a dictionary of observed column values for each row key. |
| `rows.Unpivot(keySelector, columns, includeNulls, token)` | Stream named measurements in selector order. |
| `DatabaseSnapshot.QuerySql(sql, token)` | Query tables and views as asynchronous rows with named column values. |
| [`ExactDecimal`](docs/Queries.md#exact-decimal-values) | Read and write exact DECIMAL values of up to 38 digits that `decimal` cannot hold. |
| `DatabaseSchema.Register` | Register a typed table and source-generated recovery metadata. SQL-created tables need no registration. |
| `DatabaseFile.OpenAsync(path, schema, token)` | Open or create a persistent database. |
| `DatabaseFile.CheckpointAsync(token)` | Compact the checkpoint and prune covered journal segments. |
| `DatabaseFile.DisposeAsync()` | Release persistent resources and finish watches. |
| `ToSignal`, `AsSignal`, `ForEachSignal` | Connect asynchronous operations to reactive subscriptions. |
| `AggregateBy`, `InsertInto` | Compose grouping and writes over streams. |
| [`ApproxCountDistinctAsync`](docs/ApproxDistinct.md) | Estimate the number of distinct non-null values in an async stream with bounded memory. |
| [`ReservoirQuantileAsync`](docs/ReservoirQuantiles.md) | Estimate a quantile from a bounded sample of a numeric stream. |
| [`ApproxQuantileAsync`](docs/ApproxQuantiles.md) | Estimate a percentile from a numeric stream or use SQL `approx_quantile` for several percentiles in one pass. |
| [`ApproxTopKAsync`](docs/ApproxTopK.md) | Estimate the most frequent non-null values in an async stream. |
| `InnerHashJoin`, `OuterHashJoin`, `SemiJoin`, `AntiJoin` | Join typed streams. |
| [`JoinIntegersAsync`](docs/vector-hash-join.md#joining-asynchronous-integer-batches) | Join asynchronous integer batches and return logical row offsets. |
| `ScanBy`, `RowNumberBy`, `Lag`, `Lead` | Calculate ordered stream results. |
| `Csv.ReadAsync`, `Csv.WriteAsync` | Stream CSV through caller-owned readers and writers. |
| [`ArrowIpc.ReadStreamAsync`, `ReadFileAsync`, `WriteStreamAsync`, `WriteFileAsync`](docs/arrow-ipc-stream.md) | Read and write supported primitive and temporal columns as Arrow IPC streams or files. |
| [`ArrowIpc.ReadBatchesAsync`, `ExportBatchesAsync`](docs/arrow-managed-export.md) | Read managed batches and export them as separate IPC streams with row and byte limits. |
| `TableStorage.SaveAsync`, `LoadAsync` | Persist standalone table snapshots. |

Table and database write methods return the committed version. Pass cancellation tokens through queries, watchers and file operations. Use `await using` for an open `DatabaseFile`.

## Discover database objects

Query the [SQL catalog](docs/NativeCatalog.md) to inspect columns, indexes and constraints without reading table data. For example, the following query lists the declared types in the active schema.

```sql
SELECT table_name, column_name, data_type
FROM reactivedb_columns()
WHERE schema_name = current_setting('schema')
ORDER BY table_name, column_index;
```

## More SQL examples

[Full-text search](docs/SqlFullText.md) shows how to index text columns, match phrases and Boolean expressions, and rank documents with BM25.

See [tuple and union columns](docs/tuple-union-columns.md) for examples of storing fixed-length records and tagged values, extracting fields and converting nested values.

Use an [uncorrelated subquery](docs/Queries.md#subqueries) to compare rows with an aggregate. This example returns 3 and 4.

```sql
WITH sample AS (SELECT i FROM range(5) t(i))
SELECT i FROM sample
WHERE i > (SELECT AVG(i) FROM sample)
ORDER BY i
```

A [correlated subquery](docs/Queries.md#correlated-subqueries) can use a qualified column from the current outer row. This query returns the two IDs that have a match.

```sql
SELECT i FROM range(4) a(i)
WHERE EXISTS (SELECT 1 FROM range(2) b(j) WHERE b.j = a.i)
ORDER BY i
```

Generate a sequence with a recursive common table expression. This query returns 1 through 5. See the [query guide](docs/Queries.md#recursive-queries) for cycle handling and materialization.

```sql
WITH RECURSIVE t(n) AS (
    SELECT 1
    UNION ALL
    SELECT n + 1 FROM t WHERE n < 5
)
SELECT n FROM t ORDER BY n
```

Pass these query strings to `db.Current.QuerySql(sql, CancellationToken.None)`. The first example uses the sales catalog defined above.

```sql
SELECT region, SUM(amount) AS revenue
FROM sales
WHERE amount >= 10
GROUP BY region
ORDER BY revenue DESC
LIMIT 10
```

```sql
SELECT COUNT() FILTER (WHERE i % 2 = 0) AS evens,
       SUM(i) FILTER (WHERE i % 2 = 1) AS odd_total
FROM range(5) t(i)
```

```sql
WITH totals(region, revenue) AS (
    SELECT region, SUM(amount) FROM sales GROUP BY region
)
SELECT region FROM totals WHERE revenue > 20
```

Use [window functions](docs/Queries.md#window-functions) to compare rows. This query returns the two highest scores per team and the preceding score within each team.

```sql
SELECT team, score,
       ROW_NUMBER() OVER standings AS place,
       LAG(score) OVER standings AS previous
FROM (VALUES ('a', 7), ('b', 4), ('a', 9), ('a', 2)) t(team, score)
WINDOW standings AS (PARTITION BY team ORDER BY score DESC)
QUALIFY place <= 2
ORDER BY team, place
```

You can also [use a window result in a scalar expression](docs/WindowExpressions.md). For example, `score - LAG(score) OVER standings` computes the change from the preceding score.

Use a qualified `ON` condition to join differently named columns. A left join keeps orders without a matching discount.

```sql
SELECT o.id, o.amount, d.rate
FROM (VALUES (1, 100), (2, 15)) AS o(id, amount)
LEFT JOIN (VALUES (1, 10)) AS d(order_id, rate)
    ON o.id = d.order_id
ORDER BY o.id
```

See [joins and set operations](docs/Queries.md#joins-and-set-operations) for composite keys, null-safe comparisons and join performance.

To [change an existing SQL table](docs/Queries.md#changing-a-table), run `await file.ExecuteSqlAsync("ALTER TABLE inventory ADD COLUMN IF NOT EXISTS reserved INTEGER DEFAULT 0", token);`. Existing inventory rows receive zero. After adding a column, specify the original columns in inserts, for example `INSERT INTO inventory (id, product, quantity) VALUES (1, 'Notebook', 3)`.

Use [named indexes](docs/Queries.md#indexes) for repeated equality lookups. For example, `CREATE INDEX stock_product ON stock(product)` indexes an existing SQL table. Inspect the chosen index with [`EXPLAIN`](docs/explain.md), and run `ANALYZE` to add statistics-based estimates; see [query optimization](docs/query-optimization.md). See [SQL writes](docs/Queries.md#sql-writes) for inserting query results, handling duplicate keys, updating rows and deleting data.

Use [keyed recursion](docs/Queries.md#keyed-recursion) when a query should keep one result per key. For example, keep the shortest known distance to each node, even when a route follows a cycle.

```sql
WITH RECURSIVE paths(node, distance) USING KEY (node, MIN(distance)) AS (
    SELECT 1, 0
    UNION
    SELECT e.destination, p.distance + e.cost
    FROM paths p
    JOIN (VALUES (1, 2, 10), (1, 3, 1), (3, 2, 1), (2, 1, 1))
        e(source, destination, cost) ON p.node = e.source
)
SELECT node, distance FROM paths ORDER BY node;
```

Node 2 ends up at distance 2 because the route through node 3 costs less than the direct route.

### Expand lists into rows

Use `Unnest` on a typed stream to retain each source row and the one-based position of each element. Null and empty lists produce no rows.

```csharp
using ReactiveDB;

int[][] readings = [[12, 15], [], [18]];
await foreach (var item in readings.ToAsyncEnumerable().Unnest(static row => row, CancellationToken.None))
{
    Console.WriteLine($"{item.Position} -> {item.Value}");
}
```

SQL tables can store lists, including nested lists, in a `.dbrx` file. The following statements save three measurements and then [expand the list](docs/Queries.md#lists-and-unnest) into one row per reading.

```sql
CREATE TABLE sensors (id INTEGER PRIMARY KEY, readings INTEGER[] DEFAULT []);
INSERT INTO sensors VALUES (1, [12, 15, 18]);
SELECT id, unnest(readings) AS reading FROM sensors;
```

### Select columns by name

Use `COLUMNS` to apply the same calculation to each matching field. This query returns one row with `low_a = 2` and `low_b = 1`. The filter keeps a row only when both measurements are positive.

```sql
SELECT MIN(COLUMNS('^v_(\w+)$')) AS 'low_\1'
FROM (VALUES (1, 2, 3), (2, 3, 1)) t(id, v_a, v_b)
WHERE COLUMNS(* EXCLUDE id) > 0
```

To keep the original column order while changing individual fields, use `SELECT * EXCLUDE id REPLACE (a + 1 AS a) RENAME (b AS total) FROM items`. See [column selection](docs/Queries.md#column-selection) for ordered lists, pattern syntax and function arguments.

### Turn rows into columns

Use `PIVOT` to make one column per month. This example adds sales for each store, including both January sales for store 7.

```sql
PIVOT (VALUES (7,'jan',100), (7,'jan',20), (7,'feb',135), (8,'feb',90))
    t(store, month, sales)
ON month IN ('jan', 'feb')
USING SUM(sales)
GROUP BY store
ORDER BY store;
```

| store | jan | feb |
| ---: | ---: | ---: |
| 7 | 120 | 135 |
| 8 | NULL | 90 |

Omit `IN ('jan', 'feb')` to discover the columns from the data. See [pivoting rows](docs/Queries.md#pivoting-rows) for multiple measures, stored views, and typed `.Pivot(...).ToSignal()` queries.

### Turn columns into rows

Use `UNPIVOT` to turn a wide report into a stream of named measurements. The query below returns two rows for store 7, one for January and one for February.

```sql
UNPIVOT (VALUES (7, 120, 135)) t(store, jan, feb)
ON jan, feb
INTO NAME month VALUE sales;
```

A typed stream can do the same without SQL. With `using ReactiveDB;` and `using ReactiveUI.Primitives;`, the following example collects both measurements from a cold signal.

```csharp
using ReactiveDB;
using ReactiveUI.Primitives;

(int Store, int Jan, int Feb)[] stores = [(7, 120, 135)];
(string Name, Func<(int Store, int Jan, int Feb), int> Read)[] months =
    [("jan", static s => s.Jan), ("feb", static s => s.Feb)];

var sales = stores.ToAsyncEnumerable()
    .Unpivot(static s => s.Store, months, false, CancellationToken.None)
    .ToSignal();

foreach (var (store, month, amount) in await sales.CollectArrayAsync())
{
    Console.WriteLine($"{store} {month} {amount}");
}
```

See [unpivoting columns](docs/Queries.md#unpivoting-columns) for automatic column selection, grouped values, and null handling.

### Pick one row per key

Use `DISTINCT ON` to get the latest price for each symbol. The example uses the higher price to break ties at the same tick.

```sql
SELECT DISTINCT ON (symbol) symbol, tick, price
FROM (VALUES ('ABC', 1, 10), ('ABC', 2, 12), ('XYZ', 1, 7)) p(symbol, tick, price)
ORDER BY symbol, tick DESC, price DESC;
```

The result contains ABC at tick 2 with price 12 and XYZ at tick 1 with price 7. See [distinct results](docs/Queries.md#distinct-results) for paging and grouping.

### Calculate subtotals and a grand total

`ROLLUP` produces regional totals and a grand total in one scan. Use `GROUPING(region)` to identify the grand total even if a sale has no region.

```sql
SELECT region, SUM(amount) AS revenue, GROUPING(region) AS is_total
FROM sales
GROUP BY ROLLUP(region)
ORDER BY is_total, region;
```

For more than one dimension, see [grouping sets and subtotals](docs/Queries.md#grouping-sets-and-subtotals). The guide also shows how to use `AggregateBySets` with typed async streams.

### Find the most recent price

An `ASOF LEFT JOIN` keeps every trade and looks up the latest price at or before its tick.

```sql
SELECT t.tick, p.price
FROM (VALUES (1), (4), (7)) t(tick)
ASOF LEFT JOIN (VALUES (2, 10), (5, 12)) p(tick, price)
ON t.tick >= p.tick
ORDER BY t.tick;
```

The prices are `NULL`, `10` and `12`. To pair two streams by row number, use `POSITIONAL JOIN`. See [ordered joins](docs/Queries.md#ordered-joins) for partitioning, tie handling and fluent C# examples.

### Get the top match for each input

Use a [lateral join](docs/Queries.md#lateral-joins) to apply sorting and a row limit separately to each input. The following query returns each tick and its predecessor. The first tick has no predecessor, so its second column is null.

```sql
SELECT a.i AS tick, b.j AS previous_tick
FROM range(4) a(i)
LEFT JOIN LATERAL (
    SELECT c.j FROM range(3) c(j)
    WHERE c.j < a.i ORDER BY c.j DESC LIMIT 1
) b ON TRUE
ORDER BY tick;
```

Quoted string literals separated by a newline concatenate after comments are
removed and escape strings are expanded. The following expression returns `ab`.

```sql
SELECT 'a' -- first part
       E'b' AS value
```

Same-line adjacent quoted strings and dollar strings adjacent to another literal
require `||`.
For calendar series, lateral `generate_series(t.a,t.b,t.s)` and
`range(t.a,t.b,t.s)` can use three outer inputs without temporal keywords in the
call. The inclusive and exclusive stop rules respectively still apply. See
[extended literals and calendar series](docs/SqlExtendedLiterals.md) for string
escaping and per-row series details.

## Security

Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md), which also lists the supported versions. The [security review](docs/security-review.md) documents trust boundaries, input bounds and the responsibilities of host applications.

## License

ReactiveDB is distributed under the [MIT license](LICENSE).

See [building, testing and benchmarks](docs/Verification.md) for contributor instructions. The [pinned snapshot and stalled watch drill](docs/pinned-snapshot-drill.md) measures what a retained snapshot or suspended watch holds across later writes, checkpoints and a contended write.

Use the [operations runbook](docs/operations.md) for backup, recovery, storage sizing, diagnostics and upgrades. Its [automated drills](docs/operations.md#automated-drill-coverage) include backup and restore verification and recovery after a writer is killed.
