# SQLite index seeks

`SqliteSnapshot` can stream physical index records from explicit column and supported expression indexes and supported constraint-created automatic indexes in an immutable SQLite snapshot. `SeekIndexAsync(string indexName, IReadOnlyList<object?> key, CancellationToken cancellationToken)` matches a nonempty prefix of the declared index columns. The prefix may contain all declared columns or only the leading columns. It does not include the row locator.

`ReadIndexRangeAsync(string indexName, IReadOnlyList<object?> lower, IReadOnlyList<object?> upper, CancellationToken cancellationToken)` reads an inclusive range in index storage order. Each bound is a prefix of the declared index columns. An empty list leaves that side unbounded. The bounds may have different widths when their common prefix is equal. Prefix bounds include records matching the entire prefix.

Storage order follows the declared `ASC` or `DESC` direction of each indexed column. For example, for `(sensor ASC, tick DESC)`, a lower bound of `["a", 20]` and an upper bound of `["a", 10]` include ticks from 20 down to 10. A lower bound of `["a"]` and upper bound of `["a", 10]` is also valid. Built-in collations are `BINARY`, `NOCASE` and `RTRIM`. Explicit column indexes can be partial. The cursor returns only stored entries and never evaluates the filter predicate. Computed keys follow the rules below. Register any additional text orders on the snapshot. Schema formats before version 4 store all terms in ascending order.

Snapshot table and index lookups, named row fields, generated column references and index key resolution fold only ASCII letters. For example, `TÄ` resolves to `tÄ`, while `tä` names a separate table. Column and collation names follow the same rule. Two custom names that differ in non-ASCII letters can therefore occupy separate index slots.

Constraint-created indexes have names such as `sqlite_autoindex_readings_1` and no stored index SQL. For these indexes the snapshot reader resolves the key columns, collations and directions from the owning table's `CREATE TABLE` SQL. Both inline and table-level `UNIQUE` and index-backed `PRIMARY KEY` constraints are supported. This does not refer to transient indexes created by a query planner.

Use the actual index name in the snapshot catalog rather than deriving its suffix from the number of constraints. Equivalent ordered column and collation keys can share an index even when declarations use different directions; the first declaration determines the retained direction. An ordinary `INTEGER PRIMARY KEY` rowid alias does not allocate an automatic index. An inline `INTEGER PRIMARY KEY DESC` does allocate one, while table-level descending integer primary keys retain rowid-alias behavior. A `WITHOUT ROWID` primary key reserves an automatic-index slot but is stored in the table tree and can be sought by table name as described below. An ordinary single-column `INTEGER PRIMARY KEY` on a `WITHOUT ROWID` table receives its storage slot after the declared unique constraints. A missing catalog name raises `ArgumentException`. An invalid or reserved slot in a catalog entry, or an unsupported target collation, raises `NotSupportedException`. Malformed owning table declarations can raise `InvalidDataException`. This support does not change import or migration behavior.

The two secondary index methods return `IAsyncEnumerable<IReadOnlyList<object?>>`. Each result is a raw physical index record containing the indexed fields followed by the stored row locator. Values retain their physical SQLite storage representations of `null`, `long`, `double`, `string` and `byte[]`. Interpret the locator according to the source schema and do not treat the record as a named table row.

The methods detach their supplied keys and bounds synchronously when called, including copying any `byte[]` values. Subsequent changes to the supplied lists or arrays do not change the pending enumeration. Keep the snapshot open and immutable until enumeration completes.

For the following console example, `export.sqlite` is a consistent standalone snapshot with an explicit index named `idx_readings_sensor_tick` declared on `(sensor ASC, tick DESC)`.

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using ReactiveDB;

var cancellationToken = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", cancellationToken);

IReadOnlyList<object?> key = new object?[] { "a" };
await foreach (var record in snapshot.SeekIndexAsync("idx_readings_sensor_tick", key, cancellationToken))
{
    Console.WriteLine(string.Join(", ", record));
}

IReadOnlyList<object?> lower = new object?[] { "a", 20L };
IReadOnlyList<object?> upper = new object?[] { "a", 10L };
await foreach (var record in snapshot.ReadIndexRangeAsync("idx_readings_sensor_tick", lower, upper, cancellationToken))
{
    Console.WriteLine(string.Join(", ", record));
}
```

Use `null`, `int`, `long`, `double`, `string` or `byte[]` as input components. An `int` becomes a signed 64-bit integer. NaN is invalid. A null component matches SQL NULL in the physical index. No type affinity conversion is performed. An appended row locator is outside the declared key width.

For a standalone snapshot whose table was declared as `CREATE TABLE readings (id INTEGER PRIMARY KEY, sensor TEXT, tick INTEGER, UNIQUE(sensor, tick DESC))`, the constraint index is `sqlite_autoindex_readings_1`. The integer primary key is a rowid alias and does not consume a preceding slot. This separate console example reads that automatic index using the same prefix and inclusive-range APIs.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var token = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", token);
const string indexName = "sqlite_autoindex_readings_1";

await foreach (var record in snapshot.SeekIndexAsync(indexName, new object?[] { "a" }, token))
{
    Console.WriteLine(string.Join(", ", record));
}

await foreach (var record in snapshot.ReadIndexRangeAsync(
    indexName,
    new object?[] { "a", 20L },
    new object?[] { "a", 10L },
    token))
{
    Console.WriteLine(string.Join(", ", record));
}
```

A seek reads the catalog, then searches the relevant index pages. Unvisited subtrees are not checked for corruption. Use a separate integrity check for whole-file validation.

See [SQLite snapshots](SqliteSnapshots.md) for snapshot creation and lifetime requirements.

## Registering a text collation

An SQLite file stores the collation name and the resulting key order. It does not include the comparison code. Register the same comparison used by the writer before starting a lookup. For example, this writer used reverse ordinal ordering with case-insensitive text comparison for an index named `by_device` declared on `device COLLATE reverse`.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var token = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", token);
snapshot.RegisterCollation("reverse", static (left, right) =>
    string.Compare(right, left, StringComparison.OrdinalIgnoreCase));

await foreach (var row in snapshot.ReadNamedIndexRangeAsync(
    "by_device", ["pump-z"], ["pump-a"], token))
{
    Console.WriteLine(row["device"]);
}
```

Registration is local to the snapshot, including snapshots opened with a committed WAL overlay. Names fold only ASCII letters. A name may be registered once per snapshot, including a replacement for a built-in order if the writer used that override. Register all comparisons before starting concurrent readers. Each cursor captures one set of comparisons when binding its keys. A new enumeration can pick up later registrations. A missing comparison causes `NotSupportedException` even for open-ended ranges. After registering it, enumerate again.

The delegate must be deterministic, thread-safe and consistent with the writer's ordering and equality, including its treatment of embedded null characters and non-ASCII text. A different order can silently miss rows. Callbacks receive two decoded strings. Nulls, numbers and binary values retain their storage-class order. Specify the ascending comparator for the named collation. The cursor applies each term's `DESC` modifier separately. Callback exceptions propagate to the reader.

To compare a registered ordering with the built-in comparator, run the benchmark command below with the filter `"*SqliteCollationBenchmarks*"`. It repeatedly seeks a numeric key and a descending ASCII tag on an open snapshot. Registration happens outside the measured interval.

Registrations apply to snapshot index and primary-key lookups, including checking secondary keys against source records. They do not install functions in live SQLite connections or change which indexes are migrated.

## Registering a deterministic scalar function

A snapshot can evaluate application-defined SQLite functions in supported virtual fields and expression keys. For example, a writer may declare `adjusted INTEGER AS (calibrate(raw, 2)) VIRTUAL` and an index on `calibrate(raw, 2) DESC`. Register the same calculation before reading the snapshot.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var token = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", token);
snapshot.RegisterFunction("calibrate", 2, static (values, cancellation) =>
{
    cancellation.ThrowIfCancellationRequested();
    return (long?)values[0] * (long?)values[1];
});

await foreach (var row in snapshot.SeekNamedIndexAsync("ix_adjusted", [14L], token))
{
    Console.WriteLine(row["adjusted"]);
}
```

Use trusted, deterministic, thread-safe callbacks without side effects. A database schema can cause a registered function to run. A callback can run repeatedly for one row, including during profiling, import and verification of an indexed value. It receives the operation cancellation token and a read-only span valid for that call. The supported values are `null`, `long`, `double`, `string` and `byte[]`. Blob inputs and outputs are copied. A NaN result becomes null. Invalid return types and callback exceptions fail the read.

Registration is per snapshot. Names use SQLite's ASCII case folding. Specify the exact argument count or `-1` for a variable signature. Exact registrations take precedence over variable registrations, followed by built-in evaluation. A signature cannot be registered twice. The parser limits each expression to 64 nodes including the call and its arguments. Registration alone does not extend the supported SQL grammar. A signature of up to four arguments uses four inline references. Wider calls use the bounded full buffer. Both layouts keep the argument span private to one invocation. To compare the production and reference buffers with identical input and result checks, use the benchmark filter `"*SqliteFunctionBenchmarks*"`.

Named reads and `sqlite_scan` queries can project virtual fields. Physical seeks compare stored expression keys without running the callback. Named seeks also evaluate the expression to check the selected record. Catalog migration captures the registered functions once and uses the same readers to profile and materialize values. It does not recreate the function, expression index or generation rule in the destination. Registration does not change a live SQLite connection or install a general SQL function in ReactiveDB.

## Looking up computed keys

For an index defined as `CREATE INDEX by_signal ON readings(lower(device), abs(signal) DESC)`, pass `["pump-a", 12L]` to find the normalized device and signal magnitude. The first component alone selects all readings for that normalized device. The named API returns the original spelling and signed signal. The physical API returns the stored expression results and locator.

A computed term defaults to `BINARY`, even when the source column uses another collation. An explicit `COLLATE` on the term takes precedence. Bounds must already contain the computed values. A physical lookup compares the stored keys directly. A named lookup also evaluates each expression against the resolved row and checks it against the stored component before yielding the row. A computed primary field never replaces the original primary locator.

Parentheses around a direct field preserve its column identity. For example, `((device))` inherits the field's collation and can supply its part of a composite primary locator. An outer explicit `COLLATE` takes precedence over a grouped column's inner collation. When the resulting order differs from the primary field's order, the cursor reads the separate primary value appended by SQLite. Arithmetic and function calls remain computed keys even when grouped. Numeric and null constants occupy key positions just like field values.

Supported entry points include function calls, grouped arithmetic such as `((tick + 1) * 2) DESC`, signed fields, numeric or null literals and concatenation. Expressions use the bounded generated-column evaluator with `abs`, `length`, `upper`, `lower`, `coalesce` and `ifnull`. The [text and binary functions](SqliteSnapshots.md#text-and-binary-keys) also support keys such as `substr(trim(label), 1, 3)` and `hex(substr(packet, -2))`. For a packet ending in bytes `AB FF`, pass the string `"ABFF"` as the hexadecimal lookup key. Use SQLite's standard built-ins and supported storage types. Registered functions can appear within this grammar. General SQL expressions remain outside this subset. Migration still omits expression indexes.

### Reading sensor flags

A device can store several status fields in one integer. For a virtual column defined by `(flags >> distance) & 0xF`, the shift discards the low bits and the mask selects the next four bits. With `flags = 42` and `distance = 1`, the computed channel is `5`. For a matching expression index on that expression and `id`, supply `[5L, 1L]` to `SeekNamedIndexAsync` to select the first device. The bound is the computed channel, not the original flag word.

The snapshot evaluator supports `~`, `&`, `|`, `<<` and `>>` on signed 64-bit words. The four binary operators have equal precedence below addition and associate from left to right. A negative shift reverses direction. A shift of 64 bits or more yields zero except for a right shift of a negative value, which yields minus one. Null inputs propagate. Text and blob operands use their signed decimal prefix. Thus `0xFF` in a schema is a hexadecimal integer, while the stored text `'0xFF'` converts to zero for a bitwise operation. For rows written before an ALTER TABLE, a missing column with DEFAULT 0xA_B reads as 171 and DEFAULT 1_000 reads as 1000. Quoted forms retain their text under integer affinity. Binary literals such as X'3135' contain bytes. Here those bytes spell 15, so applying a bitwise mask of 7 returns 7. Match a binary index key with a byte array containing the original bytes.

Catalog migration materializes the virtual values at import time. It does not install the computed expression as a destination index or recalculate it on later writes.

## Fetching complete rows through a secondary index

Use `SeekNamedIndexAsync` to match a key or leading prefix, or `ReadNamedIndexRangeAsync` for an inclusive interval. Both methods return the owning table's logical fields in declaration order. Results arrive in physical index order. A nonunique key can yield multiple rows. A missing key yields an empty stream. A partial index returns only the rows it actually contains.

For example, create an index in the source database with `CREATE INDEX by_device ON readings(device COLLATE NOCASE, tick DESC)`. The payload column can be read without including it in the index.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var token = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", token);
await foreach (var row in snapshot.SeekNamedIndexAsync("by_device", ["east", 100L], token))
{
    Console.WriteLine(row["payload"]);
}

await foreach (var row in snapshot.ReadNamedIndexRangeAsync(
    "by_device", ["east", 100L], ["east", 90L], token))
{
    Console.WriteLine($"{row["tick"]} {row["payload"]}");
}
```

Pass an empty list for either open end of a range. Provide only declared index fields, excluding any appended locator. Bounds are copied before enumeration, including binary components. The same collation, storage type and descending-order rules apply as for raw index reads.

For each matching entry the cursor seeks the owning table by signed rowid or by the complete primary key for a `WITHOUT ROWID` table. It uses the column and collation of each secondary term to identify reused primary fields and reads the remaining fields from the stored suffix. Named projection restores rowid aliases, supported defaults and generated values. A malformed locator, missing target or conflicting indexed value raises `InvalidDataException` before the affected row is emitted. This is a check on the selected records only.

These methods suit selective queries. Each match requires a table lookup. For broad reads compare a table scan, and use the raw index methods when the index already contains everything you need. Run the benchmark below with `"*SqliteNamedIndexBenchmarks*"` to measure both one-row and ten-row selections. The Computed parameter switches between a direct constraint and an index on `abs(sensor), abs(tick) DESC` over the same 240 nonnegative readings. Each lookup checks the selected tick sequence and row count.

## Seeking a WITHOUT ROWID table

Use the table name with `SeekWithoutRowIdAsync` or `ReadWithoutRowIdRangeAsync`. SQLite stores these rows in the primary B-tree itself. There is no separate primary index entry to open. For a table declared as `CREATE TABLE events(value TEXT, sensor INTEGER, tick INTEGER, PRIMARY KEY(sensor, tick DESC)) WITHOUT ROWID`, the physical record is `[sensor, tick, value]`.

```csharp
using System;
using System.Threading;
using ReactiveDB;

using var cancellation = new CancellationTokenSource();
var token = cancellation.Token;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", token);

// Every event for sensor 42, newest tick first.
await foreach (var row in snapshot.SeekWithoutRowIdAsync("events", [42L], token))
{
    Console.WriteLine($"{row[1]} {row[2]}");
}

// Include both endpoints. The second key is descending.
await foreach (var row in snapshot.ReadWithoutRowIdRangeAsync(
    "events", [42L, 100L], [42L, 90L], token))
{
    Console.WriteLine(row[2]);
}
```

A point seek accepts a full primary key or a nonempty leading prefix. A range accepts prefixes of different widths. Pass `[]` for either open end. The snapshot copies each bound before returning the stream, including binary key data. Use SQLite storage types such as `long` for integer keys. Reversed bounds, excess fields and an empty seek key raise `ArgumentException`. Ordinary rowid tables and unsupported collations raise `NotSupportedException` during enumeration.

Traversal starts with a binary search on each page along the lower-bound path. Interior records are included. The cursor stops at the first row beyond the inclusive upper bound. Key order follows physical storage, including collation overrides and the first retained direction when equivalent unique constraints share a primary key. Remaining fields are stored payload, without an appended rowid. Use the named primary-key methods below to project logical fields within the same bounds.

### Named primary-key reads

Use `SeekNamedWithoutRowIdAsync` for an exact key or prefix and `ReadNamedWithoutRowIdRangeAsync` for an inclusive interval. They accept the same physical key components and bounds as the raw methods. The keys refer to primary fields in index order even if the table declaration lists other fields first.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var token = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", token);
await foreach (var reading in snapshot.SeekNamedWithoutRowIdAsync("events", [42L], token))
{
    Console.WriteLine($"{reading["tick"]} {reading["value"]}");
}

await foreach (var reading in snapshot.ReadNamedWithoutRowIdRangeAsync(
    "events", [42L, 100L], [42L, 90L], token))
{
    Console.WriteLine(reading["value"]);
}
```

Each result is an independent dictionary in column declaration order. Field names follow SQLite's ASCII case rules. Projection restores supported trailing defaults on older rows, converts integer storage to `double` for REAL fields, and includes stored and supported virtual generated columns. A missing key produces an empty stream. The cursor binds the key order and field readers from the same table declaration. It projects only matching records. Use `ReadNamedRowAsync` or `ReadNamedRowRangeAsync` instead when the table has a signed rowid.

To compare primary seeks with a filtered full scan, use the benchmark command below with the filter `"*SqlitePrimarySeekBenchmarks*"`. Both paths read the same ten ticks for the last sensor in a 600-row, 512-byte-page snapshot and verify descending order.

## Reproducing the constraint benchmark

Run the following command from the repository root. Replace `net10.0` with `net11.0` to compare runtimes.

```shell
dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter "*SqliteConstraintBenchmarks*"
```

The fixture contains 240 records on 512-byte pages with a unique key on `(sensor, tick DESC)`. Each invocation opens an in-memory snapshot. The baseline filters a full physical index scan. The seek reads either sensor 10's ten records or its five ticks from 7 through 3 inclusive. Both paths check the exact tick sequence and row identifiers. Fixture decompression happens outside the measured interval. The measurements include catalog resolution and exclude filesystem I/O.
