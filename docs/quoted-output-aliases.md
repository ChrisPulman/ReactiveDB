# Quoted output aliases

`QuerySql` accepts double-quoted output aliases, with or without `AS`. Spaces, punctuation,
keywords and labels longer than 128 characters are preserved. Write a doubled
double quote inside a label to represent one quote:

```sql
SELECT 1 AS "v";
SELECT i AS "a ""quoted"" value"
FROM range(3) t(i)
ORDER BY "a ""quoted"" value" DESC;
```

Result dictionary keys and `DESCRIBE` column names contain the decoded label,
without surrounding delimiters. The same labels work for scalar, aggregate,
window and set projections, and can be referenced from a derived query.
Quoted `"ALL"` and `"1"` sort by the named column; unquoted `ALL` and numeric
positions retain their ordering syntax. Identifier matching remains case insensitive.
