# Tagged unions in SQL

`UNION` describes a value with one active named member. Construct a value
with exactly one named argument to `UNION_VALUE`. When the argument type is
known, the expression carries a union declaration for that member.
`UNION_TAG` returns its canonical member name as VARCHAR.

```sql
CREATE TABLE messages (id INTEGER, body UNION(Number INTEGER, Text VARCHAR));
INSERT INTO messages VALUES (1, UNION_VALUE(number := 42)),
                            (2, UNION_VALUE(text := 'hello')),
                            (3, UNION_VALUE(number := NULL)),
                            (4, NULL);
SELECT id, UNION_TAG(body) AS tag, UNION_EXTRACT(body, 'text') AS text_value
FROM messages ORDER BY id;
-- (1, 'Number', NULL), (2, 'Text', 'hello'),
-- (3, 'Number', NULL), (4, NULL, NULL)
```

Member names match case-insensitively. A declared union uses its declaration's
spelling for the active tag. `UNION_EXTRACT` returns the active payload for a
matching name and NULL for a declared but inactive member. A null union also
returns NULL. A non-null union with an unknown requested member raises
`FormatException`. A union with an active NULL payload remains distinct from
a null union, as `UNION_TAG` shows above.

When the union declaration and requested member are known and the member name
is a literal, `UNION_EXTRACT` carries that member's type into the result
schema. This includes empty queries and inactive members. A dynamic member
name can vary by row, so its result has no declared type and needs a `CAST` in `CREATE TABLE AS`.

## Common types and implicit casts

Set operations and supported implicit choices such as `CASE` and `COALESCE`
can reconcile declared unions. Shared members are matched case-insensitively
and their payload types promote recursively. The common declaration keeps the
left operand's names and order, then appends new members from the right.
Selected values are converted to that declaration.

```sql
SELECT CAST(UNION_VALUE(number := 1) AS UNION(Number INTEGER, Text VARCHAR)) AS item
UNION ALL
SELECT CAST(UNION_VALUE(number := 2) AS UNION(NUMBER BIGINT, Flag BOOLEAN)) AS item;
-- Common type: UNION(Number BIGINT, Text VARCHAR, Flag BOOLEAN)
```

`can_cast_implicitly` reports whether every source member exists in the target
and its payload can be implicitly converted recursively. The target may add
members and may list them in a different order. It does not evaluate the
values passed to it.

```sql
SELECT can_cast_implicitly(CAST(NULL AS UNION(a INTEGER)),
                           CAST(NULL AS UNION(A BIGINT, text VARCHAR)));
-- true
```

Incompatible member types have no common declaration. Dynamic or unknown
declarations may use existing value inference. See [tuple and union
columns](tuple-union-columns.md) for storage, explicit conversion and nesting.
