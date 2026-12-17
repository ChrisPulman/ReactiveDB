# Table metadata

Inspect the columns of a table or view in declaration order with `PRAGMA table_info('stock')`. Use the table function to query the same metadata through SQL.

```sql
SELECT cid, name, type, notnull, dflt_value, pk
FROM pragma_table_info('stock')
WHERE cid > 0
ORDER BY cid;
```

`cid` starts at zero. `notnull` and `pk` are Boolean flags. Primary keys are nonnullable. `dflt_value` contains the SQL default expression when one is declared. Views expose projected column types without inheriting source constraints.

Metadata is read from the same catalog snapshot as the surrounding query. Use an alias to join metadata to other tables or reference it in a common table expression.
