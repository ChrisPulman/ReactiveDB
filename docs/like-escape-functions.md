# Escaped LIKE functions

`like_escape(value, pattern, escape)` matches the entire value using `%` for any sequence and `_` for one Unicode scalar. The escape argument is empty to disable escaping or a single Unicode scalar. It marks the following pattern character as literal. A trailing escape or a longer escape argument raises an error.

`ilike_escape` compares case-insensitively using invariant Unicode case folding. `not_like_escape` and `not_ilike_escape` negate the corresponding match. Any null argument produces null.

```sql
SELECT like_escape('a%c', 'a!%c', '!'); -- true
SELECT not_ilike_escape('A_C', 'a!_c', '!'); -- false
```
