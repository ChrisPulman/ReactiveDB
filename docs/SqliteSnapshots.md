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

Values represent physical storage classes: `null`, `long`, `double`, `string`, and `byte[]`. INTEGER PRIMARY KEY aliases occupy a null slot in physical records; a migration layer must substitute `RowId` after interpreting the table definition. The reader does not infer declared types, expand historical ALTER TABLE defaults, or execute schema SQL.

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

## Supported format and limits

The reader supports 512 through 65536-byte pages, reserved page tails, rowid table interior/leaf pages, overflow chains, all ordinary record serial types, UTF-8, UTF-16LE, and UTF-16BE. Invalid text bytes are rejected. Bounds and page references are checked before accessing fields. Cycles and duplicate page ownership within a traversal are rejected. Traversals are limited to one million visited pages, 64 tree levels, 32767 values per record, and 64 MiB per record. Memory includes the visited-page set, pending tree frontier, one active page, and one decoded record; whole tables are not buffered.

Use [`ReadWithoutRowIdAsync`](SQLiteWithoutRowId.md) for primary-key storage. The reader visits records in interior pages and leaves. Arbitrary secondary index scans, virtual table storage, rollback journal recovery, encryption, live database reads, schema interpretation, and SQL ingestion/migration are outside this API. Unsupported storage layouts fail explicitly. Bounds checking does not constitute a complete SQLite integrity check. Do not concurrently dispose a reader while enumerating its data.

## Verification and microbenchmarks

`SqliteFixtureData` contains immutable reference files generated offline through the Windows SQLite reference implementation. Each fixture has the same table, view, and WITHOUT ROWID table, with UTF-8/UTF-16LE/UTF-16BE encodings, 512-byte pages, a multi-page rowid tree, a 1500-byte overflow blob, signed integer widths, binary/empty/null fields, and a signed 64-bit minimum rowid. Tests read these files without a native dependency and corrupt selected fields to check rejection paths.

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqliteSnapshotBenchmarks*'` to measure header validation and a 100-row two-page in-memory table. These benchmarks isolate managed parsing; they are not disk throughput measurements or comparison claims.
