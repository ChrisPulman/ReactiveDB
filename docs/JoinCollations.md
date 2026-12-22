# Collations in joins

A derived column retains its explicit text comparison policy when a join refers to it. A policy may originate in a subquery, CTE or view, and qualified column references retain it. A comparison uses the policy from either operand. If both have explicit policies, their canonical identities must agree. With neither policy, the existing default comparison applies. For example, `NOCASE.NOACCENT` and `NOACCENT.NOCASE` are compatible, but `NOCASE` and `BINARY` conflict. Conflicting policies raise `FormatException` (`Conflicting collations.`). Choose a common explicit policy when a different comparison is intended.

```sql
SELECT l.k AS left_key, r.k AS right_key
FROM (SELECT 'É' COLLATE NOCASE.NOACCENT AS k) l
JOIN (SELECT 'e' AS k) r ON l.k = r.k;
```

The keys match and the projected values retain their original spelling. The direct column equality hash join uses the same resolved policy for equality and hashing, so different spellings that compare equal can match. `USING` and `NATURAL JOIN` resolve each shared column independently.

```sql
SELECT *
FROM (SELECT 'Alpha' COLLATE NOCASE AS k) l
JOIN (SELECT 'alpha' AS k) r USING (k);

SELECT *
FROM (SELECT 'Alpha' COLLATE NOCASE AS k) l
NATURAL JOIN (SELECT 'alpha' AS k) r;
```

`USING` exposes each shared key once in `SELECT *`. `NATURAL JOIN` uses all common names and requires at least one. Prefer an explicit key list when schema changes must not alter the join condition.

## Nulls and multiple keys

Ordinary `=` comparisons do not match nulls, including in `USING` and `NATURAL JOIN`. `IS NOT DISTINCT FROM` is null-safe. Two null keys match, and non-null text uses the resolved collation.

```sql
SELECT l.k, r.k
FROM (SELECT v COLLATE NOCASE AS k FROM (VALUES ('A'), (NULL)) t(v)) l
JOIN (SELECT v AS k FROM (VALUES ('a'), (NULL)) t(v)) r
  ON l.k IS NOT DISTINCT FROM r.k;
```

For multiple keys, each comparison resolves its own policy. All key comparisons must match. A null in an ordinary equality component prevents a match even when another component is null-safe. Compound `ON` predicates can use a pairwise execution path, so their semantics should not be taken as a guarantee of a hash plan.

```sql
SELECT *
FROM (SELECT 'A' COLLATE NOCASE AS region, 'é' COLLATE NOACCENT AS code) l
JOIN (SELECT 'a' AS region, 'e' AS code) r USING (region, code);
```

## ASOF joins

ASOF resolves policies independently for equality partitions and the ordered comparison. The ordering policy controls which eligible right-hand value is nearest as well as whether values tie. `USING` treats the last key as the ordered `>=` comparison and earlier keys as equality partitions.

```sql
SELECT l.symbol, l.tick, r.tick AS matched_tick
FROM (SELECT 'ABC' COLLATE NOCASE AS symbol, 'b' COLLATE NOCASE AS tick) l
ASOF LEFT JOIN (SELECT 'abc' AS symbol, 'A' AS tick) r
  ON l.symbol = r.symbol AND l.tick >= r.tick;

SELECT *
FROM (SELECT 'ABC' COLLATE NOCASE AS symbol, 'b' COLLATE NOCASE AS tick) l
ASOF LEFT JOIN (SELECT 'abc' AS symbol, 'A' AS tick) r
  USING (symbol, tick);
```

Both examples match the partition case-insensitively and select `A` at or before `b` under `NOCASE`. Null ordering values never match. Ordinary equality excludes null partitions. Use `IS NOT DISTINCT FROM` in `ON` for null-safe partitions. Ties choose the first eligible right row in encounter order. Input without a defined order does not promise a particular winner.

ASOF `ON` requires exactly one ordering comparison (`>=`, `>`, `<=` or `<`). Additional comparisons must be equality or `IS NOT DISTINCT FROM` between opposite inputs, combined with `AND`. Unsupported predicates are rejected. Collations apply to text comparisons. Unsupported names and conflicting explicit policies fail binding. Collation metadata is not automatically inherited by scalar operations that produce new values. See [explicit COLLATE](explicit-collate.md) and [ASOF condition binding](sql-asof-binding.md) for the wider rules.
