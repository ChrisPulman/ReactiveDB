# Literal catalog table sources

`query_table('items')` reads a catalog table with its existing schema. A nonempty
literal list combines tables in order with `UNION ALL` semantics:

```sql
SELECT q.id FROM query_table(['current_items', 'archived_items']) q WHERE q.id > 10;
SELECT * FROM query_table(['current_items', 'archived_items'], by_name := true);
```

The optional literal boolean aligns columns by name and fills absent columns with
NULL when true. False uses positional alignment. Duplicate rows are preserved.
Every input is bound before enumeration, including later list entries.

Names must be literal catalog identifiers supported by the SQL grammar. Expressions,
NULL names, empty names and empty lists are rejected. Names cannot contain SQL text.
Aliases, projections, filters and joins apply to the resulting relation. Function
text inside string literals or comments is preserved.
