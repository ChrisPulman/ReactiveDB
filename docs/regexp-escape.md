# Regular-expression literal quoting

`regexp_escape(text)` returns a pattern that matches the input literally. ASCII punctuation and whitespace receive a backslash, NUL becomes `\x00`, and letters, digits, underscores and non-ASCII characters are retained. A null argument returns null.

```sql
SELECT regexp_escape('https://example.org');
-- https\:\/\/example\.org
```

`string_split_regex(text, pattern[, options])` splits text around non-overlapping matches. `str_split_regex` and `regexp_split_to_array` are aliases. An empty match advances by a Unicode scalar, so an empty pattern splits text into characters. The options `i`, `c`, and `l` select case-insensitive, case-sensitive, and literal matching, respectively.
