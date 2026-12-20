# Scoped table discovery

`SHOW TABLES FROM` accepts a schema or a database and schema. Each component may be double quoted; double a quote inside a quoted name. Dots inside quotes belong to the name. Whitespace around qualification dots is accepted.

```sql
CREATE SCHEMA Reporting;
CREATE TABLE Reporting.stock (id INTEGER);
SHOW TABLES FROM "Reporting";
SHOW TABLES FROM "reactivedb" . "REPORTING";
SHOW TABLES FROM "temp";
```

Listings include tables and views in stored-name order and return one `name` column. Schema matching ignores case, while results preserve stored spelling. The query reads its captured snapshot without scanning relation contents or executing views. A scope such as `"sales.archive"` denotes one schema; `reactivedb."sales.archive"` qualifies that same schema. Unknown databases or schemas raise `KeyNotFoundException`; malformed scopes raise `FormatException`.

The unqualified scope `reactivedb` continues to select `main`. When both components are present, the second component always denotes a schema. `information_schema` has no user relations. The `temp` scope lists temporary relations visible to the handle.
