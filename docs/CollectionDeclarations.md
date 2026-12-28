# Collection result declarations

Collection expressions can carry their declared result type into
`CREATE TABLE AS SELECT` (CTAS), even when the input has no rows or every
result is null. The declaration comes from the bound expression and its input
types. It does not require evaluating a row or changing the collection values.

```sql
CREATE TABLE source_lists (
    numbers BIGINT[3], labels VARCHAR[], attributes MAP(VARCHAR, BIGINT)
);

CREATE TABLE empty_results AS
SELECT list_sort(numbers) AS sorted,
       list_grade_up(numbers) AS positions,
       list_distinct(numbers) AS distinct_values,
       list_resize(numbers, 4) AS resized,
       list_select(numbers, [2, 1]) AS selected,
       list_zip(numbers, labels) AS paired,
       map_keys(attributes) AS keys,
       map_values(attributes) AS vals,
       list_filter(numbers, lambda x: x > 0) AS positive,
       list_min(numbers) AS minimum
FROM source_lists;

SELECT name, type FROM pragma_table_info('empty_results') ORDER BY cid;
```

The source is empty, but `sorted`, `distinct_values`, `resized`, `selected`
and `positive` are declared `BIGINT[]`. `positions` is `BIGINT[]`, containing
one-based sort positions when values are present. `paired` is a list of
`TUPLE(BIGINT, VARCHAR)`, `keys` is `VARCHAR[]`, `vals` is `BIGINT[]`, and
`minimum` is `BIGINT`. Variable-length results use `[]` even when the input
is a fixed array.

The same type retention applies when the source contains rows whose
collection values are null:

```sql
INSERT INTO source_lists VALUES (NULL, NULL, NULL);
CREATE TABLE null_results AS
SELECT list_sort(numbers) AS sorted, map_values(attributes) AS vals,
       list_min(numbers) AS minimum
FROM source_lists;
```

These result columns keep their declarations, while their values are SQL
NULL. A null collection, an empty collection and a collection containing null
elements remain distinct values. List extrema keep their element type and a list of sort positions
uses BIGINT elements. For typed numeric lists and fixed arrays, [sums and averages](ListAggregates.md)
use the same widened SQL declarations as grouped reductions.

## Aggregate names that vary by row

`list_aggregate` and its aliases bind a literal aggregate name once. Any other
name expression, such as a column or a function call, can select a different
result type on each row. These calls declare `VARIANT`, for empty, all-null and
populated inputs. A name of `NULL` or an unknown name is still an error when a
row is evaluated.

```sql
CREATE TABLE requests (samples INTEGER[], operation VARCHAR);
INSERT INTO requests VALUES ([1, 2], 'sum'), ([3], 'list');
CREATE TABLE answers AS
SELECT list_aggregate(samples, operation) AS answer FROM requests;
```

`answer` is a `VARIANT` column that holds 3 and `[3]`. A direct query returns
the original values, so arithmetic and comparisons work there. After the values
are stored, cast them before arithmetic, for example `CAST(answer AS BIGINT)`.
To store a specific type, cast the call in the `SELECT` list.

A stored `VARIANT` cannot hold a map, an `INTERVAL` or a `TIME WITH TIME ZONE`.
A dynamic name that selects `histogram` therefore fails when the table is
created. Use the literal name for that operation.

`COALESCE`, `CASE`, `UNION` and `JOIN ... USING` accept a `VARIANT` together
with another type. Their result is `VARIANT`, and the other values are not
converted.

The result type is retained only when it can be established from the bound
inputs and operation. Unknown element types and incompatible inputs have no
declared type, so [CTAS](structural-ctas.md) fails and asks for a `CAST`. For example, a zip needs known element
types for each input, and a resize fill value must have a compatible known
type. The declarations do not change the behavior of sorting, selection,
padding, filtering, null propagation or aggregation. See [list
functions](ListFunctions.md), [list lambdas](ListLambdas.md) and [list
aggregates](ListAggregates.md) for value semantics and operation limits.
