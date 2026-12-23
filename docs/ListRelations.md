# List relations

Use `UNNEST` in `FROM` to turn list elements into rows. Alias the relation and its output columns so later expressions can refer to them explicitly.

```sql
SELECT u.item
FROM UNNEST([10, 20, NULL]) AS u(item)
```

This returns three rows, including the null element. Null lists and empty lists contribute no rows.

## Referencing an earlier relation

A list relation can refer to a preceding relation. A comma provides implicit lateral evaluation for each input row.

```sql
SELECT t.id, u.item
FROM (VALUES (1, [10, 20]), (2, [30])) AS t(id, items),
     UNNEST(t.items) AS u(item)
ORDER BY t.id, u.item
```

The equivalent explicit cross join uses `LATERAL`.

```sql
SELECT t.id, u.item
FROM (VALUES (1, [10, 20]), (2, [30])) AS t(id, items)
CROSS JOIN LATERAL UNNEST(t.items) AS u(item)
ORDER BY t.id, u.item
```

Use a left lateral join to retain input rows when the expansion has no matching elements.

```sql
SELECT t.id, u.item
FROM (VALUES (1, [10, 20]), (2, []), (3, NULL)) AS t(id, items)
LEFT JOIN LATERAL UNNEST(t.items) AS u(item) ON TRUE
ORDER BY t.id, u.item
```

The empty and null lists each produce a retained row with a null `item`. An `ON` condition can also reject expanded elements while preserving the input row when none match.

## Tracking element positions

`WITH ORDINALITY` adds a one-based position column after the element column. Positions use signed 64-bit integers, represented as `long` in .NET. Ordinality resets for each input list and is assigned before filtering.

```sql
SELECT t.id, u.item, u.position
FROM (VALUES (1, [10, 20, 30]), (2, [40, 50])) AS t(id, items)
CROSS JOIN LATERAL UNNEST(t.items) WITH ORDINALITY AS u(item, position)
WHERE u.item >= 20
ORDER BY t.id, u.position
```

The surviving positions for input 1 are 2 and 3. Input 2 starts again at position 1.

## Generating subscripts

`generate_subscripts(list, dimension)` produces one-based positions for the selected dimension as signed 64-bit integers. Dimension 1 describes the outer list, dimension 2 its immediate sublists, and so on. The dimension is an exact numeric integer from 1 through 256 and may be an expression evaluated for each input row.

```sql
SELECT t.id, s.position, t.items[s.position] AS item
FROM (VALUES (1, [10, 20]), (2, [30])) AS t(id, items),
     generate_subscripts(t.items, 1) AS s(position)
ORDER BY t.id, s.position
```

The explicit cross lateral form is also available.

```sql
SELECT t.id, s.position
FROM (VALUES (1, [10, 20]), (2, [30])) AS t(id, items)
CROSS JOIN LATERAL generate_subscripts(t.items, 1) AS s(position)
ORDER BY t.id, s.position
```

A left lateral join preserves rows with no generated positions.

```sql
SELECT t.id, s.position
FROM (VALUES (1, [10, 20]), (2, []), (3, NULL)) AS t(id, items)
LEFT JOIN LATERAL generate_subscripts(t.items, 1) AS s(position) ON TRUE
ORDER BY t.id, s.position
```

Null and empty lists generate no subscripts. A null element still occupies a position. See [query list expressions](Queries.md#lists-and-unnest) for list construction, indexing and projection expansion.

For a rectangular nested list, the selected dimension supplies its common extent. For example, the second dimension below has three positions, 1 through 3:

```sql
SELECT s.position
FROM generate_subscripts([[10, 20, 30], [40, 50, 60]], 2) AS s(position)
ORDER BY s.position
```

The dimension can vary with each row. This example produces positions 1 and 2 for the first row, and positions 1, 2 and 3 for the second:

```sql
SELECT t.id, s.position
FROM (VALUES (1, 1), (2, 2)) AS t(id, dimension)
CROSS JOIN LATERAL generate_subscripts([[10, 20, 30], [40, 50, 60]], t.dimension) AS s(position)
ORDER BY t.id, s.position
```

Null sublists are ignored when determining an inner extent. If the requested extent is ragged or missing, generation fails with `FormatException`. A null list or empty root produces no positions. Invalid dimensions, including null, non-integral values and values outside 1 through 256, are rejected.

## Inspecting dimensions

`ARRAY_LENGTH(list)` returns the outer length. `ARRAY_LENGTH(list, dimension)` returns the selected extent. `ARRAY_LOWER(list, dimension)` and `ARRAY_UPPER(list, dimension)` return its one-based bounds, and `ARRAY_NDIMS(list)` returns the observed number of dimensions. These scalar functions return SQL `INTEGER` values.

```sql
SELECT ARRAY_LENGTH([[1, 2, 3], [4, 5, 6]], 2) AS width, -- 3
       ARRAY_LOWER([[1, 2, 3], [4, 5, 6]], 2) AS first_index, -- 1
       ARRAY_UPPER([[1, 2, 3], [4, 5, 6]], 2) AS last_index, -- 3
       ARRAY_NDIMS([[1, 2, 3], [4, 5, 6]]) AS dimensions -- 2
```

An empty extent has length 0 and null lower and upper bounds. A missing or ragged extent returns null for its length and bounds. Earlier rectangular dimensions remain available even if a deeper dimension is ragged. `ARRAY_NDIMS` returns null for ragged or mixed-depth lists. An empty list or a list containing only null elements has observed rank 1, since no deeper extent is present. Null sublists do not contribute to an inner extent when other sublists provide it. A null input list returns null from these scalar functions, as does a null dimension argument.

```sql
SELECT ARRAY_LENGTH([[], []], 2) AS empty_length, -- 0
       ARRAY_UPPER([[], []], 2) AS empty_upper, -- NULL
       ARRAY_LENGTH([[1], [2, 3]], 1) AS outer_length, -- 2
       ARRAY_LENGTH([[1], [2, 3]], 2) AS ragged_length, -- NULL
       ARRAY_LENGTH([NULL, [1, 2]], 2) AS known_inner_length -- 2
```

## Benchmark

`ListRelationBenchmarks` compares two queries over the same 128 integer literals. Setup validates row counts and checksums. Both measurements include binding and collecting all output rows.

| Query shape | Mean | Allocated |
| --- | ---: | ---: |
| Side-by-side projection with `UNNEST` and `generate_subscripts` | 146.57 µs | 107.52 KB |
| `FROM UNNEST` with `WITH ORDINALITY` | 99.75 µs | 96.67 KB |

These are Windows x64 .NET 10 in-process measurements with three warmups and six iterations. The projection binds two copies of the list literal. The table function binds one. Combining alias assignment and numbering removed a second dictionary per output row. The earlier two-stage implementation allocated 124.47 KB on this workload.
