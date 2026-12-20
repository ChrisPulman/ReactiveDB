# Search path membership

`in_search_path(database_name, schema_name)` reports whether the catalog and schema are in the handle's current search path ([Schemas](Schemas.md)). The catalog must be `reactivedb` and the schema must be an entry in that path; names are compared without regard to case. The default path contains `main`. `USE`, `SET search_path`, and `RESET search_path` change the result for subsequent statements on the handle.

```sql
CREATE SCHEMA IF NOT EXISTS reporting;
SET search_path = 'reporting, main';
SELECT in_search_path('reactivedb', 'reporting') AS reporting_on_path,
       in_search_path('REACTIVEDB', 'MAIN') AS main_on_path,
       in_search_path('other', 'main') AS other_catalog_on_path;
-- true, true, false
RESET search_path;
SELECT in_search_path('reactivedb', 'reporting'); -- false
```

Either null argument returns null, and non-null arguments must be strings. The function requires exactly two arguments.
