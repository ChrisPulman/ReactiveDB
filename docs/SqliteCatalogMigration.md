# SQLite catalog migration

`SqliteMigration.ImportTablesAsync` imports selected tables from an immutable `SqliteSnapshot` into SQL tables in a `Database` or `DatabaseFile`. It profiles logical source rows first, then reads them again and inserts them in batches. All selected tables publish together in one destination transaction. An existing destination table is never overwritten.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
await using var source = await SqliteSnapshot.OpenAsync("export.sqlite", token);
var destination = new Database();

var result = await SqliteMigration.ImportTablesAsync(
    destination, source, new[] { "devices", "readings" },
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
  and `0.1` is omitted. Exponent notation is unsupported.

A numeric column can also use `[NOT] BETWEEN` and `[NOT] IN` with any mix of
compatible columns, literals and SQL nulls. With a numeric column on the left,
`IS` and `IS NOT` translate to `IS NOT DISTINCT FROM` and `IS DISTINCT FROM`.
The long spellings are also accepted. All imported column types support
`IS NULL`, `IS NOT NULL`, `ISNULL`, `NOTNULL` and `NOT NULL` within checks.
Combine predicates with `NOT`, `AND`, `OR` and parentheses.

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

After loading rows, the importer rebuilds supported explicit secondary indexes on the selected tables before publishing them. Simple column lists, including unique indexes, are recognized. Each indexed column must use `BINARY` collation, either inherited from its declaration or specified by the index. `ASC` and `DESC` are accepted in the source definition, but direction is not retained as an index ordering guarantee. Automatic indexes, expression indexes, partial indexes and indexes with nonbinary collations are omitted. Review source column collations and the resulting indexes before relying on their semantics.

The importer parses supported defaults and index definitions and constructs destination metadata. It does not execute arbitrary source schema SQL. Unsupported defaults and indexes are skipped, so their absence is not proof that the source did not declare them. Index build errors or name collisions fail the import before publication. Tables, data and rebuilt indexes publish together in the same atomic transaction.

Triggers and other unsupported source schema behavior are not recreated. Review the imported schema and define any required destination behavior separately. Use the [typed migration APIs](SqliteMigration.md) when application-owned row conversion or an explicitly registered typed destination is required.
