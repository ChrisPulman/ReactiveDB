# Bracket indexing and slices

Lists, arrays and text support one-based bracket indexing and inclusive slices.
Negative positions count from the end, so `-1` is the last element. A single
out-of-range index returns SQL NULL. A slice clips bounds to the source and
returns an empty collection or empty text when no positions remain.

```sql
SELECT [1,2,3,4,5][2] AS item,
       [1,2,3,4,5][2:4] AS middle,
       [1,2,3,4,5][-3:-1] AS tail;
-- 2, [2,3,4], [3,4,5]
```

The bracket form is `value[start:end]` or `value[start:end:step]`. Bounds
are inclusive, and the default step is 1. Omitting an endpoint selects the
corresponding edge in the direction of the step. Use `-` as an omitted
end position before a step.

```sql
SELECT [1,2,3,4,5][:] AS whole,
       [1,2,3,4,5][:-:-1] AS reversed,
       [1,2,3,4,5][2:-:2] AS alternating;
-- [1,2,3,4,5], [5,4,3,2,1], [2,4]
```

Bounds and steps can be expressions evaluated for each row. A zero step
raises `FormatException`. An explicitly supplied SQL NULL source, bound or
step produces SQL NULL. Omitted endpoints use the corresponding source edges.
`::` followed by a recognized type is a cast within a bracket expression.
When both endpoints are omitted, `[::step]` is also accepted.

```sql
SELECT [1,2,3,4][1::INTEGER:3::INTEGER] AS first_three;
-- [1,2,3]
```

`list_slice(value, start, end[, step])` and `array_slice` provide named
forms. `list_extract(value, index)` and `array_extract` provide single-element
extraction, as does `list_element`. Named slice endpoints are explicit arguments, so a NULL endpoint
propagates NULL. Null elements within an otherwise valid list are retained.

Text positions count Unicode scalar values, including supplementary
characters as one position. They do not count grapheme clusters, which can
contain multiple scalar values. Text extraction and slicing both return text.

```sql
SELECT 'A😀éZ'[2:3] AS part,
       array_extract('A😀éZ', -2) AS item,
       list_slice('A😀éZ', 1, 4, 2) AS alternating;
-- '😀é', 'é', 'Aé'
```

These operations materialize their result. A list or array slice keeps the
known element declaration in a variable-length list. Unknown or dynamic input declarations can still rely on value
inference.
