# Catalog functions

`current_database()`, `current_catalog` and `current_catalog()` return `reactivedb`, matching catalog metadata. `current_schema()` and `current_schema` return the first schema of the handle's search path, which is `main` unless `USE` or `SET search_path` changed it ([Schemas](Schemas.md)).

```sql
SELECT current_database() AS db, current_schema AS active_schema, current_schemas(true) AS search_path;
```

`current_schemas(boolean)` returns a read-only SQL list containing `main`; it does not yet follow `USE` or `SET search_path`. Both boolean values have the same result because the embedded catalog has no implicit search schemas. A null argument returns null. Other argument types are rejected. The binder checks the argument count.
