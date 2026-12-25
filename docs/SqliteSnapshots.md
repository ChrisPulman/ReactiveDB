# SQLite snapshot reader

`SqliteSnapshot` reads SQLite format 3 using managed C# only. Its implementation follows the [SQLite file format reference](https://www.sqlite.org/fileformat.html). It is compatible with trimming and Native AOT; neither opening nor testing a snapshot requires a native database library.

```csharp
using ReactiveDB;

var cancellationToken = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", cancellationToken);
await foreach (var entry in snapshot.ReadSchemaAsync(cancellationToken))
{
    Console.WriteLine(entry.Name + ": " + entry.Sql);
}
await foreach (var row in snapshot.ReadTableAsync("sample", cancellationToken))
{
    Console.WriteLine(row.RowId);
}
```

The stream overload requires a readable, seekable, immutable standalone snapshot. `OpenAsync(stream, leaveOpen, cancellationToken)` transfers ownership only after a successful open. Reads are page-based and asynchronous, and table traversal produces records in signed rowid order. Schema discovery returns object type, name, table, root page, and original SQL.

`ReadTableAsync` and `ReadWithoutRowIdAsync` retain their raw physical storage contracts. Values use `null`, `long`, `double`, `string`, and `byte[]`. An INTEGER PRIMARY KEY alias occupies a null slot in a raw rowid record. Raw consumers restore that value from `RowId` and interpret column positions and historical missing fields themselves.

## Named rows and snapshot queries

`DescribeTableAsync(string tableName, CancellationToken cancellationToken)` describes an ordinary table as `SqliteTableInfo`. Its `Name`, `WithoutRowId`, `Strict`, and `Columns` properties expose the parsed table definition. Each `SqliteColumnInfo` provides `Name`, `DeclaredType`, `Affinity`, `Ordinal`, `StorageOrdinal`, `PrimaryKeyOrdinal`, `IsRowIdAlias`, `IsNotNull`, `DefaultSql`, `GeneratedSql`, `IsStored`, and `IsVirtual`. `Ordinal` identifies declaration order and `StorageOrdinal` identifies physical record order.

`ReadNamedRowsAsync(string tableName, CancellationToken cancellationToken)` returns `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>`. It restores rowid aliases, maps primary-key-first WITHOUT ROWID records into logical column order, supplies supported literal defaults for missing trailing fields, and exposes integer storage in a REAL-affinity column as `double`. An absent ordinary trailing field without a default becomes null. Missing primary key fields and missing stored generated fields are invalid. Stored generated values are read from physical records. Virtual generated values are evaluated from their supported expressions when producing named rows. Defaults requiring arbitrary expression evaluation are unsupported. Schema parsing does not execute schema SQL.

`QuerySqliteAsync(string sql, CancellationToken cancellationToken)` returns the same dictionary sequence through the snapshot's SQL adapter.

```csharp
using ReactiveDB;

var cancellationToken = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", cancellationToken);
var table = await snapshot.DescribeTableAsync("readings", cancellationToken);
await foreach (var row in snapshot.ReadNamedRowsAsync(table.Name, cancellationToken))
{
    Console.WriteLine(row["id"]);
}
await foreach (var row in snapshot.QuerySqliteAsync(
    "SELECT * FROM sqlite_scan('input', 'readings')", cancellationToken))
{
    Console.WriteLine(row["id"]);
}
```

The source literal must be `'input'` and binds the caller-owned snapshot. Paths, URLs and mixed-table queries are rejected. Keep the snapshot open and immutable until enumeration completes. These APIs work with both standalone and immutable WAL snapshots. General database SQL connectors remain unavailable.

## Generated columns

`DescribeTableAsync` includes generated columns in declaration order. `GeneratedSql` contains the expression for a generated column and is null for an ordinary column. `IsStored` identifies a physically stored generated value. `IsVirtual` identifies a generated value without a physical record slot, for which `StorageOrdinal` is -1. A generated column cannot be a primary key and a table must have at least one ordinary column.

```sql
CREATE TABLE readings (
    id INTEGER PRIMARY KEY,
    raw INTEGER,
    doubled INTEGER AS (raw * 2) STORED,
    label TEXT AS ('sensor-' || id) VIRTUAL
);
```

Raw table APIs expose the physical values, including `doubled` and excluding `label`. Named rows expose both. The stored value is read as recorded rather than recomputed. A virtual expression may refer to other columns, including generated columns. Unknown references and dependency cycles are rejected. Each requested field allows up to 16 virtual columns in a dependency chain and 256 virtual evaluations including repeated dependencies. The declared affinity is applied to a computed virtual result where supported. The same logical behavior is available through `QuerySqliteAsync`.

Virtual expressions use a bounded subset of SQLite syntax. Supported forms include column references, null, numeric and quoted text literals, parentheses, unary `+` and `-`, binary `+`, `-`, `*`, `/`, `%` and `||`, and functions including `abs`, `length`, `upper`, `lower`, `ifnull` and `coalesce`. Function names are case-insensitive. `ifnull` takes two arguments and `coalesce` takes at least two. `upper` and `lower` change ASCII letters. `length` accepts text or blobs, while `abs` accepts numeric values.

### Text and binary keys

These deterministic expressions can appear in virtual columns and expression index terms. Registered application functions take precedence for their configured names and arities.

| Function | Snapshot behavior |
| --- | --- |
| `substr(value, start[, count])`, `substring(...)` | Positions start at one. Text counts Unicode scalars up to the first zero character. Binary positions count bytes. A negative start counts from the end. A negative count takes the preceding units. Start zero shortens a positive count by one. |
| `trim(text[, set])`, `ltrim(...)`, `rtrim(...)` | Remove matching scalars from both ends, the left or the right. The default set is the ASCII space. A zero character terminates the supplied set. |
| `instr(value, pattern)` | Return the first one-based position, zero for no match or one for an empty pattern. Use two text operands or two binary operands. |
| `replace(text, pattern, replacement)` | Replace nonoverlapping, case-sensitive matches. An empty pattern or a pattern beginning with a zero character leaves the text unchanged. |
| `hex(packet)` | Encode binary data as uppercase hexadecimal. A null input yields an empty string. |

Offsets and counts require integers. Other argument types outside the table are rejected. A null argument normally produces SQL null. An empty replacement pattern leaves the source unchanged even with a null replacement. Slicing an empty binary source returns null. Slicing beyond the end of a nonempty binary source returns an empty binary value. Generated hexadecimal and expanded replacement output are limited to 1,048,576 UTF-16 code units.

Arithmetic accepts integer and real storage values. Concatenation supports text and integer values. Coercions outside this subset are rejected. Null operands propagate through arithmetic and concatenation, and division or remainder by zero returns null. Expressions are limited to 16,384 characters and 64 parsed nodes, and concatenated text is limited to 1,048,576 UTF-16 characters. Unsupported syntax, functions, values and over-limit expressions fail rather than executing arbitrary SQL. Default expressions remain limited to supported literals.

## Snapshot consistency

Export a consistent standalone database with the source database's backup/export tooling while its engine coordinates writers. The reader does not acquire SQLite transaction locks or recover rollback journals. Never copy a live main database file while writers are active. The standalone file overload denies write sharing and rejects `-wal`, `-shm`, and `-journal` sidecars before and after opening. SQLite transaction coordination remains the caller's responsibility. The caller must provide a completed snapshot. Standalone opening rejects WAL-mode header versions even if sidecars are absent.

## Immutable WAL snapshots

`SqliteSnapshot.OpenWalAsync(string path, CancellationToken cancellationToken)` opens an offline database and its adjacent `-wal` file. The `-wal` file must exist, and a `-journal` sidecar is rejected. `SqliteSnapshot.OpenWalAsync(Stream database, Stream wal, bool leaveOpen, CancellationToken cancellationToken)` accepts the pair as streams. Both overloads return `ValueTask<SqliteSnapshot>`. Supply readable, seekable streams and keep both inputs immutable throughout the snapshot lifetime. The database header read and write versions must both be 2.

For example, with `export.sqlite` and `export.sqlite-wal` in the same directory, pass the database path and read the committed rows.

```csharp
using ReactiveDB;

var cancellationToken = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenWalAsync("export.sqlite", cancellationToken);
await foreach (var row in snapshot.ReadTableAsync("readings", cancellationToken))
{
    Console.WriteLine(row.RowId);
}
```

On success the snapshot owns both input streams unless you pass `leaveOpen: true`. A failed stream open leaves ownership with the caller. The reader scans the log once, reuses a single frame buffer and stores offsets for changed pages. Reads use the latest committed offset or fall back to the original database page. Memory used by the index depends on the number of distinct pages in the log.

An empty WAL is accepted. A nonempty WAL must have a valid header. The reader applies valid frames through the last valid commit and ignores invalid frame checksums, mismatched frame salts, partial frames, and uncommitted tails after that point.

Prepare the database and WAL together as a consistent offline pair, with no active writers. A stale or mismatched pair can be undetectable, so the caller must ensure that both files come from the same snapshot. This API does not coordinate with a live SQLite database.

## Cost of opening a log

`SqliteWalBenchmarks` opens the snapshot and reads the complete sample table from memory. Setup verifies that a standalone checkpoint returns the same rows and physical values. Every frame replaces the same 512-byte page. The results below are from Windows x64 on .NET 10, with two warmup iterations and eight measured iterations of 100 ms each.

| Committed frames | WAL open and read | Allocated |
| ---: | ---: | ---: |
| 1 | 26.19 µs | 34.96 KB |
| 128 | 41.22 µs | 34.96 KB |
| 4,096 | 620.19 µs | 34.99 KB |

Each additional frame requires checksum verification. Repeated updates to one page reuse the same index entry. A log that changes many distinct pages needs more memory. For repeated queries, open the immutable pair once and reuse the snapshot.

### Generated column performance

For frequently read telemetry, a stored field trades disk space for less work during scans. `SqliteGeneratedBenchmarks` sums `raw * 10 + 5` over 1,024 prepared rows. In a local .NET 10 Windows x64 short run, reading stored values allocated no managed memory. Evaluating the virtual field allocated 24,576 bytes, down from 49,152 bytes before eliminating the boxed intermediate integer product. These measurements exclude decoding, I/O and result materialization. Overflow still promotes to floating point at the operation that overflowed.

## Supported format and limits

The reader supports 512 through 65536-byte pages, reserved page tails, rowid table interior/leaf pages, overflow chains, all ordinary record serial types, UTF-8, UTF-16LE, and UTF-16BE. Invalid text bytes are rejected. Bounds and page references are checked before accessing fields. Cycles and duplicate page ownership within a traversal are rejected. Traversals are limited to one million visited pages, 64 tree levels, 32767 values per record, and 64 MiB per record. Memory includes the visited-page set, pending tree frontier, one active page, and one decoded record; whole tables are not buffered.

Use [`ReadWithoutRowIdAsync`](SQLiteWithoutRowId.md) for raw primary-key storage. The reader visits records in interior pages and leaves. Use [physical SQLite access](SqliteAccess.md) for direct rowid reads, inclusive ranges and ordered secondary index records. Use [index seeks](SqliteIndexSeeks.md) for leading keys and ranges on explicit column indexes. Virtual table storage, rollback journal recovery, encryption, and live database reads are unsupported. Named reads interpret supported ordinary table definitions. Typed ingestion uses [SqliteMigration](SqliteMigration.md). Unsupported storage layouts fail explicitly. Bounds checking does not constitute a complete SQLite integrity check. Do not concurrently dispose a reader while enumerating its data.

## Verification and microbenchmarks

`SqliteFixtureData` contains immutable reference files generated offline through the Windows SQLite reference implementation. Each fixture has the same table, view, and WITHOUT ROWID table, with UTF-8/UTF-16LE/UTF-16BE encodings, 512-byte pages, a multi-page rowid tree, a 1500-byte overflow blob, signed integer widths, binary/empty/null fields, and a signed 64-bit minimum rowid. Tests read these files without a native dependency and corrupt selected fields to check rejection paths.

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqliteSnapshotBenchmarks*'` to measure header validation and a 100-row two-page in-memory table. These benchmarks isolate managed parsing; they are not disk throughput measurements or comparison claims.
