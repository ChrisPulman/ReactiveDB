# Storage inspection

ReactiveDB exposes storage inspection through PRAGMA commands and queryable relations (§20.5). Database reports list the primary catalog first and then attached aliases in ordinal order. A connection captures the participating catalogs at query binding. Disk measurements occur during enumeration.

## Database size

```sql
PRAGMA database_size;
SELECT * FROM pragma_database_size();
SELECT * FROM reactivedb_database_size();
```

`PRAGMA database_size` returns `database_name`, `database_size`, `block_size`, `total_blocks`, `used_blocks`, `free_blocks`, `wal_size`, `memory_usage`, and `memory_limit`. The size, WAL, and memory usage values are display strings. `memory_limit` is NULL because ReactiveDB does not expose a configured memory limit.

`pragma_database_size()` uses the same display strings as the command, with binary units and up to two decimal places. `reactivedb_database_size()` returns numeric byte counts for filtering and arithmetic. Block fields are Int64 (`long`). `total_blocks` and `used_blocks` describe allocated blocks and are equal. `free_blocks` is zero. The counts describe whole database blocks in the file, including headers and retained generations. They exclude filesystem allocation overhead. Memory and empty catalogs use zero for disk fields. Legacy checkpoints count as one block spanning the file. `RDBPAGE1` blocks are 4 KiB. `RDBRX003` blocks and the blocks of [encrypted files](EncryptedStorage.md) are 16 KiB.

## Metadata summary

```sql
PRAGMA metadata_info;
SELECT * FROM pragma_metadata_info();
```

The command and relation expose the same summary.

| Column | Meaning |
| --- | --- |
| `database_name` | Database identity |
| `format` | `Memory`, `Empty`, `Legacy`, `RDBPAGE1`, `RDBRX003`, or `Encrypted` |
| `checkpoint_bytes` | Measured checkpoint file bytes |
| `block_size` | Allocation block size |
| `total_blocks` | Allocated block count |
| `wal_bytes` | Measured WAL file bytes |
| `memory_bytes` | Estimated in-memory cell-reference bytes |
| `table_count` | Number of stored tables, excluding views |
| `row_count` | Stored row count, excluding views |

All numeric columns use Int64 (`long`). `Memory` identifies an in-memory database. `Empty` identifies empty persistent storage. Other format labels identify the detected checkpoint format.

## Table storage information

```sql
PRAGMA storage_info('items');
PRAGMA storage_info(items);
SELECT * FROM pragma_storage_info('items');
SELECT * FROM pragma_storage_info('items', true);
SELECT * FROM pragma_storage_info('items', include_segment_info := true);
```

The command accepts a quoted table name or a simple unquoted identifier. The relation accepts a string table name and can appear in FROM or JOIN, allowing ordinary projection and filtering. Escape an apostrophe in a table name by doubling it inside the string literal.

The relation's optional Boolean argument enables detailed segment information. It defaults to false and also accepts the named form `include_segment_info := true` (or false). A table has one logical row range per top-level column. Column IDs start at zero in declaration order and paths use the ID in brackets. Nested values stay in their parent column. Row group and segment IDs are zero. The range starts at zero and `count` is the snapshot row count, including zero for empty tables.

The live row store reports uncompressed logical values with inline validity. The optional `segment_info` field describes this layout. The checkpoint stores a database image without individual persistent column segments, so `persistent` is false and the physical block fields are NULL even after checkpointing. Statistics and update flags are NULL when unavailable. Views have no base storage and are rejected.

## Interpreting measurements

The memory estimate is `rows * columns * IntPtr.Size`, summed across stored tables. It estimates cell-reference storage, excluding referenced object payloads, indexes, collection overhead, and runtime allocations. It is not process working-set usage.

Checkpoint and WAL bytes are measured from disk during enumeration. WAL totals include published segments retained after a checkpoint. A change to the journal set or checkpoint length or timestamp during measurement raises an I/O error. Totals can differ between separate enumerations as writes and checkpoints occur. Logical table statistics and memory estimates should not be interpreted as physical per-table disk allocation.
