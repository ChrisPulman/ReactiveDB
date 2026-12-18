# SQL token rows

`sql_tokenize(sql)` is a typed table source with `start BIGINT`, `token_type VARCHAR`,
and `word VARCHAR` columns. It scans the supplied text without executing it.
Offsets are zero-based UTF-8 byte positions, including preceding whitespace.
Spelling, quote escapes, comments and statement separators are retained.
Whitespace does not produce a row. Null and empty input produce no rows.

```sql
SELECT start, word
FROM sql_tokenize('SELECT café, 42;')
WHERE token_type = 'IDENTIFIER';
```

Categories are `KEYWORD`, `IDENTIFIER`, `STRING_LITERAL`, `NUMBER_LITERAL`,
`OPERATOR`, `COMMENT` and `UNKNOWN`. Punctuation is an operator. Unrecognized
characters produce an `UNKNOWN` row, so scanning incomplete text requires no
statement execution. Single-quoted strings have category `STRING_LITERAL`;
double-quoted identifiers retain their original quotes. Tagged dollar-quoted strings and nested block comments remain single tokens, including incomplete dollar strings or block comments. The function takes
exactly one constant text argument. Ordinary projections, WHERE, ordering and
joins operate on its declared columns. Three column aliases may rename them.
Cancellation is checked before scanning and between lexical tokens.
