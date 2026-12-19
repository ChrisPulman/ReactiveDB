# Search path membership

`in_search_path(database_name, schema_name)` reports whether the catalog and schema are in the effective search path. It currently reports only `reactivedb.main`, whatever the handle's `USE` or `SET search_path` setting ([Schemas](Schemas.md)); names are compared without regard to case. Other catalogs and schemas are absent, including user and hidden schemas. Either null argument returns null, and non-null arguments must be strings.

```sql
SELECT in_search_path(current_database(), current_schema());
```
