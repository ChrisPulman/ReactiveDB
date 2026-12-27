# Bounding recursive queries

Use these session settings to limit the work a recursive common table expression can produce. Each accepts a positive integer up to 2,147,483,647. Changes affect subsequent statements on the same database handle. Reopening a file restores the defaults.

| Setting | Default | What counts |
| --- | ---: | --- |
| `recursive_max_iterations` | 1,000,000 | Last permitted generation after the anchor |
| `recursive_max_rows` | 10,000,000 | Candidates produced by the anchor and every recursive step |
| `recursive_max_bytes` | 268,435,456 | Cumulative logical size of those candidates |

```sql
SET recursive_max_iterations = 3;
SET recursive_max_rows TO 4;

WITH RECURSIVE r(n) AS (
  SELECT 1
  UNION ALL
  SELECT n + 1 FROM r WHERE n < 4
)
SELECT n FROM r ORDER BY n;

SELECT current_setting('recursive_max_rows');
RESET recursive_max_iterations;
RESET recursive_max_rows;
```

This returns 1 through 4. The anchor is generation zero and the last row is generation three. The empty termination probe costs nothing. Changing the predicate to `n < 5` raises an `InvalidOperationException` naming the exceeded setting. A streaming reader may have consumed earlier rows before receiving the error. A failed insert rolls back its statement. An early consumer stop avoids work the plan has yet to request.

Each scan gets fresh counters. Mutually recursive members share a budget within their group. Duplicate candidates, keyed replacements and unchanged values count even when they do not reach the result. Inspect the effective and default values with `SELECT * FROM reactivedb_settings()`.

## Logical byte accounting

A row or struct costs 16 bytes plus 8 per field, the UTF-16 bytes of each field name and each value's size. Lists and tuples cost 16 plus 8 per element and maps cost 16 plus 16 per pair. Add the size of every nested value, including keys and repeated references. Variants cost 16 plus their nested payload. Tagged unions cost 16 plus the UTF-16 label and member. Nesting beyond 32 levels fails with a byte-limit error.

Null has no payload. Strings use two bytes per UTF-16 code unit, blobs and packed bit strings use their byte length, BIGNUM uses its signed byte count and exact decimals use 20 bytes. Other scalar values cost 16 bytes. For example, one integer field named `n` costs 42 bytes in total.

These charges measure cumulative candidate work. They do not bound process memory, temporary allocations inside a step or the time a step spends producing its first row. Supply a cancellation token to bound execution time.

## Physical buffering

A finite `query_memory_bytes` selects packed batches for ordinary recursive `UNION` and `UNION ALL`, including mutually recursive components. Recursive generations, distinct history, and shared recursive output draw from the statement account. Small buffers stay in memory. Larger generations and replay buffers use packed spill blocks, and distinct history uses partitioned spill keys. All members advance together after their steps finish reading the preceding generation.

Candidates are charged to the logical limits before duplicate admission. A streaming scan can stop at an early `LIMIT`. Volatile recursive results replay through one producer per execution. Explicit materialization of a pure recursive definition finishes the producer before returning its first row.

Rows and distinct keys must fit their respective packed workspaces and use values supported by the spill codec. Insufficient workspace reports `query_memory_bytes`. Spill blocks share the statement's `query_spill_bytes` quota and the engine releases owned files when the statement finishes or the consumer disposes its scan.

`USING KEY` relations keep their keys in memory for up to a quarter of the budget. Larger state moves to four hash partitions, and each generation folds one partition at a time. Replacement order, convergence and reduction results are the same as without a budget. Keyed state needs a budget of at least 8 KiB before it can spill, and wide rows need more. A smaller budget fails with an error that names `query_memory_bytes`. `buffer_max_rows` counts new keys when a generation is published.

A `USING KEY` reduction can spill when its state has a fixed size: `COUNT`, `SUM`, `AVG`, scalar `MIN` and `MAX`, `FIRST`, `LAST`, `ANY_VALUE`, `BOOL_AND`, `BOOL_OR`, variance and standard deviation. Reductions that retain their inputs, such as `LIST` and `MEDIAN`, keep the whole component on the row engine. Their keyed state is not charged to the budget.

`EXPLAIN` reports `recursion_execution` as `packed-batch-spill` for bounded plans. It reports `row` for unlimited queries and for components with a reduction that cannot spill.
