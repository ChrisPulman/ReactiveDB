# Explicit text comparison policies

Use `expression COLLATE nocase`, `noaccent`, `nfc`, or `binary` to select a text comparison policy. Supported compositions include `nocase.noaccent` and `nocase.nfc`.

`SELECT 'É' COLLATE nocase.noaccent = 'e'` returns true. A policy on either operand applies to both; explicit policies on both operands must have the same canonical identity. Unknown or incompatible policies fail during binding. Nontext operands fail when evaluated, while NULL retains SQL unknown comparison behavior.

Comparison metadata does not modify projected strings: `SELECT 'É' COLLATE noaccent` returns `É`. Parentheses preserve metadata; a later explicit COLLATE in an expression replaces an earlier policy.

Every operation uses an explicit policy or rejects it with an error. Text without a policy compares by its original UTF-8 bytes, as before. `binary`, `c` and `posix` are accepted everywhere because they select that comparison.

## Operations that use the policy

- `=`, `<>`, `<`, `<=`, `>`, `>=`, `IS DISTINCT FROM`, `BETWEEN` and literal `IN` lists.
- `IN (SELECT ...)`, `NOT IN (SELECT ...)`, `= ANY` and `<> ALL`, with the policy on either side.
- Range comparisons with `ANY` or `ALL`, `= ALL` and `<> ANY`, with the policy on the subquery column. See [the limit below](#operations-that-reject-the-policy).
- Simple `CASE value WHEN ...`, `nullif`, `greatest` and `least`.
- `min`, `max`, `arg_min`, `arg_max`, `mode`, `count(DISTINCT ...)` and other `DISTINCT` aggregates, with and without groups, windows, spilling and in watched queries. Two spellings that compare equal keep the first one read.
- `DISTINCT`, `GROUP BY`, `ORDER BY`, `PARTITION BY`, set operations, joins and `USING`.
- `LIKE`, `ILIKE`, `~~`, `!~~`, `~~*`, `!~~*` and the `like_escape` functions. The text and the pattern are transformed before matching. `_` matches one transformed character, so `'é' COLLATE nfc LIKE '_'` is true for both spellings of `é`. The `ESCAPE` operand cannot have a policy.
- `contains`, `starts_with`, `prefix`, `^@`, `ends_with` and `suffix`, which search the transformed text.
- `list_contains`, `list_has`, `list_position`, `list_indexof`, `list_has_any` and `list_has_all` with their aliases. The policy can be on the elements or on the searched value.
- `hash` and `create_sort_key`, so that equal values have equal hashes and keys.

Locale collations work for all of these except the pattern and search functions in the `LIKE` and `contains` entries. A locale compares whole texts by weights and has no key for one character, so these functions reject it. See [Locale collations](LocaleCollations.md).

## Operations that reject the policy

The error names the operation and the policy, for example `GLOB does not support the nocase collation. Use COLLATE binary to compare the original text.`

| Operation | Reason |
| --- | --- |
| `GLOB`, `~~~`, `SIMILAR TO`, `~`, `!~` and all regular expression functions | Bracket ranges and character classes are defined over code points. Transforming a pattern would change which characters a range contains. |
| `instr`, `strpos`, `position` | The result is a position in the original text. A transform can add or remove characters, so a position in the transformed text can be wrong. |
| `replace`, `translate`, `trim` with a character set, `string_split`, `split_part` | They cut the original text at the matches, which has the same problem with positions. |
| Edit distance and similarity functions | They count differences between characters and are not equality comparisons. |
| `json_contains` | JSON text has its own equality. |
| `icu_sort_key` | The second argument already names the collation. |
| List functions that sort, deduplicate, intersect or reduce, list comprehensions, and maps | They compare nested values that have no policy of their own. Unnest the list and use the SQL clause or aggregate instead. |
| `median`, quantiles, histograms, entropy and approximate aggregates | Their results depend on the distribution of distinct values, and no collated form is defined. |
| Comparing, grouping or sorting a list, struct or map with a collated element | A nested value has one comparison for all of its elements. Select the element or field and compare that. |
| `value COLLATE name > ALL (SELECT ...)`, also with `ANY`, `= ALL` and `<> ANY` | The subquery keeps only its smallest and largest value, and they depend on the collation. Put COLLATE on the subquery column. |
| `COLLATE` on a column in `CREATE TABLE` and on a `UNIQUE` index | Constraints compare the original text. |

Use `lower`, `strip_accents` or `nfc_normalize` on both operands where an operation rejects the policy.

## Which expressions keep a policy

An expression that returns one of its operands unchanged keeps the policy of the operand. This applies to `coalesce`, `ifnull`, `if`, `CASE`, `nullif`, `greatest`, `least`, `try`, `min`, `max`, `first`, `last`, `any_value`, `mode`, `arg_min`, `arg_max`, `lag`, `lead`, `first_value`, `last_value`, `nth_value`, scalar subqueries, columns of derived tables, elements of a list and fields of a struct. `list` and list literals keep it for their elements. The concatenation operator `||` keeps the policy of its operands. Two operands with different explicit policies fail with `Conflicting collations.`

Scalar functions that produce a new value, such as `lower`, `concat`, `trim` and casts, do not keep a policy. Apply COLLATE to their result.

Columns of an enclosing query keep their policy in correlated subqueries.

## Indexes

An index answers a comparison only if it was built with the same collation. An index without a collation is not used for a collated comparison, and a collated index is not used for a comparison without one. The query then scans the table and returns the same rows.
