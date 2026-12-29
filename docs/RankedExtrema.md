# Ranked minimum and maximum

`MIN(value, n)` returns up to `n` smallest non-null values as an ascending
list. `MAX(value, n)` returns up to `n` largest non-null values as a
descending list. Duplicates are retained unless `DISTINCT` is specified. Equal
values retain their input order. If fewer than `n` values contribute, the list
contains those available. An empty or all-null input returns SQL NULL.

```sql
SELECT g, min(v, 2) AS smallest, max(v, 2) AS largest
FROM (VALUES ('a', 5), ('a', 1), ('a', 1), ('b', 3), ('b', 2)) t(g, v)
GROUP BY g ORDER BY g;
-- a: [1, 1], [5, 1]
-- b: [2, 3], [3, 2]
```

The count must be a positive integer no greater than 2,147,483,647. It may be
an integer literal or a constant integer expression with arithmetic,
parentheses and integer casts, such as `1 + 1` or `CAST(2 AS INTEGER)`.
The expression must evaluate to an integer in range. Column references,
function calls, nulls, fractional results and invalid or overflowing counts
are rejected. For example, use integer division `//` when the count calculation
requires an integer quotient. Ordinary one-argument `MIN` and `MAX` retain
their scalar results. With the count argument, even `n = 1` produces a list.

The input type `T` determines the result declaration `T[]` when it is known,
including empty and all-null CTAS inputs. A result whose input declaration is
unknown needs a `CAST` in `CREATE TABLE AS`. `FILTER` and `DISTINCT` apply to the
aggregate's input before selecting the ranked values.

Ranked extrema also work in window frames. Each row receives the result for
its own frame, after any applicable frame exclusion and aggregate filter:

```sql
SELECT i, v,
       min(v, 2) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS smallest,
       max(v, 2) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS largest
FROM (VALUES (1, 5), (2, 1), (3, 3)) t(i, v)
ORDER BY i;
-- smallest: [5], [1, 5], [1, 3]
-- largest:  [5], [5, 1], [3, 1]
```

Selection retains at most `n` candidates per aggregate state. A strictly
improving sequence, such as increasing timestamps for MAX, uses a queue
with constant-time updates. When a value breaks that order, selection
switches to a worst-first heap with logarithmic updates. The result is a
detached list, sorted only when required. Storage grows with actual input
up to the count, so an oversized count does not reserve memory up front.
DISTINCT additionally tracks the unique input keys. An aggregate-local
ORDER BY resolves ties before the original input order.
