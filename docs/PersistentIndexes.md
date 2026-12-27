# Spatial, vector and collated indexes

These indexes belong to a SQL table. They follow every INSERT, UPDATE, DELETE, MERGE, rollback and snapshot of the table.

```sql
CREATE INDEX [IF NOT EXISTS] name ON table USING RTREE (geometry_column);
CREATE INDEX [IF NOT EXISTS] name ON table USING HNSW (vector_column) [WITH (option = value, ...)];
CREATE INDEX [IF NOT EXISTS] name ON table (text_column COLLATE collation);
REINDEX name;
DROP INDEX [IF EXISTS] name;
SELECT * FROM reactivedb_index_methods();
```

Each index has one column and cannot be `UNIQUE`. `CREATE INDEX` and `REINDEX` build the index before they return. `REINDEX` accepts only these three index kinds, because ordinary indexes are always current. A column with one of these indexes cannot be dropped until the index is dropped.

`reactivedb_indexes()` lists the declarations. `reactivedb_index_methods()` also lists the version, the status, the size estimate and the recall. The status is `ready`, `built on first use` or `requires rebuild`.

## Spatial index

An `RTREE` index requires a `GEOMETRY` column. A query uses it when the filter is a conjunction, one part is `ST_Intersects`, `ST_Contains` or `ST_Within` with the column and a constant, and every other part is a simple column comparison or another indexed spatial predicate. The query then evaluates the complete filter on the candidate rows, so the result is the same as the result of the sequential scan. Use ORDER BY when the row order matters.

The index is used only when every stored geometry has a kind that the predicate accepts. Otherwise the sequential scan runs and reports the same error as without the index. Joins, sampled tables and the WHERE clause of UPDATE, DELETE and MERGE use the sequential scan.

## Vector index

An `HNSW` index requires a fixed-size `FLOAT` or `DOUBLE` array column. The result can miss near rows, so a query uses the index only when it asks for an approximate result:

```sql
SELECT id FROM items ORDER BY embedding <-> [0.1, 0.2, 0.3] LIMIT 10 APPROXIMATE;
```

| Option | Default | Range | Meaning |
|---|---|---|---|
| `metric` | `'l2'` | `'l2'`, `'cosine'`, `'inner_product'` | Distance of the index |
| `m` | 16 | 2 to 64 | Links of each vector |
| `ef_construction` | 128 | `m` to 65536 | Candidates during the build |
| `ef_search` | 64 | 1 to 65536 | Smallest number of candidates during a search |
| `recall` | 0.95 | above 0, at most 1 | Declared recall |
| `seed` | 0 | 0 to 2147483647 | Seed of the graph and of the calibration |

The first ORDER BY term must be a distance of the index metric in the direction that returns the nearest rows first:

| Metric | Ascending | Descending |
|---|---|---|
| `l2` | `<->`, `array_distance`, `list_distance` | |
| `cosine` | `<=>`, `array_cosine_distance`, `list_cosine_distance` | `array_cosine_similarity`, `list_cosine_similarity` |
| `inner_product` | `array_negative_inner_product`, `array_negative_dot_product` and the `list_` forms | `array_inner_product`, `array_dot_product` and the `list_` forms |

Queries with WHERE, GROUP BY, DISTINCT, aggregates, windows, joins, samples or NULLS FIRST use the exact scan, also with `APPROXIMATE`. The same applies when the page needs more rows than there are vectors, or when an output column hides the vector column by using its name. `EXPLAIN` shows `scan = vector index`, `declared_recall`, `measured_recall` and `search_breadth`, or `approximate = False` for an exact scan.

After each build the engine compares the graph with an exact search for 128 calibration queries and 10 neighbors. It doubles the search breadth until the measured recall is halfway between the declared recall and 1, or until the search is exact. The declared recall is an average for queries that resemble the stored vectors. It is not a guarantee for one query.

The query computes the exact distance of each candidate from the stored values. The index itself ranks single-precision components, also for `DOUBLE` columns. Rows with equal vectors are returned in primary key order, or in insertion order without a primary key. An exact scan has no defined order for equal distances, so add the key to ORDER BY there.

Writes and queries with a wrong number of components, a null or non-finite component, or a zero vector for `cosine` are rejected. A null vector is accepted and never returned by the index.

## Collated index

A collated index answers `column COLLATE name = 'text'` and `column = 'text' COLLATE name` with the same collation. It does not answer ranges, lists or ORDER BY. See [Locale collations](LocaleCollations.md) for the locale names and the pinned data.

## Storage and versions

The file stores the declaration of each index and its version, not the derived structure. Recovery restores the declarations from the journal and the checkpoint. Collated indexes are built during recovery. Spatial and vector indexes are built by the first query that uses them, so that query takes longer. The build is deterministic. The same rows give the same graph, the same results and the same measured recall after a reopen.

A changed row is compared directly until 256 rows, or one eighth of the index, have changed. The next query then builds the structure again.

Checkpoint payload version 9 and journal payload version 8 are written only when a persistent table has one of these indexes. Files without them keep their earlier version. See [Future storage versions](forward-version-rejection.md).

An index whose version differs from the version of the engine is never read:

- A spatial or collated index is skipped. The sequential scan returns the correct rows, and `EXPLAIN` shows `scan_rejected`.
- A vector query with `APPROXIMATE` fails with an error that names the index and the `REINDEX` statement.

The version of a locale index is the version of the locale data. A damaged declaration, or a stored vector that the index cannot rank, stops recovery with `InvalidDataException`.
