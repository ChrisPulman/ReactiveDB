# Regular expression row splitting

`regexp_split_to_table(text, pattern[, options])` emits one row per split field.
It accepts the same regular expression options as `regexp_split_to_array`.
Null input produces no rows; empty fields are retained.

```sql
SELECT regexp_split_to_table('hello world; 42', ';? ') AS part;
SELECT * FROM regexp_split_to_table('a,b', ',') AS pieces(part);
```

Input columns and scalar expressions are supported. Multiple expanding
expressions run side by side, padding shorter expansions with nulls. Use a
derived query to filter or aggregate the generated rows. Ordering and paging
operate on expanded rows.
