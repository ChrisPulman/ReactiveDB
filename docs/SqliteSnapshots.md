# SQLite standalone snapshot reader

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

Export a consistent standalone database with the source database's backup/export tooling while its engine coordinates writers. This reader does not acquire SQLite transaction locks or recover journals. Never copy a live main database file while writers are active. The file overload denies write sharing and rejects `-wal`, `-shm`, and `-journal` sidecars before and after opening. File sharing is not a portable substitute for SQLite transaction coordination; the caller must still provide a completed snapshot. WAL-mode header versions are rejected even if sidecars are absent. Convert/export to a rollback-mode standalone snapshot first.

## Supported format and limits

The reader supports 512 through 65536-byte pages, reserved page tails, rowid table interior/leaf pages, overflow chains, all ordinary record serial types, UTF-8, UTF-16LE, and UTF-16BE. Invalid text bytes are rejected. Bounds and page references are checked before accessing fields. Cycles and duplicate page ownership within a traversal are rejected. Traversals are limited to one million visited pages, 64 tree levels, 32767 values per record, and 64 MiB per record. Memory includes the visited-page set, pending tree frontier, one active page, and one decoded record; whole tables are not buffered.

Use [`ReadWithoutRowIdAsync`](SQLiteWithoutRowId.md) for primary-key storage. The reader visits records in interior pages and leaves. Arbitrary secondary index scans, virtual table storage, WAL replay, journal recovery, encryption, live database reads, schema interpretation, and SQL ingestion/migration are outside this API. Unsupported storage layouts fail explicitly. Bounds checking does not constitute a complete SQLite integrity check. Do not concurrently dispose a reader while enumerating its data.

## Verification and microbenchmarks

`SqliteFixtureData` contains immutable reference files generated offline through the Windows SQLite reference implementation. Each fixture has the same table, view, and WITHOUT ROWID table, with UTF-8/UTF-16LE/UTF-16BE encodings, 512-byte pages, a multi-page rowid tree, a 1500-byte overflow blob, signed integer widths, binary/empty/null fields, and a signed 64-bit minimum rowid. Tests read these files without a native dependency and corrupt selected fields to check rejection paths.

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqliteSnapshotBenchmarks*'` to measure header validation and a 100-row two-page in-memory table. These benchmarks isolate managed parsing; they are not disk throughput measurements or comparison claims.
