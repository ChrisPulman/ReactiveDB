# Virtual generated columns

Declare an expression with `GENERATED ALWAYS AS`. The optional `VIRTUAL` keyword makes the storage policy explicit.

```sql
CREATE TABLE lines (
    quantity INTEGER,
    unit_price DECIMAL(10,2),
    total DECIMAL(15,2) GENERATED ALWAYS AS (quantity * unit_price) VIRTUAL
);
INSERT INTO lines VALUES (2, 3.50);
UPDATE lines SET quantity = 3 RETURNING total;
```

Positional inserts and COPY FROM skip generated fields. An explicit assignment to a generated field fails, including an explicit DEFAULT. A table can still receive an entire default row with INSERT DEFAULT VALUES.

Declare the result type for checked conversion, or omit it when the scalar expression carries type metadata. Generated fields may read later fields. Binding rejects cycles, missing inputs, volatile calls, subqueries, aggregates and windows. A generated column cannot have its own default. STORED is unsupported.

Each row version computes the fields in dependency order after converting its ordinary inputs. Keys, checks, indexes, views and RETURNING read those same values. COPY TO includes the computed results. EXPORT DATABASE retains the declaration and writes ordinary inputs so IMPORT DATABASE can recompute the fields. COPY FROM and database export require at least one ordinary field.

## Recovery

A checkpoint with persistent generated fields uses `ReactiveDB/Checkpoint5`. A journal segment uses `ReactiveDB/WAL4` when either the previous or resulting persistent catalog contains such fields. This includes the segment removing the final generated field. Subsequent ordinary writes use Checkpoint4 and WAL3 again. Temporary tables alone do not change the format.

The table declaration retains the expression. Recovery rebuilds dependencies from that declaration. Row arrays contain ordinary cells in declaration order, with the usual leading identity for keyless tables. Journal upserts and deleted rows use the same layout. Older readers that lack support for these payload versions must be upgraded before opening such a database.

A generated value can depend on time zone rules. When a file was written with another IANA release, it is [computed again with the embedded rules](ZoneMetadata.md#files-of-another-release) when the file opens.
