# Explicit text comparison policies

Use `expression COLLATE nocase`, `noaccent`, `nfc`, or `binary` to select a text comparison policy. Supported compositions include `nocase.noaccent` and `nocase.nfc`.

`SELECT 'É' COLLATE nocase.noaccent = 'e'` returns true. A policy on either operand applies to both; explicit policies on both operands must have the same canonical identity. Unknown or incompatible policies fail during binding. Nontext operands fail when evaluated, while NULL retains SQL unknown comparison behavior.

Comparison metadata does not modify projected strings: `SELECT 'É' COLLATE noaccent` returns `É`. Parentheses preserve metadata; a later explicit COLLATE replaces an earlier policy. Equality, ordering comparisons, BETWEEN, literal IN lists, and IS DISTINCT FROM honor these policies. Scalar operations producing new values do not implicitly inherit a policy.

## Comparisons and reductions

| Operation | Rule |
| --- | --- |
| `IN` with a query and `= ANY` | Resolve the policies of the probe and projected column. Use the same equality and hash for both. |
| `NOT IN` and `<> ALL` | Negate membership, preserving unknown. For example, `'A' COLLATE nocase NOT IN (SELECT 'a')` is false. |
| Other quantified comparisons | Supply the policy on the subquery column so the engine can select the correct endpoints. A policy on the probe alone raises an error. |
| Simple `CASE` and `nullif` | Compare the input with each candidate using the same policy resolution as equality. |
| `least` and `greatest` | Resolve one order for all arguments and return the selected value in its original spelling. |
| `min` and `max` | Compare inputs using the argument policy in grouped, window and running reductions. DISTINCT filters equal inputs before reduction. |
| Joins including USING, set operations, DISTINCT, GROUP BY, ORDER BY and PARTITION BY | Use bound key policies. A collated equality lookup needs a matching index policy and current version. A binary uniqueness constraint retains its own comparison. |

## Unsupported comparisons

An explicit policy on an operand of the following operations raises a `COLLATE` error.

- `LIKE`, `ILIKE` and their escape functions use scalar wildcards. Folding can change the number of scalars. ILIKE already has its own case rules.
- `GLOB` uses character classes and ranges. `SIMILAR TO` and regular expression functions use pattern syntax. Whole-string sort keys cannot implement these rules.
- `contains`, `starts_with`, `ends_with`, their aliases, position searches, replacement and splitting use ordinal substring boundaries. A comparison key does not map those boundaries back to the original text.
- Edit distance and similarity scores count individual symbols or their positions. A collation cannot supply those counts.
- List membership and position functions cannot represent a per-element policy. List and struct constructors reject collated children so subsequent comparisons cannot silently lose that metadata.

For an explicit transformation before matching, apply `lower`, `strip_accents` or `nfc_normalize` to the inputs. Positions then refer to the transformed text.
