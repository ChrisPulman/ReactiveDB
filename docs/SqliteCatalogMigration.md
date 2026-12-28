# SQLite catalog migration

`SqliteMigration.ImportTablesAsync` imports selected tables from an immutable `SqliteSnapshot` into SQL tables in a `Database` or `DatabaseFile`. It profiles logical source rows first, then reads them again and inserts them in batches. All selected tables publish together in one destination transaction. An existing destination table is never overwritten.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
await using var source = await SqliteSnapshot.OpenAsync("export.sqlite", token);
var destination = new Database();
string[] tables = ["devices", "readings"];

var result = await SqliteMigration.ImportTablesAsync(
    destination, source, tables,
    batchRows: 1024, cancellationToken: token);
Console.WriteLine($"Imported {result.Rows} rows in {result.Batches} batches at version {result.Version}.");
```

Replace the file and table names with those in your export. Pass `Array.Empty<string>()` instead of the list to select all user tables. Internal `sqlite_` tables are excluded. Requested names are matched without regard to case. Duplicate or missing requests, ambiguous catalog names, an empty selection and selected virtual or rootless tables are rejected.

The source remains caller-owned and must stay open and immutable across both passes. Prepare a consistent standalone export or an offline database and WAL pair as described in [SQLite snapshots](SqliteSnapshots.md). A `DatabaseFile` can be passed as the destination instead, using its normal durable transaction and acknowledgement path. The result reports total rows, nonempty batches, the acknowledged version and `Atomic`. A failure or cancellation before publication leaves the selected tables unpublished. The loader builds detached tables before opening the destination write. The batch size bounds the temporary insert buffer. All selected tables occupy memory until publication. Choose a typed migration if you need a different storage policy.

## Column types and constraints

The first pass profiles non-null logical values, including restored rowid aliases, supported defaults and generated values. The destination declaration is based on observed storage, rather than merely copying SQLite's declared type.

| Observed values | Destination declaration |
| --- | --- |
| Integers only | `BIGINT` |
| Reals, optionally mixed with exactly representable integers | `DOUBLE` |
| Text only | `VARCHAR` |
| Blobs only | `BLOB` |

A mixture of integer and real values is rejected if any integer cannot be represented exactly as a `DOUBLE`. Other mixed storage families are rejected rather than silently converted. Null values do not determine the profile. For an empty or all-null column, source affinity selects `BIGINT` for integer, `DOUBLE` for numeric or real, `VARCHAR` for text, and `BLOB` for blob or strict `ANY` affinity.

Table and column names must be plain ASCII identifiers beginning with a letter or underscore and continuing with letters, digits or underscores. Primary key columns and their order and non-null declarations are carried into the destination schema. A source primary key containing nulls fails validation because destination keys are required. A rowid alias is copied as a key without automatic numbering for future inserts. Stored and virtual generated columns become ordinary destination columns containing their logical values. Virtual expressions must be supported by the snapshot reader. See [generated columns](SqliteSnapshots.md#generated-columns) for expression limits.

## Unique and foreign keys

The catalog importer retains supported inline and table-level `UNIQUE` constraints on simple columns with `BINARY` equality and the default or `ON CONFLICT ABORT` policy. It also retains supported inline and table-level foreign keys to a primary or unique key in a selected table. The supported foreign keys use immediate enforcement and `NO ACTION` or `RESTRICT` actions. An omitted parent column list refers to the parent's primary key.

For example, select both `devices` and `readings` when importing this source schema.

```sql
CREATE TABLE devices (
    id INTEGER PRIMARY KEY,
    serial TEXT UNIQUE
);
CREATE TABLE readings (
    device_id INTEGER REFERENCES devices(id),
    tick INTEGER,
    value REAL,
    UNIQUE (device_id, tick) ON CONFLICT ABORT
);
```

Self-references and cycles among selected tables are supported. The importer validates the loaded detached tables and retained constraints before publishing the catalog, including uniqueness and referenced rows. Invalid retained constraints or violating data fail the import rather than publishing a partial catalog. The tables and their constraints are published together in one transaction.

Unsupported constraint forms are omitted. These include nonbinary UNIQUE semantics or other conflict policies, and foreign keys with cascading or `SET` actions, deferred enforcement or unsupported matching rules. References outside the selected set are not recreated. Inspect the imported schema and add any required behavior explicitly. Source SQL is parsed as data and is never executed as a migration script.

## CHECK constraints

The catalog importer retains supported inline and table-level `CHECK` constraints.
Numeric comparisons can compare two columns in the same supported domain or
a column and a signed constant in either order. The importer supports two domains.

- SQLite INTEGER and NUMERIC columns imported as `BIGINT` accept signed
  64-bit integer literals.
- SQLite REAL columns imported as `DOUBLE` accept exactly representable
  signed 64-bit integer literals and ordinary decimal fractions with up to
  28 digits that are exact in binary64. For example, `0.125` is retained
  and `0.1` is omitted.

A threshold in scientific notation must be exact in binary64. The importer
accepts up to 28 coefficient digits, an exponent between -28 and 28, and a
resulting fractional scale of at most 28. Integral thresholds must fit a
signed 64-bit integer. For example, `period BETWEEN 1e0 AND 1e3` becomes
`period BETWEEN 1 AND 1000`. A fractional threshold such as `125e-3` becomes
`0.125` for a DOUBLE column. The importer omits the entire constraint if it
would round a threshold such as `1e-1` or truncate a fraction on a BIGINT column.

The importer normalizes hexadecimal integer constants and digit separators before
writing a destination constraint. For example, `CHECK(mask BETWEEN 0x00 AND 0xF_F)`
retains the range from 0 through 255. The hexadecimal word `0xFFFFFFFFFFFFFFFF`
means -1. A constraint is omitted as a whole if a constant overflows or fails
the destination precision check.

A numeric column can also use `[NOT] BETWEEN` and `[NOT] IN` with any mix of
compatible columns, literals and SQL nulls. With a numeric column on the left,
`IS` and `IS NOT` translate to `IS NOT DISTINCT FROM` and `IS DISTINCT FROM`.
The long spellings are also accepted. All imported column types support
`IS NULL`, `IS NOT NULL`, `ISNULL`, `NOTNULL` and `NOT NULL` within checks.
Combine predicates with `NOT`, `AND`, `OR` and parentheses.

A bare numeric predicate such as `CHECK(enabled_flag)` rejects zero and
accepts nonzero numbers. It also permits null because the comparison
`enabled_flag <> 0` then evaluates to unknown, which satisfies a CHECK.

For numeric fields, `gate IS TRUE` accepts any nonzero number, including -2.
`gate IS FALSE` accepts only zero. Both reject nulls, and their negations
accept nulls. Ordinary comparisons and membership lists treat `TRUE` and
`FALSE` as 1 and 0. An existing source column named `true` or `false` takes
precedence over the corresponding keyword in a table constraint.

The importer accepts up to 256 tokens per predicate, excluding
the outer parentheses. It omits table checks with trailing conflict clauses.

This schema checks each sensor reading against its own limits and applies a fractional calibration threshold.

```sql
CREATE TABLE measurements (
    low INTEGER,
    high INTEGER,
    reading INTEGER,
    calibration REAL CHECK (calibration BETWEEN -0.5 AND 1.25),
    CHECK (low <= high AND reading BETWEEN low AND high)
);
```

Constraint names are discarded. If any part of a CHECK predicate is unsupported,
the whole predicate is omitted. Supported parts of that predicate are not retained
separately. Review the destination schema and supply any required omitted behavior.
Retained checks are validated against the imported rows before publication. A
violation rolls back the import across all selected tables and batches.

## Defaults and indexes

Compatible inert literal defaults are preserved when their value, after source affinity, can be represented exactly by the inferred destination type. Supported literals include null, numeric, quoted text and blob values. Integer defaults promoted to DOUBLE must be exactly representable, and real defaults must be finite. Unsupported expressions and incompatible or lossy defaults are omitted. This affects future inserts, so inspect the destination schema and supply any required replacement behavior explicitly.

A single literal may be wrapped in parentheses. For example, `mask INTEGER DEFAULT ((0xA_B))` supplies `171` to older SQLite rows that predate the column and to new destination rows that omit it. An explicit `NULL` remains null when the column allows it. Parentheses inside quoted strings remain part of the value. The importer does not evaluate functions, arithmetic or SQL statements in a default clause.

### Preview or require explicit indexes

Use the same immutable snapshot and table selection for inspection and import. This example runs independently of the first import.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
await using var source = await SqliteSnapshot.OpenAsync("export.sqlite", token);
var destination = new Database();

string[] selected = ["devices", "readings"];
var preview = await SqliteMigration.InspectIndexesAsync(source, selected, token);
foreach (var item in preview)
{
    Console.WriteLine($"{item.Index.TableName}.{item.Index.Name} rebuildable = {item.CanRebuild}");
}

var committed = await SqliteMigration.ImportTablesAsync(
    destination, source, selected, batchRows: 1024,
    indexMode: SqliteIndexImportMode.RequireAll, cancellationToken: token);
```

The preview reads schema definitions in catalog order. It excludes automatic constraint indexes and indexes on unselected tables. It does not profile rows, so it cannot determine the eventual destination type of an equality guard column or predict invalid data, destination conflicts or later build failures. Grouped references such as `((sensor) COLLATE BINARY)` qualify when the effective collation is binary. The importer checks column references against the selected source table. A Boolean literal such as `TRUE` qualifies as a column reference only when that column exists. When a key has several explicit collations, the last one determines its comparison.

A partial index such as `CREATE UNIQUE INDEX by_sample ON samples(device, tick) WHERE device IS NOT NULL AND tick IS NOT NULL` can be rebuilt as an ordinary unique index. Both destination index types omit keys with any null component. Every complete tuple therefore meets the source predicate, and repeating a tuple with a missing tick remains legal. This translation preserves lookups and uniqueness for complete keys. It does not preserve the original filter text or the physical entries for incomplete tuples. Queries for null keys still need to examine the table.

For this reduction, the filter may combine `IS NOT NULL`, `NOT NULL`, `NOTNULL` and `IS DISTINCT FROM NULL` tests with parentheses, `AND` and `OR`. Every tested column must belong to the index.

A single `IS NULL` or `IS NOT NULL` test on a non-key column is retained as a partial index instead. For example, `CREATE UNIQUE INDEX current_device ON readings(device) WHERE archived IS NULL` enforces uniqueness only for included rows with a complete key. Rows outside the filter and keys containing null are omitted from the destination index. The destination maintains membership when rows change, and preserves the predicate in index metadata, export and durable recovery. Index lookups are eligible only when recognized query conjuncts establish that matching rows satisfy the predicate; other queries can scan the table.

A single equality test such as `WHERE active = 1` can also be retained when the SQLite column has INTEGER affinity and profiling gives it a `BIGINT` destination. The constant must be a signed decimal integer in the destination storage range. Native partial index definitions support a single equality test on an `INTEGER` or `BIGINT` column, with a signed decimal constant in that column's range. Grouped or compound retained predicates, alternate SQLite null-test spellings and general computed terms remain unsupported.

### Text expression indexes

A source index on `lower(label)`, `upper(label)`, `trim(label)`, `ltrim(label)` or `rtrim(label)` can be rebuilt when the operand has SQLite TEXT affinity and the imported column stores VARCHAR. A key can combine these calls with ordinary fields. The importer expects the standard SQLite functions and binary comparison of the result. An application-defined override is outside this contract. A column's inherited collation does not apply to its case conversion.

The destination uses `SQLITE_LOWER` and `SQLITE_UPPER` to preserve ASCII-only conversion. For example, `SQLITE_LOWER('ÉCOLE')` returns `École`, while native `LOWER('ÉCOLE')` returns `école`. This distinction matters for uniqueness. Use the same function in a query to enable a lookup.

```sql
CREATE TABLE devices (site INTEGER, label VARCHAR, retired INTEGER);
CREATE UNIQUE INDEX active_name ON devices (site, SQLITE_LOWER(label))
    WHERE retired IS NULL;
INSERT INTO devices VALUES (7, 'ÉCOLE', NULL);
SELECT label FROM devices
    WHERE site = 7 AND SQLITE_LOWER(label) = 'École' AND retired IS NULL;
```

The mapped functions `SQLITE_TRIM`, `SQLITE_LTRIM` and `SQLITE_RTRIM` remove only ASCII spaces from both ends, the left or the right. A nonbreaking space remains significant. Native `TRIM`, `LTRIM` and `RTRIM` strip Unicode space separators by default. Index terms accept one column argument. Calls with a second argument specifying a custom set of characters remain unsupported as index terms.

Native indexes also accept `LOWER`, `UPPER`, `TRIM`, `LTRIM` and `RTRIM` on text. A direct equality to a quoted string can probe a transformed key when every other key term is constrained and the predicate establishes index membership. A plain label equality cannot use the transformed term. Null components stay outside the index. Updates, deletes, checkpoints, schema changes and database exports retain the transformation. Unsupported operations such as nested functions or arithmetic remain outside this translation. Inspection checks the declaration. The final storage check occurs during import, where `Supported` skips incompatible keys and `RequireAll` rejects them before publication.

Use `RequireAll` directly when no preview is needed. It checks the selected explicit indexes in the same catalog pass as table selection and throws `NotSupportedException` before profiling rows if a definition is unsupported. An equality guard also requires a compatible profiled destination type; if that check fails, `RequireAll` fails before publication. This protects against silently dropping a partial unique index. The default `Supported` mode skips unsupported definitions, including equality guards whose profiled destination is incompatible. Neither mode guarantees identical source ordering, constraint translation or support for every SQLite feature.

After loading rows, the importer rebuilds supported explicit secondary indexes on the selected tables before publishing them. Simple column lists, including unique indexes, are recognized. Each indexed column must use `BINARY` collation, either inherited from its declaration or specified by the index. `ASC` and `DESC` are accepted in the source definition, but direction is not retained as an index ordering guarantee. Automatic indexes, unsupported expression indexes, other partial indexes and indexes with nonbinary collations are omitted by default. Review source column collations and the resulting indexes before relying on their semantics.

The importer parses supported defaults and index definitions and constructs destination metadata. It does not execute arbitrary source schema SQL. By default unsupported defaults and indexes are skipped, so their absence is not proof that the source did not declare them. Index build errors or name collisions fail the import before publication. Tables, data and rebuilt indexes publish together in the same atomic transaction.

Triggers and other unsupported source schema behavior are not recreated. Review the imported schema and define any required destination behavior separately. Use the [typed migration APIs](SqliteMigration.md) when application-owned row conversion or an explicitly registered typed destination is required.
