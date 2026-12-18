# CONSTANT_OR_NULL

`constant_or_null(value, check [, ...])` returns `value` when every check is non-null, and null otherwise. The first argument must be a constant expression, and at least one check is required. Each check can have a different type; only its nullness matters.

The result retains the declared type of `value`, including for typed nulls and nested values. A literal untyped null among the checks yields the untyped null result type. For example, `constant_or_null(42, NULL::INTEGER)` is null with type `INTEGER`, while `constant_or_null(42, NULL)` has type `"NULL"`.

```sql
SELECT id, constant_or_null(100, a, b) AS available
FROM (VALUES (1, 1, 2), (2, 1, NULL), (3, NULL, 2)) AS t(id, a, b);
```
