# Quoted VALUES column aliases

Derived VALUES sources accept double-quoted identifiers in their column alias lists:

```sql
SELECT "IGNORE NULLS" FROM (VALUES (9)) t("IGNORE NULLS");
SELECT "a,b" FROM (VALUES (9)) AS t("a,b");
SELECT "a""b" FROM (VALUES (9)) t("a""b");
```

Quotes protect spaces, commas and punctuation. Repeat a double quote to include it
in a name. Direct quoted projections and wildcard output use the decoded names.
Explicit output aliases remain unchanged. Names remain case insensitive,
so `name` and `"NAME"` collide. Alias lists must contain one unique, nonempty
identifier per input column. Malformed lists and null characters are rejected.
Ordinary aliases and following query clauses retain their existing behavior.
