# Scalar wildcard matching

Use `value GLOB pattern` or `value ~~~ pattern` to match an entire string.
Matching is case-sensitive. `*` matches any sequence and `?` matches one
character. Brackets match sets or ranges, such as `[abc]` and `[a-z]`;
a leading `!` negates a set. A caret inside a set is literal.
Backslash escapes the next character outside brackets. Inside brackets it is
literal. A closing bracket can be the first member of a set.

Null operands produce null. Negation preserves null. Patterns may come from
columns. Invalid classes and trailing escapes do not match.
The matcher uses Unicode scalars and constant auxiliary memory suitable for Native AOT.

```sql
SELECT 'best.txt' GLOB '[a-z]*.txt' AS matches;
SELECT NOT 'best.txt' ~~~ '*.csv' AS matches;
```

Column selection wildcard behavior remains unchanged.
