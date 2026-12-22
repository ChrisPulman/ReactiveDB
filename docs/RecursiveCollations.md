# Collations in recursive CTEs

A recursive CTE consists of an anchor and a recursive step joined by `UNION ALL` or `UNION`. Its output columns are aligned by position. Collation policies from corresponding anchor and step columns are merged by ordinal before execution. A policy supplied by either side applies to that output column. Incompatible explicit policies for the same ordinal cause a conflict instead of silently choosing one. Use compatible policies on both sides, or specify the intended policy on one side.

Collation controls comparisons and preserves original text. `NOCASE`, for example, can treat `a` and `A` as equal while retaining the original value. It also applies when a recursive output column is used in a later comparison, join, grouping, or ordering operation.

## Recursive UNION ALL

`UNION ALL` keeps duplicates. Bound the step so that it eventually produces no rows.

```sql
WITH RECURSIVE words(word, n) AS (
    SELECT 'MiXeD' COLLATE NOCASE, 1
    UNION ALL
    SELECT word, n + 1 FROM words WHERE n < 3
)
SELECT word, n FROM words WHERE word = 'mixed' ORDER BY n;
```

The three rows retain `MiXeD`. The inherited policy allows the filter to match `mixed`. A collation on a step output can also contribute the policy for its corresponding anchor output. It does not eliminate duplicate rows under `UNION ALL`.

## Recursive UNION

`UNION` removes rows already seen, comparing all output columns using their respective policies. This includes duplicates in the anchor and candidates produced by the recursive step. A new value in another column still makes a row distinct, so deduplication alone does not guarantee termination for an ever-changing sequence.

```sql
WITH RECURSIVE words(word) AS (
    SELECT v COLLATE NOCASE FROM (VALUES ('a'), ('A')) t(v)
    UNION
    SELECT word FROM words WHERE word = 'A'
)
SELECT word FROM words;
```

The anchor spellings compare equal, and the step produces no new distinct row. One representative spelling is returned.

## USING KEY

`USING KEY` identifies output columns by their declared CTE names. Their positions must align with the intended anchor and step expressions. Key comparisons use the policies of those output ordinals. Non-key columns are part of the keyed state as well. With `UNION`, unchanged state is not forwarded, and collated text is compared under its policy when determining whether state changed. A changed value can continue recursion. Use a bound or ensure the state converges.

```sql
WITH RECURSIVE progress(id, label, n) USING KEY (id) AS (
    SELECT 1, 'MiXeD' COLLATE NOCASE, 0
    UNION
    SELECT id, label, n + 1 FROM progress WHERE n < 3
)
SELECT id, label, n FROM progress WHERE label = 'mixed';
```

The final keyed state has `n = 3` and retains the label spelling. `UNION ALL` can forward repeated candidates even when the keyed state does not change, so explicitly bound it when needed.

## Mutual recursion and history reads

Mutually recursive CTEs can refer to each other. Each member has its own output columns and policies; each step reads the previous generation of the referenced member. The following bounded cycle produces `0`, `2`, and `4` from `a`:

```sql
WITH RECURSIVE
  a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 4),
  b(n) AS (SELECT i FROM range(0) t(i) UNION ALL SELECT n + 1 FROM a WHERE n < 4)
SELECT n FROM a ORDER BY n;
```

In keyed recursion, the ordinary CTE reference reads the working generation, while `recurring.<name>` reads the accumulated keyed state from the prior snapshot. In a mutual cycle, all steps in a generation see the same prior snapshot. The history columns carry the corresponding output policies, so comparisons against them use the same collation semantics.

```sql
WITH RECURSIVE progress(id, n) USING KEY (id) AS (
    SELECT 1, 0
    UNION ALL
    SELECT d.id, h.n + 1
    FROM progress d JOIN recurring.progress h ON d.id = h.id
    WHERE h.n < 3
)
SELECT id, n FROM progress;
```

This returns the final state `(1, 3)`. When using text keys or state columns in this pattern, place compatible collations on the aligned expressions in the anchor and step.
