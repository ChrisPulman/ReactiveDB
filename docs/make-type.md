# Logical type values

Use `make_type` to construct a validated `TYPE` value. Scalar names are case insensitive. `DECIMAL` accepts precision and scale. `LIST` requires one child type, `MAP` takes a key type and a value type, and `ARRAY` takes a child type and a length. Use named arguments for `STRUCT` and `UNION`. Null names, invalid child values and invalid type parameters are rejected.

```sql
SELECT make_type('STRUCT', id := make_type('INTEGER'));
SELECT CAST('MAP(INTEGER, DECIMAL(10,2)[])' AS TYPE);
SELECT TRY_CAST('MAP(INT)' AS TYPE);
```

The second query parses a declaration into a descriptor. The third returns SQL null because the map declaration has no value type. Strict casts and writes reject invalid declarations.

A file-backed table stores the canonical declaration of each non-null descriptor. Journal replay and checkpoint recovery parse it back into a `SqlLogicalType`, including its nested field and element types. SQL null remains distinct from a descriptor.
