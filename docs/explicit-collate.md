# Explicit text comparison policies

Use `expression COLLATE nocase`, `noaccent`, `nfc`, or `binary` to select a text comparison policy. Supported compositions include `nocase.noaccent` and `nocase.nfc`.

`SELECT 'É' COLLATE nocase.noaccent = 'e'` returns true. A policy on either operand applies to both; explicit policies on both operands must have the same canonical identity. Unknown or incompatible policies fail during binding. Nontext operands fail when evaluated, while NULL retains SQL unknown comparison behavior.

Comparison metadata does not modify projected strings: `SELECT 'É' COLLATE noaccent` returns `É`. Parentheses preserve metadata; a later explicit COLLATE replaces an earlier policy. Equality, ordering comparisons, BETWEEN, literal IN lists, and IS DISTINCT FROM honor these policies. Scalar operations producing new values do not implicitly inherit a policy.

## Ignored policies

These operations do not yet apply `nocase`, `noaccent` or `nfc`, and do not report an error. They compare the original text. Locale collations are applied where the operation supports them.

- `IN (SELECT ...)` and `= ANY (SELECT ...)`
- Simple `CASE value WHEN ...`
- `nullif`, `greatest` and `least`
- `min` and `max`

`LIKE`, `GLOB`, `SIMILAR TO`, `contains`, `starts_with` and `list_contains` ignore every collation. Use `lower`, `strip_accents` or `nfc_normalize` on both operands where the policy matters.
