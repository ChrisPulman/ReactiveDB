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

`generate_subscripts(list, 1)` produces one-based root positions as signed 64-bit integers. Dimension 1 is supported. For a nested list, these positions describe the outer list only.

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

## Benchmark

`ListRelationBenchmarks` compares two queries over the same 128 integer literals. Setup validates row counts and checksums. Both measurements include binding and collecting all output rows.

| Query shape | Mean | Allocated |
| --- | ---: | ---: |
| Side-by-side projection with `UNNEST` and `generate_subscripts` | 146.57 µs | 107.52 KB |
| `FROM UNNEST` with `WITH ORDINALITY` | 99.75 µs | 96.67 KB |

These are Windows x64 .NET 10 in-process measurements with three warmups and six iterations. The projection binds two copies of the list literal. The table function binds one. Combining alias assignment and numbering removed a second dictionary per output row. The earlier two-stage implementation allocated 124.47 KB on this workload.
