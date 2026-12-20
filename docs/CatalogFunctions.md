# Catalog functions

`current_database()`, `current_catalog` and `current_catalog()` return `reactivedb`, matching catalog metadata. `current_schema()` and `current_schema` return the first schema of the handle's search path, which is `main` unless `USE` or `SET search_path` changed it ([Schemas](Schemas.md)).

`current_schemas(boolean)` returns a read-only SQL list of the handle's current search path in order. Both boolean values have the same result because the embedded catalog has no implicit search schemas. A null argument returns null. Other argument types are rejected, and the function requires exactly one argument.

```sql
CREATE SCHEMA IF NOT EXISTS reporting;
SET search_path = 'reporting, main';
SELECT current_database() AS db, current_schema AS active_schema,
       current_schemas(true) AS search_path;
-- reactivedb, reporting, [reporting, main]
RESET search_path;
SELECT current_schemas(false); -- [main]
```
