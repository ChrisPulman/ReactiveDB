# SQL text functions

`starts_with(text, prefix)`, `ends_with(text, suffix)` and `contains(text, part)` compare text case-sensitively using ordinal matching. Empty search strings match. Null arguments return SQL null.

`left(text, count)` and `right(text, count)` count Unicode scalar values. A negative count removes that many characters from the opposite end. `reverse(text)` reverses scalar order.

`substring(text, start, length)` and `substr` use one-based offsets. A negative start counts from the end. Omit the length to read through the last character. A negative length returns the preceding characters in their original order.

```sql
SELECT left('😀cat', 1) AS face,
       substring('abcdef', 4, -2) AS preceding,
       right_grapheme('a👩‍💻', 1) AS developer
```

The row contains `😀`, `bc` and `👩‍💻`. Use `left_grapheme`, `right_grapheme` or `substring_grapheme` to keep combining marks and joined emoji together.
